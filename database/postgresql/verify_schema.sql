-- CI schema acceptance checks for AHT POS PostgreSQL.
DO $$
DECLARE missing text[];
BEGIN
 SELECT array_agg(t) INTO missing
 FROM unnest(ARRAY[
  'pos_tax_profiles','pos_categories','pos_units','pos_products','pos_product_units','pos_product_barcodes','pos_product_prices',
  'pos_customers','pos_suppliers','pos_payment_methods','pos_company_settings','pos_price_lists','pos_price_list_items',
  'pos_stock_balances','pos_stock_documents','pos_stock_document_lines','pos_stock_transfers','pos_stock_transfer_lines',
  'pos_stock_counts','pos_stock_count_lines','pos_stock_movements','pos_purchase_invoices','pos_purchase_invoice_lines',
  'pos_supplier_payments','pos_supplier_payment_allocations','pos_purchase_returns','pos_purchase_return_lines',
  'pos_sales_invoices','pos_sales_invoice_lines','pos_sales_returns','pos_sales_return_lines','pos_payments',
  'pos_payment_allocations','pos_cash_registers','pos_cash_shifts','pos_cash_transactions','pos_accounts','pos_fiscal_periods',
  'pos_journal_entries','pos_journal_entry_lines','pos_posting_rules','pos_restaurant_areas','pos_restaurant_tables',
  'pos_restaurant_orders','pos_restaurant_order_lines','pos_recipes','pos_recipe_lines','pos_kitchen_tickets',
  'pos_modifier_groups','pos_modifier_options','pos_product_modifier_groups','pos_restaurant_order_line_modifiers',
  'pos_devices','pos_sync_operations','pos_sync_conflicts','pos_audit_logs'
 ]) AS t
 WHERE to_regclass(t) IS NULL;
 IF missing IS NOT NULL THEN RAISE EXCEPTION 'Missing POS schema tables: %',missing; END IF;
 IF (SELECT count(*) FROM pg_constraint WHERE conname IN (
  'fk_core_warehouse_branch_tenant','fk_pos_stock_balance_warehouse_tenant',
  'fk_pos_sales_return_invoice_customer','fk_pos_payment_invoice_customer_tenant',
  'ex_pos_fiscal_period_no_overlap'
 )) <> 5 THEN RAISE EXCEPTION 'Required tenant or fiscal constraints are missing'; END IF;
END $$;

-- Verify tenant-safe organization references and exactly-one-base-unit invariant.
BEGIN;
DO $$
DECLARE ca uuid:=gen_random_uuid(); cb uuid:=gen_random_uuid(); ba uuid:=gen_random_uuid(); bb uuid:=gen_random_uuid();
 wa uuid:=gen_random_uuid(); wb uuid:=gen_random_uuid(); u uuid:=gen_random_uuid(); p uuid:=gen_random_uuid();
BEGIN
 INSERT INTO core_company(id,code,name,currency_code,time_zone_id,is_active,created_at_utc)
 VALUES(ca,'CI-'||left(ca::text,8),'CI Company A','EGP','Africa/Cairo',true,now()),
       (cb,'CI-'||left(cb::text,8),'CI Company B','EGP','Africa/Cairo',true,now());
 INSERT INTO core_branch(id,company_id,code,name,is_active,created_at_utc)
 VALUES(ba,ca,'MAIN','Main',true,now()),(bb,cb,'MAIN','Main',true,now());
 INSERT INTO core_warehouse(id,company_id,branch_id,code,name,is_active)
 VALUES(wa,ca,ba,'WH','Warehouse A',true),(wb,cb,bb,'WH','Warehouse B',true);

 BEGIN
  INSERT INTO core_warehouse(id,company_id,branch_id,code,name,is_active)
  VALUES(gen_random_uuid(),ca,bb,'BAD','Cross tenant',true);
  RAISE EXCEPTION 'Cross-company warehouse/branch link was unexpectedly accepted';
 EXCEPTION WHEN foreign_key_violation THEN NULL;
 END;

 INSERT INTO pos_units(id,company_id,code,name,decimal_places,is_active) VALUES(u,ca,'EA','Each',0,true);
 INSERT INTO pos_products(id,company_id,base_unit_id,sku,name,product_type,track_inventory,is_active)
 VALUES(p,ca,u,'CI-'||left(p::text,8),'CI Product',1,true,true);
 INSERT INTO pos_product_units(id,company_id,product_id,unit_id,conversion_to_base,is_base,is_active)
 VALUES(gen_random_uuid(),ca,p,u,1,true,true);
 SET CONSTRAINTS ALL IMMEDIATE;
END $$;
ROLLBACK;
