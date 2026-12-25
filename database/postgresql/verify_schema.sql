-- CI schema acceptance checks for AHT POS PostgreSQL.
DO $$
DECLARE missing text[]; pos_table_count integer; rls_table_count integer; rls_policy_count integer;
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
 IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name='pos_stock_balances' AND column_name='id') THEN
  RAISE EXCEPTION 'Stock balances surrogate key is missing';
 END IF;
 IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name='pos_product_modifier_groups' AND column_name='id') THEN
  RAISE EXCEPTION 'Product modifier group surrogate key is missing';
 END IF;
 IF (SELECT count(*) FROM pg_indexes WHERE schemaname=current_schema() AND indexname IN (
  'ix_pos_sales_invoices_branch_date','ix_pos_stock_movements_source_doc',
  'ix_pos_cash_transactions_shift_date','ix_pos_sync_conflicts_open'
 )) <> 4 THEN RAISE EXCEPTION 'Required POS query indexes are missing'; END IF;
 IF (SELECT count(*) FROM pg_constraint WHERE conname IN (
  'fk_core_warehouse_branch_tenant','fk_pos_stock_balance_warehouse_tenant',
  'fk_pos_sales_return_invoice_customer','fk_pos_payment_invoice_customer_tenant',
  'ex_pos_fiscal_period_no_overlap','fk_pos_stock_count_warehouse_tenant',
  'fk_pos_cash_transaction_shift_branch','fk_pos_restaurant_order_table_branch',
  'ck_pos_sales_invoice_status_posted','ck_pos_payment_status_posted','ex_pos_fiscal_period_no_overlap'
 )) <> 10 THEN RAISE EXCEPTION 'Required tenant or fiscal constraints are missing'; END IF;
 IF (SELECT count(*) FROM pg_constraint WHERE conname IN (
  'fk_pos_payments_branch_tenant_v4','fk_pos_stock_document_branch_warehouse_v4',
  'fk_pos_purchase_invoice_branch_warehouse_v4','fk_pos_purchase_return_branch_warehouse_v4',
  'fk_pos_sales_invoice_branch_warehouse_v4','fk_pos_sales_return_branch_warehouse_v4',
  'fk_pos_sales_invoice_device_tenant_v4','fk_pos_product_base_unit_mapping_v4',
  'ck_pos_sales_line_values_v4','ck_pos_purchase_line_values_v4',
  'ck_pos_sales_return_line_values_v4','ck_pos_purchase_return_line_values_v4'
 )) <> 12 THEN RAISE EXCEPTION 'Required v4 integrity constraints are missing'; END IF;
 IF (SELECT count(*) FROM pg_trigger
     WHERE tgname='trg_pos_line_immutable_v4' AND NOT tgisinternal) <> 8 THEN
  RAISE EXCEPTION 'Posted-line immutability triggers are incomplete';
 END IF;
 SELECT count(*) INTO pos_table_count FROM pg_class c
  JOIN pg_namespace n ON n.oid=c.relnamespace
  WHERE n.nspname=current_schema() AND c.relkind='r' AND left(c.relname,4)='pos_';
 SELECT count(*) INTO rls_table_count FROM pg_class c
  JOIN pg_namespace n ON n.oid=c.relnamespace
  WHERE n.nspname=current_schema() AND c.relkind='r' AND left(c.relname,4)='pos_'
    AND c.relrowsecurity AND c.relforcerowsecurity;
 SELECT count(*) INTO rls_policy_count FROM pg_policy p
  JOIN pg_class c ON c.oid=p.polrelid
  JOIN pg_namespace n ON n.oid=c.relnamespace
  WHERE n.nspname=current_schema() AND left(c.relname,4)='pos_'
    AND p.polname='aht_company_isolation_v1';
 IF pos_table_count=0 OR rls_table_count<>pos_table_count OR rls_policy_count<>pos_table_count THEN
  RAISE EXCEPTION 'Company RLS is not enabled and forced on every POS table';
 END IF;
 IF (SELECT count(*) FROM pg_constraint WHERE conname IN (
  'fk_core_branchmembership_company_member','fk_core_branchmembership_company_branch'
 )) <> 2 THEN
  RAISE EXCEPTION 'Company and branch membership tenant foreign keys are missing';
 END IF;
END $$;

