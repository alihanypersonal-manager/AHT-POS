-- AHT POS PostgreSQL document and operational invariants v3.
-- Apply after 001_business_schema.sql and 002_integrity_hardening.sql.

-- Consistent document status and posting timestamp rules.
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_sales_invoice_status_posted') THEN
  ALTER TABLE pos_sales_invoices ADD CONSTRAINT ck_pos_sales_invoice_status_posted
   CHECK(status IN(0,1,2,3) AND ((status=1 AND posted_at IS NOT NULL) OR (status<>1 AND posted_at IS NULL)));
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_sales_return_status_posted') THEN
  ALTER TABLE pos_sales_returns ADD CONSTRAINT ck_pos_sales_return_status_posted
   CHECK(status IN(0,1,2) AND ((status=1 AND posted_at IS NOT NULL) OR (status<>1 AND posted_at IS NULL)));
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_payment_status_posted') THEN
  UPDATE pos_payments SET posted_at=received_at WHERE status=1 AND posted_at IS NULL;
  ALTER TABLE pos_payments ALTER COLUMN posted_at SET DEFAULT now();
  ALTER TABLE pos_payments ADD CONSTRAINT ck_pos_payment_status_posted
   CHECK(status IN(0,1,2) AND ((status=1 AND posted_at IS NOT NULL) OR (status<>1 AND posted_at IS NULL)));
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_journal_status_posted') THEN
  ALTER TABLE pos_journal_entries ADD CONSTRAINT ck_pos_journal_status_posted
   CHECK(status IN(0,1,2) AND ((status=1 AND posted_at IS NOT NULL) OR (status<>1 AND posted_at IS NULL)));
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_stock_count_state_timestamps') THEN
  ALTER TABLE pos_stock_counts ADD CONSTRAINT ck_pos_stock_count_state_timestamps CHECK(
   (status=0 AND snapshot_at IS NULL AND submitted_at IS NULL AND approved_at IS NULL) OR
   (status=1 AND snapshot_at IS NOT NULL AND submitted_at IS NOT NULL AND approved_at IS NULL) OR
   (status=2 AND snapshot_at IS NOT NULL AND submitted_at IS NOT NULL AND approved_at IS NOT NULL) OR
   (status=3 AND approved_at IS NULL)
  );
 END IF;
END $$;

-- Closed fiscal periods cannot receive entries; entry date must fall inside its company period.
CREATE OR REPLACE FUNCTION pos_validate_journal_period() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE period_start date; period_end date; period_status smallint;
BEGIN
 SELECT starts_on,ends_on,status INTO period_start,period_end,period_status
 FROM pos_fiscal_periods WHERE company_id=NEW.company_id AND id=NEW.fiscal_period_id FOR UPDATE;
 IF NOT FOUND THEN RAISE EXCEPTION 'Fiscal period does not belong to this company'; END IF;
 IF NEW.entry_date<period_start OR NEW.entry_date>period_end THEN
  RAISE EXCEPTION 'Journal entry date is outside the selected fiscal period';
 END IF;
 IF period_status<>0 AND NEW.status=1 THEN RAISE EXCEPTION 'Cannot post into a closed fiscal period'; END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_validate_journal_period ON pos_journal_entries;
CREATE TRIGGER trg_pos_validate_journal_period BEFORE INSERT OR UPDATE ON pos_journal_entries
 FOR EACH ROW EXECUTE FUNCTION pos_validate_journal_period();

-- Return lines must refer to the exact source document line, product and unit.
CREATE OR REPLACE FUNCTION pos_validate_sales_return_source_line() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE return_invoice uuid; source_invoice uuid; source_product uuid; source_unit uuid;
BEGIN
 SELECT sales_invoice_id INTO return_invoice FROM pos_sales_returns
  WHERE company_id=NEW.company_id AND id=NEW.sales_return_id;
 SELECT invoice_id,product_id,unit_id INTO source_invoice,source_product,source_unit
  FROM pos_sales_invoice_lines WHERE company_id=NEW.company_id AND id=NEW.sales_invoice_line_id;
 IF return_invoice IS NULL OR source_invoice IS NULL OR return_invoice<>source_invoice
    OR NEW.product_id<>source_product OR NEW.unit_id<>source_unit THEN
  RAISE EXCEPTION 'Sales return line must match its source invoice, product and unit';
 END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_sales_return_source_line ON pos_sales_return_lines;
CREATE TRIGGER trg_pos_sales_return_source_line BEFORE INSERT OR UPDATE ON pos_sales_return_lines
 FOR EACH ROW EXECUTE FUNCTION pos_validate_sales_return_source_line();

CREATE OR REPLACE FUNCTION pos_validate_purchase_return_source_line() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE return_invoice uuid; source_invoice uuid; source_product uuid; source_unit uuid;
BEGIN
 IF NEW.purchase_invoice_line_id IS NULL THEN RETURN NEW; END IF;
 SELECT purchase_invoice_id INTO return_invoice FROM pos_purchase_returns
  WHERE company_id=NEW.company_id AND id=NEW.purchase_return_id;
 SELECT invoice_id,product_id,unit_id INTO source_invoice,source_product,source_unit
  FROM pos_purchase_invoice_lines WHERE company_id=NEW.company_id AND id=NEW.purchase_invoice_line_id;
 IF return_invoice IS NULL OR source_invoice IS NULL OR return_invoice<>source_invoice
    OR NEW.product_id<>source_product OR NEW.unit_id<>source_unit THEN
  RAISE EXCEPTION 'Purchase return line must match its source invoice, product and unit';
 END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_purchase_return_source_line ON pos_purchase_return_lines;
