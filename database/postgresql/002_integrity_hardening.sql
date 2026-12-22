-- AHT POS PostgreSQL integrity hardening v2.
-- Apply after 001_business_schema.sql. Safe to rerun.

-- Branch + warehouse ownership is enforced at the database boundary.
CREATE UNIQUE INDEX IF NOT EXISTS uq_pos_cash_register_company_branch_id ON pos_cash_registers(company_id,branch_id,id);
CREATE UNIQUE INDEX IF NOT EXISTS uq_pos_cash_shift_company_branch_id ON pos_cash_shifts(company_id,branch_id,id);
CREATE UNIQUE INDEX IF NOT EXISTS uq_pos_restaurant_area_company_branch_id ON pos_restaurant_areas(company_id,branch_id,id);
CREATE UNIQUE INDEX IF NOT EXISTS uq_pos_restaurant_table_company_branch_id ON pos_restaurant_tables(company_id,branch_id,id);

DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_count_branch_tenant') THEN
  ALTER TABLE pos_stock_counts ADD CONSTRAINT fk_pos_stock_count_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_count_warehouse_tenant') THEN
  ALTER TABLE pos_stock_counts ADD CONSTRAINT fk_pos_stock_count_warehouse_tenant
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_cash_register_branch_tenant') THEN
  ALTER TABLE pos_cash_registers ADD CONSTRAINT fk_pos_cash_register_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_cash_shift_register_branch') THEN
  ALTER TABLE pos_cash_shifts ADD CONSTRAINT fk_pos_cash_shift_register_branch
   FOREIGN KEY(company_id,branch_id,register_id) REFERENCES pos_cash_registers(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_cash_transaction_shift_branch') THEN
  ALTER TABLE pos_cash_transactions ADD CONSTRAINT fk_pos_cash_transaction_shift_branch
   FOREIGN KEY(company_id,branch_id,shift_id) REFERENCES pos_cash_shifts(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_restaurant_area_branch_tenant') THEN
  ALTER TABLE pos_restaurant_areas ADD CONSTRAINT fk_pos_restaurant_area_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_restaurant_table_branch_tenant') THEN
  ALTER TABLE pos_restaurant_tables ADD CONSTRAINT fk_pos_restaurant_table_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_restaurant_table_area_branch') THEN
  ALTER TABLE pos_restaurant_tables ADD CONSTRAINT fk_pos_restaurant_table_area_branch
   FOREIGN KEY(company_id,branch_id,area_id) REFERENCES pos_restaurant_areas(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_restaurant_order_table_branch') THEN
  ALTER TABLE pos_restaurant_orders ADD CONSTRAINT fk_pos_restaurant_order_table_branch
   FOREIGN KEY(company_id,branch_id,table_id) REFERENCES pos_restaurant_tables(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

-- Enforce that each allocation belongs to the same customer/supplier as both payment and invoice.
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='uq_pos_payment_company_customer_id') THEN
  ALTER TABLE pos_payments ADD CONSTRAINT uq_pos_payment_company_customer_id UNIQUE(company_id,customer_id,id);
 END IF;
END $$;
ALTER TABLE pos_payment_allocations ADD COLUMN IF NOT EXISTS customer_id uuid;
ALTER TABLE pos_payment_allocations ADD COLUMN IF NOT EXISTS is_reversed boolean NOT NULL DEFAULT false;
UPDATE pos_payment_allocations a SET customer_id=p.customer_id
 FROM pos_payments p WHERE p.company_id=a.company_id AND p.id=a.payment_id AND a.customer_id IS NULL;
ALTER TABLE pos_payment_allocations ALTER COLUMN customer_id SET NOT NULL;
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_payment_allocation_customer_payment') THEN
  ALTER TABLE pos_payment_allocations ADD CONSTRAINT fk_pos_payment_allocation_customer_payment
   FOREIGN KEY(company_id,customer_id,payment_id) REFERENCES pos_payments(company_id,customer_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_payment_allocation_customer_invoice') THEN
  ALTER TABLE pos_payment_allocations ADD CONSTRAINT fk_pos_payment_allocation_customer_invoice
   FOREIGN KEY(company_id,customer_id,sales_invoice_id) REFERENCES pos_sales_invoices(company_id,customer_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='uq_pos_supplier_payment_company_supplier_id') THEN
  ALTER TABLE pos_supplier_payments ADD CONSTRAINT uq_pos_supplier_payment_company_supplier_id UNIQUE(company_id,supplier_id,id);
 END IF;
END $$;
ALTER TABLE pos_supplier_payment_allocations ADD COLUMN IF NOT EXISTS supplier_id uuid;
ALTER TABLE pos_supplier_payment_allocations ADD COLUMN IF NOT EXISTS is_reversed boolean NOT NULL DEFAULT false;
UPDATE pos_supplier_payment_allocations a SET supplier_id=p.supplier_id
 FROM pos_supplier_payments p WHERE p.company_id=a.company_id AND p.id=a.supplier_payment_id AND a.supplier_id IS NULL;
ALTER TABLE pos_supplier_payment_allocations ALTER COLUMN supplier_id SET NOT NULL;
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_supplier_allocation_supplier_payment') THEN
  ALTER TABLE pos_supplier_payment_allocations ADD CONSTRAINT fk_pos_supplier_allocation_supplier_payment
   FOREIGN KEY(company_id,supplier_id,supplier_payment_id) REFERENCES pos_supplier_payments(company_id,supplier_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_supplier_allocation_supplier_invoice') THEN
  ALTER TABLE pos_supplier_payment_allocations ADD CONSTRAINT fk_pos_supplier_allocation_supplier_invoice
   FOREIGN KEY(company_id,supplier_id,purchase_invoice_id) REFERENCES pos_purchase_invoices(company_id,supplier_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

-- Allocation amounts may never exceed the parent receipt/payment; rows are immutable once created.
CREATE OR REPLACE FUNCTION pos_validate_payment_allocation() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE parent_amount numeric(19,4); already_allocated numeric(19,4);
BEGIN
 SELECT amount INTO parent_amount FROM pos_payments
  WHERE company_id=NEW.company_id AND id=NEW.payment_id FOR UPDATE;
 SELECT COALESCE(sum(amount),0) INTO already_allocated FROM pos_payment_allocations
  WHERE company_id=NEW.company_id AND payment_id=NEW.payment_id AND id<>NEW.id AND NOT is_reversed;
 IF NEW.is_reversed THEN RETURN NEW; END IF;
 IF already_allocated+NEW.amount>parent_amount THEN
  RAISE EXCEPTION 'Payment allocations exceed payment amount';
 END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_validate_payment_allocation ON pos_payment_allocations;
CREATE TRIGGER trg_pos_validate_payment_allocation BEFORE INSERT OR UPDATE ON pos_payment_allocations
 FOR EACH ROW EXECUTE FUNCTION pos_validate_payment_allocation();

CREATE OR REPLACE FUNCTION pos_validate_supplier_allocation() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE parent_amount numeric(19,4); already_allocated numeric(19,4);
BEGIN
 SELECT amount INTO parent_amount FROM pos_supplier_payments
  WHERE company_id=NEW.company_id AND id=NEW.supplier_payment_id FOR UPDATE;
 SELECT COALESCE(sum(amount),0) INTO already_allocated FROM pos_supplier_payment_allocations
  WHERE company_id=NEW.company_id AND supplier_payment_id=NEW.supplier_payment_id AND id<>NEW.id AND NOT is_reversed;
 IF NEW.is_reversed THEN RETURN NEW; END IF;
 IF already_allocated+NEW.amount>parent_amount THEN
  RAISE EXCEPTION 'Supplier payment allocations exceed payment amount';
 END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_validate_supplier_allocation ON pos_supplier_payment_allocations;
CREATE TRIGGER trg_pos_validate_supplier_allocation BEFORE INSERT OR UPDATE ON pos_supplier_payment_allocations
 FOR EACH ROW EXECUTE FUNCTION pos_validate_supplier_allocation();

CREATE OR REPLACE FUNCTION pos_allocation_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
 IF TG_OP='DELETE' THEN RAISE EXCEPTION 'Allocation rows cannot be deleted'; END IF;
 IF OLD.company_id<>NEW.company_id OR OLD.payment_id<>NEW.payment_id OR OLD.sales_invoice_id<>NEW.sales_invoice_id
    OR OLD.customer_id<>NEW.customer_id OR OLD.amount<>NEW.amount THEN
  RAISE EXCEPTION 'Allocation identity and amount are immutable';
 END IF;
 IF OLD.is_reversed AND NOT NEW.is_reversed THEN RAISE EXCEPTION 'Reversed allocation cannot be reactivated'; END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_payment_allocation_append_only ON pos_payment_allocations;
CREATE TRIGGER trg_pos_payment_allocation_append_only BEFORE UPDATE OR DELETE ON pos_payment_allocations
 FOR EACH ROW EXECUTE FUNCTION pos_allocation_append_only();

CREATE OR REPLACE FUNCTION pos_supplier_allocation_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
 IF TG_OP='DELETE' THEN RAISE EXCEPTION 'Allocation rows cannot be deleted'; END IF;
 IF OLD.company_id<>NEW.company_id OR OLD.supplier_payment_id<>NEW.supplier_payment_id
    OR OLD.purchase_invoice_id<>NEW.purchase_invoice_id OR OLD.supplier_id<>NEW.supplier_id OR OLD.amount<>NEW.amount THEN
  RAISE EXCEPTION 'Supplier allocation identity and amount are immutable';
 END IF;
 IF OLD.is_reversed AND NOT NEW.is_reversed THEN RAISE EXCEPTION 'Reversed allocation cannot be reactivated'; END IF;
 RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS trg_pos_supplier_allocation_append_only ON pos_supplier_payment_allocations;
CREATE TRIGGER trg_pos_supplier_allocation_append_only BEFORE UPDATE OR DELETE ON pos_supplier_payment_allocations
 FOR EACH ROW EXECUTE FUNCTION pos_supplier_allocation_append_only();