-- Transactional smoke tests for tenant isolation, base units, allocations, journals and immutability.
BEGIN;
DO $$
DECLARE
 ca uuid:=gen_random_uuid(); cb uuid:=gen_random_uuid(); ba uuid:=gen_random_uuid(); bb uuid:=gen_random_uuid(); bad_branch uuid:=gen_random_uuid();
 wa uuid:=gen_random_uuid(); wb uuid:=gen_random_uuid(); u uuid:=gen_random_uuid(); p uuid:=gen_random_uuid();
 cust uuid:=gen_random_uuid(); pm uuid:=gen_random_uuid(); inv1 uuid:=gen_random_uuid(); inv2 uuid:=gen_random_uuid();
 pay uuid:=gen_random_uuid(); acc1 uuid:=gen_random_uuid(); acc2 uuid:=gen_random_uuid(); period_id uuid:=gen_random_uuid();
 je uuid:=gen_random_uuid(); bad_je uuid:=gen_random_uuid(); blocked boolean;
 movement uuid:=gen_random_uuid(); sale_line uuid:=gen_random_uuid(); ret1 uuid:=gen_random_uuid(); ret2 uuid:=gen_random_uuid(); bad_unit uuid; bad_unit2 uuid; device_b uuid:=gen_random_uuid(); recipe_id uuid;
