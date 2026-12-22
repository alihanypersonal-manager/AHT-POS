-- AHT POS PostgreSQL integrity hardening v4.
-- Adds missing tenant boundaries, product-unit consistency, line immutability,
-- quantity arithmetic, and operational data checks. Safe to rerun on a clean schema.

-- Branch and warehouse ownership for documents that were not covered by the v1 loop.
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_payments_branch_tenant_v4') THEN
  ALTER TABLE pos_payments ADD CONSTRAINT fk_pos_payments_branch_tenant_v4
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_document_branch_warehouse_v4') THEN
  ALTER TABLE pos_stock_documents ADD CONSTRAINT fk_pos_stock_document_branch_warehouse_v4
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_purchase_invoice_branch_warehouse_v4') THEN
  ALTER TABLE pos_purchase_invoices ADD CONSTRAINT fk_pos_purchase_invoice_branch_warehouse_v4
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_purchase_return_branch_warehouse_v4') THEN
  ALTER TABLE pos_purchase_returns ADD CONSTRAINT fk_pos_purchase_return_branch_warehouse_v4
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_sales_invoice_branch_warehouse_v4') THEN
  ALTER TABLE pos_sales_invoices ADD CONSTRAINT fk_pos_sales_invoice_branch_warehouse_v4
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_sales_return_branch_warehouse_v4') THEN
  ALTER TABLE pos_sales_returns ADD CONSTRAINT fk_pos_sales_return_branch_warehouse_v4
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_sales_invoice_device_tenant_v4') THEN
  ALTER TABLE pos_sales_invoices ADD CONSTRAINT fk_pos_sales_invoice_device_tenant_v4
   FOREIGN KEY(company_id,device_id) REFERENCES pos_devices(company_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

-- The product's declared base unit must exist in its product-unit map.
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_product_base_unit_mapping_v4') THEN
  ALTER TABLE pos_products ADD CONSTRAINT fk_pos_product_base_unit_mapping_v4
   FOREIGN KEY(company_id,id,base_unit_id)
   REFERENCES pos_product_units(company_id,product_id,unit_id)
   DEFERRABLE INITIALLY DEFERRED;
 END IF;
END $$;

-- Exactly one mapping must be marked as base, and it must match base_unit_id.
CREATE OR REPLACE FUNCTION pos_assert_product_base_unit_v4() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE target_company uuid; target_product uuid; declared_base uuid;
        base_count integer; matching_count integer;
BEGIN
 IF TG_TABLE_NAME='pos_products' THEN
  target_company:=COALESCE(NEW.company_id,OLD.company_id);
  target_product:=COALESCE(NEW.id,OLD.id);
 ELSE
  target_company:=COALESCE(NEW.company_id,OLD.company_id);
  target_product:=COALESCE(NEW.product_id,OLD.product_id);
 END IF;
 SELECT base_unit_id INTO declared_base FROM pos_products
  WHERE company_id=target_company AND id=target_product;
 IF NOT FOUND THEN RETURN NULL; END IF;
 SELECT count(*) FILTER (WHERE is_base),
        count(*) FILTER (WHERE is_base AND unit_id=declared_base AND conversion_to_base=1)
 INTO base_count,matching_count
 FROM pos_product_units WHERE company_id=target_company AND product_id=target_product;
 IF base_count<>1 OR matching_count<>1 THEN
  RAISE EXCEPTION 'Product % must have exactly one base mapping matching base_unit_id with conversion 1',target_product;
 END IF;
 RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_pos_product_base_unit_from_product ON pos_products;
CREATE CONSTRAINT TRIGGER trg_pos_product_base_unit_from_product
 AFTER INSERT OR UPDATE ON pos_products DEFERRABLE INITIALLY DEFERRED
 FOR EACH ROW EXECUTE FUNCTION pos_assert_product_base_unit_v4();
DROP TRIGGER IF EXISTS trg_pos_product_base_unit_from_unit ON pos_product_units;
CREATE CONSTRAINT TRIGGER trg_pos_product_base_unit_from_unit
 AFTER INSERT OR UPDATE OR DELETE ON pos_product_units DEFERRABLE INITIALLY DEFERRED
 FOR EACH ROW EXECUTE FUNCTION pos_assert_product_base_unit_v4();

-- Reject changes to lines when either the old or new parent is already posted.
-- Stock counts are frozen from submission (status 1), not only after approval.
CREATE OR REPLACE FUNCTION pos_reject_posted_line_mutation_v4() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE parent_table text; parent_column text; row_data jsonb; parent_id uuid;
        parent_company uuid; parent_status smallint; old_row jsonb; new_row jsonb;
BEGIN
 CASE TG_TABLE_NAME
  WHEN 'pos_stock_document_lines' THEN parent_table:='pos_stock_documents'; parent_column:='stock_document_id';
  WHEN 'pos_stock_transfer_lines' THEN parent_table:='pos_stock_transfers'; parent_column:='transfer_id';
  WHEN 'pos_purchase_invoice_lines' THEN parent_table:='pos_purchase_invoices'; parent_column:='invoice_id';
  WHEN 'pos_purchase_return_lines' THEN parent_table:='pos_purchase_returns'; parent_column:='purchase_return_id';
  WHEN 'pos_sales_invoice_lines' THEN parent_table:='pos_sales_invoices'; parent_column:='invoice_id';
  WHEN 'pos_sales_return_lines' THEN parent_table:='pos_sales_returns'; parent_column:='sales_return_id';
  WHEN 'pos_journal_entry_lines' THEN parent_table:='pos_journal_entries'; parent_column:='journal_entry_id';
  WHEN 'pos_stock_count_lines' THEN parent_table:='pos_stock_counts'; parent_column:='stock_count_id';
  ELSE RAISE EXCEPTION 'Unsupported immutable line table %',TG_TABLE_NAME;
 END CASE;

 IF TG_OP IN ('UPDATE','DELETE') THEN
  old_row:=to_jsonb(OLD);
  parent_company:=(old_row->>'company_id')::uuid;
  parent_id:=(old_row->>parent_column)::uuid;
  EXECUTE format('SELECT status FROM %I WHERE company_id=$1 AND id=$2',parent_table)
   INTO parent_status USING parent_company,parent_id;
  IF (TG_TABLE_NAME='pos_stock_count_lines' AND parent_status IN(1,2))
     OR (TG_TABLE_NAME<>'pos_stock_count_lines' AND parent_status=1) THEN
   RAISE EXCEPTION 'Lines of submitted, approved, or posted document % are immutable',parent_id;
  END IF;
 END IF;

 IF TG_OP IN ('INSERT','UPDATE') THEN
  new_row:=to_jsonb(NEW);
  parent_company:=(new_row->>'company_id')::uuid;
  parent_id:=(new_row->>parent_column)::uuid;
  EXECUTE format('SELECT status FROM %I WHERE company_id=$1 AND id=$2',parent_table)
   INTO parent_status USING parent_company,parent_id;
  IF (TG_TABLE_NAME='pos_stock_count_lines' AND parent_status IN(1,2))
     OR (TG_TABLE_NAME<>'pos_stock_count_lines' AND parent_status=1) THEN
   RAISE EXCEPTION 'Cannot add or move lines into submitted, approved, or posted document %',parent_id;
  END IF;
 END IF;

 IF TG_OP='DELETE' THEN RETURN OLD; END IF;
 RETURN NEW;
END $$;

DO $$
DECLARE t text;
BEGIN
 FOREACH t IN ARRAY ARRAY[
  'pos_stock_document_lines','pos_stock_transfer_lines','pos_purchase_invoice_lines',
  'pos_purchase_return_lines','pos_sales_invoice_lines','pos_sales_return_lines',
  'pos_journal_entry_lines','pos_stock_count_lines'
 ] LOOP
  EXECUTE format('DROP TRIGGER IF EXISTS trg_pos_line_immutable_v4 ON %I',t);
  EXECUTE format('CREATE TRIGGER trg_pos_line_immutable_v4 BEFORE INSERT OR UPDATE OR DELETE ON %I FOR EACH ROW EXECUTE FUNCTION pos_reject_posted_line_mutation_v4()',t);
 END LOOP;
END $$;

-- Quantity conversion snapshots must reconcile to the stored base quantity at 4 decimals.
DO $$
DECLARE t text;
BEGIN
 FOREACH t IN ARRAY ARRAY[
  'pos_stock_document_lines','pos_stock_transfer_lines','pos_purchase_invoice_lines',
  'pos_purchase_return_lines','pos_sales_invoice_lines','pos_sales_return_lines'
 ] LOOP
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname=('ck_'||t||'_base_quantity_v4')) THEN
   EXECUTE format('ALTER TABLE %I ADD CONSTRAINT %I CHECK (base_quantity=round(quantity*conversion_snapshot,4))',
    t,'ck_'||t||'_base_quantity_v4');
  END IF;
 END LOOP;