CREATE TRIGGER trg_pos_purchase_return_source_line BEFORE INSERT OR UPDATE ON pos_purchase_return_lines
 FOR EACH ROW EXECUTE FUNCTION pos_validate_purchase_return_source_line();

-- At posting, cumulative returns cannot exceed the original sold/purchased quantities.
CREATE OR REPLACE FUNCTION pos_validate_sales_return_quantities() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE line_row record; total_returned numeric(19,4); original_quantity numeric(19,4);
BEGIN
 IF NEW.status<>1 THEN RETURN NEW; END IF;
 FOR line_row IN SELECT sales_invoice_line_id FROM pos_sales_return_lines
  WHERE company_id=NEW.company_id AND sales_return_id=NEW.id
 LOOP
  SELECT base_quantity INTO original_quantity FROM pos_sales_invoice_lines
   WHERE company_id=NEW.company_id AND id=line_row.sales_invoice_line_id FOR UPDATE;
  SELECT COALESCE(sum(rl.base_quantity),0) INTO total_returned
   FROM pos_sales_return_lines rl JOIN pos_sales_returns rh
    ON rh.company_id=rl.company_id AND rh.id=rl.sales_return_id
   WHERE rl.company_id=NEW.company_id AND rl.sales_invoice_line_id=line_row.sales_invoice_line_id AND rh.status=1;
  IF total_returned>original_quantity THEN RAISE EXCEPTION 'Sales returns exceed the quantity originally sold'; END IF;
 END LOOP;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_sales_return_quantity_limit ON pos_sales_returns;
CREATE CONSTRAINT TRIGGER trg_pos_sales_return_quantity_limit AFTER INSERT OR UPDATE ON pos_sales_returns
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION pos_validate_sales_return_quantities();

CREATE OR REPLACE FUNCTION pos_validate_purchase_return_quantities() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE line_row record; total_returned numeric(19,4); original_quantity numeric(19,4);
BEGIN
 IF NEW.status<>1 THEN RETURN NEW; END IF;
 FOR line_row IN SELECT purchase_invoice_line_id FROM pos_purchase_return_lines
  WHERE company_id=NEW.company_id AND purchase_return_id=NEW.id AND purchase_invoice_line_id IS NOT NULL
 LOOP
  SELECT base_quantity INTO original_quantity FROM pos_purchase_invoice_lines
   WHERE company_id=NEW.company_id AND id=line_row.purchase_invoice_line_id FOR UPDATE;
  SELECT COALESCE(sum(rl.base_quantity),0) INTO total_returned
   FROM pos_purchase_return_lines rl JOIN pos_purchase_returns rh
    ON rh.company_id=rl.company_id AND rh.id=rl.purchase_return_id
   WHERE rl.company_id=NEW.company_id AND rl.purchase_invoice_line_id=line_row.purchase_invoice_line_id AND rh.status=1;
  IF total_returned>original_quantity THEN RAISE EXCEPTION 'Purchase returns exceed the quantity originally received'; END IF;
 END LOOP;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_purchase_return_quantity_limit ON pos_purchase_returns;
CREATE CONSTRAINT TRIGGER trg_pos_purchase_return_quantity_limit AFTER INSERT OR UPDATE ON pos_purchase_returns
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION pos_validate_purchase_return_quantities();

-- Inventory balance may go below zero only when the company explicitly allows it.
CREATE OR REPLACE FUNCTION pos_guard_negative_stock_balance() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE allow_negative boolean;
BEGIN
 SELECT allow_negative_stock INTO allow_negative FROM pos_company_settings WHERE company_id=NEW.company_id;
 IF NEW.quantity_on_hand<0 AND NOT COALESCE(allow_negative,false) THEN
  RAISE EXCEPTION 'Negative stock is disabled for this company';
 END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_guard_negative_stock_balance ON pos_stock_balances;
CREATE TRIGGER trg_pos_guard_negative_stock_balance BEFORE INSERT OR UPDATE OF quantity_on_hand ON pos_stock_balances
 FOR EACH ROW EXECUTE FUNCTION pos_guard_negative_stock_balance();

-- Prevent two simultaneously open shifts on one register and duplicate open table orders.
CREATE UNIQUE INDEX IF NOT EXISTS ux_pos_one_open_cash_shift
 ON pos_cash_shifts(company_id,register_id) WHERE status=0;
CREATE UNIQUE INDEX IF NOT EXISTS ux_pos_one_active_order_per_table
 ON pos_restaurant_orders(company_id,table_id) WHERE table_id IS NOT NULL AND status IN(0,1,2);

DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='uq_pos_recipe_ingredient_unit') THEN
  ALTER TABLE pos_recipe_lines ADD CONSTRAINT uq_pos_recipe_ingredient_unit UNIQUE(company_id,recipe_id,ingredient_product_id,unit_id);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_restaurant_order_line_quantity') THEN
  ALTER TABLE pos_restaurant_order_lines ADD CONSTRAINT ck_pos_restaurant_order_line_quantity CHECK(quantity>0 AND unit_price>=0);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ck_pos_modifier_selection_range') THEN
  ALTER TABLE pos_modifier_groups ADD CONSTRAINT ck_pos_modifier_selection_range CHECK(max_select>=min_select AND min_select>=0);
 END IF;
END $$;