BEGIN
 INSERT INTO core_company(id,code,name,currency_code,time_zone_id,is_active,created_at_utc)
 VALUES(ca,'CI-'||left(ca::text,8),'CI Company A','EGP','Africa/Cairo',true,now()),
       (cb,'CI-'||left(cb::text,8),'CI Company B','EGP','Africa/Cairo',true,now());
 INSERT INTO core_branch(id,company_id,code,name,is_active,created_at_utc)
 VALUES(ba,ca,'MAIN','Main',true,now()),(bb,cb,'MAIN','Main',true,now()),(bad_branch,ca,'ALT','Alt',true,now());
 INSERT INTO core_warehouse(id,company_id,branch_id,code,name,is_active)
 VALUES(wa,ca,ba,'WH','Warehouse A',true),(wb,cb,bb,'WH','Warehouse B',true);
 INSERT INTO pos_devices(id,company_id,branch_id,device_code,device_name,is_active)
 VALUES(device_b,cb,bb,'CI-DEVICE-B','Company B device',true);


 blocked:=false;
 BEGIN
  INSERT INTO core_warehouse(id,company_id,branch_id,code,name,is_active)
  VALUES(gen_random_uuid(),ca,bb,'BAD','Cross tenant',true);
 EXCEPTION WHEN foreign_key_violation THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Cross-company warehouse/branch link was accepted'; END IF;
 blocked:=false;
 BEGIN
  INSERT INTO pos_sales_invoices(id,company_id,branch_id,warehouse_id,document_no,business_date,currency_code,
   subtotal,discount_total,tax_total,grand_total,idempotency_key)
  VALUES(gen_random_uuid(),ca,bad_branch,wa,'CI-BAD-BRANCH-WH',current_date,'EGP',0,0,0,0,'CI-BAD-BRANCH-WH');
 EXCEPTION WHEN foreign_key_violation THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Sales invoice with warehouse from another branch was accepted'; END IF;
 blocked:=false;
 BEGIN
  INSERT INTO pos_sales_invoices(id,company_id,branch_id,warehouse_id,device_id,document_no,business_date,currency_code,
   subtotal,discount_total,tax_total,grand_total,idempotency_key)
  VALUES(gen_random_uuid(),ca,ba,wa,device_b,'CI-CROSS-COMPANY-DEVICE',current_date,'EGP',0,0,0,0,'CI-CROSS-COMPANY-DEVICE');
 EXCEPTION WHEN foreign_key_violation THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Sales invoice with another company device was accepted'; END IF;



 INSERT INTO pos_units(id,company_id,code,name,decimal_places,is_active) VALUES(u,ca,'EA','Each',0,true);
 INSERT INTO pos_products(id,company_id,base_unit_id,sku,name,product_type,track_inventory,is_active)
 VALUES(p,ca,u,'CI-'||left(p::text,8),'CI Product',1,true,true);
 INSERT INTO pos_product_units(id,company_id,product_id,unit_id,conversion_to_base,is_base,is_active)
 VALUES(gen_random_uuid(),ca,p,u,1,true,true);

 INSERT INTO pos_customers(id,company_id,code,name,is_active) VALUES(cust,ca,'WALKIN','Walk-in',true);
 INSERT INTO pos_payment_methods(id,company_id,code,name,is_cash,is_active) VALUES(pm,ca,'CASH','Cash',true,true);
 INSERT INTO pos_sales_invoices(id,company_id,branch_id,warehouse_id,customer_id,document_no,business_date,currency_code,
  subtotal,discount_total,tax_total,grand_total,idempotency_key)
 VALUES(inv1,ca,ba,wa,cust,'CI-INV-1',current_date,'EGP',100,0,0,100,'CI-INV-1'),
       (inv2,ca,ba,wa,cust,'CI-INV-2',current_date,'EGP',100,0,0,100,'CI-INV-2');
 INSERT INTO pos_payments(id,company_id,branch_id,customer_id,payment_method_id,method_code_snapshot,method_name_snapshot,
  is_cash_snapshot,amount,direction,idempotency_key)
 VALUES(pay,ca,ba,cust,pm,'CASH','Cash',true,100,1,'CI-PAY-1');
 INSERT INTO pos_payment_allocations(id,company_id,payment_id,sales_invoice_id,amount,customer_id)
 VALUES(gen_random_uuid(),ca,pay,inv1,70,cust);

 blocked:=false;
 BEGIN
  INSERT INTO pos_payment_allocations(id,company_id,payment_id,sales_invoice_id,amount,customer_id)
  VALUES(gen_random_uuid(),ca,pay,inv2,40,cust);
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Over-allocation of customer payment was accepted'; END IF;

 INSERT INTO pos_sales_invoice_lines(id,company_id,invoice_id,line_number,product_id,unit_id,quantity,conversion_snapshot,
  base_quantity,unit_price,discount_amount,tax_rate_snapshot,tax_inclusive_snapshot,tax_amount,line_net,line_total,
  cogs_unit_cost_snapshot,cogs_amount,description_snapshot)
 VALUES(sale_line,ca,inv1,1,p,u,2,1,2,50,0,0,false,0,100,100,5,10,'CI Product');
 UPDATE pos_sales_invoices SET status=1,posted_at=now() WHERE company_id=ca AND id=inv1;
 -- Posted invoice lines cannot be edited, deleted, inserted, or moved to another document.
 blocked:=false;
 BEGIN
  UPDATE pos_sales_invoice_lines SET description_snapshot='tampered' WHERE company_id=ca AND id=sale_line;
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Posted sales invoice line mutation was accepted'; END IF;
 blocked:=false;
 BEGIN
  DELETE FROM pos_sales_invoice_lines WHERE company_id=ca AND id=sale_line;
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Posted sales invoice line deletion was accepted'; END IF;
 blocked:=false;
 BEGIN
  UPDATE pos_sales_invoice_lines SET invoice_id=inv2 WHERE company_id=ca AND id=sale_line;
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Moving a line out of a posted invoice was accepted'; END IF;

 -- A mismatched quantity conversion must be rejected.
 blocked:=false;
 BEGIN
  INSERT INTO pos_sales_invoice_lines(id,company_id,invoice_id,line_number,product_id,unit_id,quantity,
   conversion_snapshot,base_quantity,unit_price,discount_amount,tax_rate_snapshot,tax_inclusive_snapshot,
   tax_amount,line_net,line_total,cogs_unit_cost_snapshot,cogs_amount,description_snapshot)
  VALUES(gen_random_uuid(),ca,inv2,1,p,u,2,1,3,50,0,0,false,0,100,100,5,10,'Bad conversion');
 EXCEPTION WHEN check_violation THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Mismatched base quantity was accepted'; END IF;

 -- A payment cannot be attached to a branch owned by another company.
 blocked:=false;
 BEGIN
  INSERT INTO pos_payments(id,company_id,branch_id,payment_method_id,method_code_snapshot,method_name_snapshot,
   is_cash_snapshot,amount,direction,idempotency_key)
  VALUES(gen_random_uuid(),ca,bb,pm,'CASH','Cash',true,1,1,'CI-CROSS-BRANCH-PAY');
 EXCEPTION WHEN foreign_key_violation THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Cross-company payment branch was accepted'; END IF;

 -- A product cannot declare a non-base product unit as its base unit.
 INSERT INTO pos_units(id,company_id,code,name,decimal_places,is_active)
 VALUES(gen_random_uuid(),ca,'BOX','Box',0,true);
 SELECT id INTO bad_unit FROM pos_units WHERE company_id=ca AND code='BOX';
 INSERT INTO pos_product_units(id,company_id,product_id,unit_id,conversion_to_base,is_base,is_active)
 VALUES(gen_random_uuid(),ca,p,bad_unit,2,false,true);
 blocked:=false;
 BEGIN
  UPDATE pos_products SET base_unit_id=bad_unit WHERE company_id=ca AND id=p;
  SET CONSTRAINTS ALL IMMEDIATE;
 EXCEPTION WHEN foreign_key_violation OR raise_exception THEN blocked:=true;
 END;
 SET CONSTRAINTS ALL DEFERRED;
 IF NOT blocked THEN RAISE EXCEPTION 'Mismatched product base unit was accepted'; END IF;
 INSERT INTO pos_recipes(id,company_id,product_id,version,yield_quantity,is_active)
 VALUES(gen_random_uuid(),ca,p,1,1,true) RETURNING id INTO recipe_id;
 INSERT INTO pos_units(id,company_id,code,name,decimal_places,is_active)
 VALUES(gen_random_uuid(),ca,'PACK','Pack',0,true) RETURNING id INTO bad_unit2;
 blocked:=false;
 BEGIN
  INSERT INTO pos_recipe_lines(id,company_id,recipe_id,ingredient_product_id,quantity,unit_id)
  VALUES(gen_random_uuid(),ca,recipe_id,p,1,bad_unit2);
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Recipe accepted a unit not configured for its ingredient product'; END IF;



 INSERT INTO pos_sales_returns(id,company_id,branch_id,warehouse_id,sales_invoice_id,customer_id,document_no,business_date,
  status,subtotal,discount_total,tax_total,grand_total,idempotency_key)
 VALUES(ret1,ca,ba,wa,inv1,cust,'CI-RET-1',current_date,0,50,0,0,50,'CI-RET-1');
 INSERT INTO pos_sales_return_lines(id,company_id,sales_return_id,sales_invoice_line_id,product_id,unit_id,quantity,
  conversion_snapshot,base_quantity,unit_price_snapshot,discount_amount,tax_rate_snapshot,tax_inclusive_snapshot,
  tax_amount,line_net,line_total,cogs_unit_cost_snapshot,cogs_amount,description_snapshot)
 VALUES(gen_random_uuid(),ca,ret1,sale_line,p,u,1,1,1,50,0,0,false,0,50,50,5,5,'CI Product');
 UPDATE pos_sales_returns SET status=1,posted_at=now() WHERE company_id=ca AND id=ret1;
 SET CONSTRAINTS ALL IMMEDIATE;
 SET CONSTRAINTS ALL DEFERRED;

 INSERT INTO pos_sales_returns(id,company_id,branch_id,warehouse_id,sales_invoice_id,customer_id,document_no,business_date,
  status,subtotal,discount_total,tax_total,grand_total,idempotency_key)
 VALUES(ret2,ca,ba,wa,inv1,cust,'CI-RET-2',current_date,0,100,0,0,100,'CI-RET-2');
 INSERT INTO pos_sales_return_lines(id,company_id,sales_return_id,sales_invoice_line_id,product_id,unit_id,quantity,
  conversion_snapshot,base_quantity,unit_price_snapshot,discount_amount,tax_rate_snapshot,tax_inclusive_snapshot,
  tax_amount,line_net,line_total,cogs_unit_cost_snapshot,cogs_amount,description_snapshot)
 VALUES(gen_random_uuid(),ca,ret2,sale_line,p,u,2,1,2,50,0,0,false,0,100,100,5,10,'CI Product');
 blocked:=false;
 BEGIN
  UPDATE pos_sales_returns SET status=1,posted_at=now() WHERE company_id=ca AND id=ret2;
  SET CONSTRAINTS ALL IMMEDIATE;
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Sales returns above original sold quantity were accepted'; END IF;
 SET CONSTRAINTS ALL DEFERRED;

 blocked:=false;
 BEGIN
  INSERT INTO pos_stock_balances(company_id,warehouse_id,product_id,quantity_on_hand,average_unit_cost)
  VALUES(ca,wa,p,-1,5);
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Negative stock was accepted while company policy disallows it'; END IF;

 INSERT INTO pos_accounts(id,company_id,code,name,account_type,is_posting,is_active)
 VALUES(acc1,ca,'1000','Cash',1,true,true),(acc2,ca,'4000','Sales',4,true,true);
 INSERT INTO pos_fiscal_periods(id,company_id,code,starts_on,ends_on,status)
 VALUES(period_id,ca,'FY-CI',current_date-10,current_date+10,0);
 INSERT INTO pos_journal_entries(id,company_id,branch_id,fiscal_period_id,entry_no,entry_date,status)
 VALUES(je,ca,ba,period_id,'CI-JE-1',current_date,0);
 INSERT INTO pos_journal_entry_lines(id,company_id,journal_entry_id,account_id,line_number,debit,credit)
 VALUES(gen_random_uuid(),ca,je,acc1,1,100,0),(gen_random_uuid(),ca,je,acc2,2,0,100);
 UPDATE pos_journal_entries SET status=1,posted_at=now() WHERE company_id=ca AND id=je;
 SET CONSTRAINTS ALL IMMEDIATE;

 INSERT INTO pos_journal_entries(id,company_id,branch_id,fiscal_period_id,entry_no,entry_date,status)
 VALUES(bad_je,ca,ba,period_id,'CI-JE-BAD',current_date,0);
 INSERT INTO pos_journal_entry_lines(id,company_id,journal_entry_id,account_id,line_number,debit,credit)
 VALUES(gen_random_uuid(),ca,bad_je,acc1,1,50,0);
 blocked:=false;
 BEGIN
  UPDATE pos_journal_entries SET status=1,posted_at=now() WHERE company_id=ca AND id=bad_je;
  SET CONSTRAINTS ALL IMMEDIATE;
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Unbalanced journal entry was posted'; END IF;
 SET CONSTRAINTS ALL DEFERRED;

 INSERT INTO pos_stock_movements(id,company_id,branch_id,warehouse_id,product_id,movement_type,quantity_delta,
  unit_cost,occurred_at,idempotency_key)
 VALUES(movement,ca,ba,wa,p,1,1,5,now(),'CI-MOVE-1');
 blocked:=false;
 BEGIN
  UPDATE pos_stock_movements SET quantity_delta=2 WHERE id=movement;
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Stock movement history was mutable'; END IF;

 blocked:=false;
 BEGIN
  UPDATE pos_sales_invoices SET notes='tampered' WHERE id=inv1;
 EXCEPTION WHEN raise_exception THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'Posted sales invoice mutation was accepted'; END IF;