END $$;

-- Guard monetary and tax values against negative or out-of-range data.
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_sales_line_values_v4') THEN
  ALTER TABLE pos_sales_invoice_lines ADD CONSTRAINT ck_pos_sales_line_values_v4 CHECK(
   discount_amount>=0 AND tax_rate_snapshot BETWEEN 0 AND 100 AND tax_amount>=0
   AND line_net>=0 AND line_total>=0 AND cogs_unit_cost_snapshot>=0 AND cogs_amount>=0);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_purchase_line_values_v4') THEN
  ALTER TABLE pos_purchase_invoice_lines ADD CONSTRAINT ck_pos_purchase_line_values_v4 CHECK(
   discount_amount>=0 AND tax_rate_snapshot BETWEEN 0 AND 100 AND tax_amount>=0 AND line_net>=0 AND line_total>=0);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_sales_return_line_values_v4') THEN
  ALTER TABLE pos_sales_return_lines ADD CONSTRAINT ck_pos_sales_return_line_values_v4 CHECK(
   discount_amount>=0 AND tax_rate_snapshot BETWEEN 0 AND 100 AND tax_amount>=0 AND line_net>=0
   AND line_total>=0 AND unit_price_snapshot>=0 AND cogs_unit_cost_snapshot>=0 AND cogs_amount>=0);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_purchase_return_line_values_v4') THEN
  ALTER TABLE pos_purchase_return_lines ADD CONSTRAINT ck_pos_purchase_return_line_values_v4 CHECK(
   tax_rate_snapshot BETWEEN 0 AND 100 AND tax_amount>=0 AND line_net>=0 AND line_total>=0);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_sales_header_totals_v4') THEN
  ALTER TABLE pos_sales_invoices ADD CONSTRAINT ck_pos_sales_header_totals_v4
   CHECK(subtotal>=0 AND discount_total>=0 AND tax_total>=0 AND grand_total>=0);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_sales_return_header_totals_v4') THEN
  ALTER TABLE pos_sales_returns ADD CONSTRAINT ck_pos_sales_return_header_totals_v4
   CHECK(subtotal>=0 AND discount_total>=0 AND tax_total>=0 AND grand_total>=0);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_purchase_header_totals_v4') THEN
  ALTER TABLE pos_purchase_invoices ADD CONSTRAINT ck_pos_purchase_header_totals_v4
   CHECK(subtotal>=0 AND discount_total>=0 AND tax_total>=0 AND grand_total>=0);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_purchase_return_header_totals_v4') THEN
  ALTER TABLE pos_purchase_returns ADD CONSTRAINT ck_pos_purchase_return_header_totals_v4
   CHECK(subtotal>=0 AND discount_total>=0 AND tax_total>=0 AND grand_total>=0);
 END IF;
END $$;

-- Recipe ingredient units must be configured for the referenced ingredient product.
CREATE OR REPLACE FUNCTION pos_validate_recipe_line_unit_v4() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
 IF NOT EXISTS (
  SELECT 1 FROM pos_product_units pu
  WHERE pu.company_id=NEW.company_id AND pu.product_id=NEW.ingredient_product_id
    AND pu.unit_id=NEW.unit_id AND pu.is_active
 ) THEN
  RAISE EXCEPTION 'Recipe ingredient unit is not an active unit for the ingredient product';
 END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_recipe_line_unit_v4 ON pos_recipe_lines;
CREATE TRIGGER trg_pos_recipe_line_unit_v4 BEFORE INSERT OR UPDATE ON pos_recipe_lines
 FOR EACH ROW EXECUTE FUNCTION pos_validate_recipe_line_unit_v4();