END $$;

-- Verify RLS using the restricted application role (including FORCE for table owners).
SET LOCAL ROLE aht_pos_app;
DO $$
DECLARE company_a uuid; company_b uuid; visible_count integer; blocked boolean;
BEGIN
 SELECT id INTO company_a FROM core_company WHERE name='CI Company A';
 SELECT id INTO company_b FROM core_company WHERE name='CI Company B';

 PERFORM set_config('aht.current_company_id','',true);
 SELECT count(*) INTO visible_count FROM pos_products;
 IF visible_count<>0 THEN RAISE EXCEPTION 'POS rows are visible without a company context'; END IF;

 PERFORM set_config('aht.current_company_id',company_a::text,true);
 SELECT count(*) INTO visible_count FROM pos_products WHERE company_id=company_a;
 IF visible_count<>1 THEN RAISE EXCEPTION 'Company A cannot read its own POS product'; END IF;
 SELECT count(*) INTO visible_count FROM pos_products WHERE company_id=company_b;
 IF visible_count<>0 THEN RAISE EXCEPTION 'Company A can read Company B POS data'; END IF;

 blocked:=false;
 BEGIN
  INSERT INTO pos_units(id,company_id,code,name,decimal_places,is_active)
  VALUES(gen_random_uuid(),company_b,'RLS-BLOCK','RLS blocked',0,true);
 EXCEPTION WHEN insufficient_privilege THEN blocked:=true;
 END;
 IF NOT blocked THEN RAISE EXCEPTION 'RLS allowed a cross-company POS insert'; END IF;
END $$;
RESET ROLE;
ROLLBACK;
