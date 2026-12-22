-- AHT POS PostgreSQL business schema v1
-- Applied after Django core organization migration. Idempotent for CI/development.
CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TABLE IF NOT EXISTS pos_tax_profiles (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 code varchar(30) NOT NULL, name varchar(100) NOT NULL, rate numeric(9,4) NOT NULL CHECK(rate BETWEEN 0 AND 100),
 is_inclusive boolean NOT NULL DEFAULT false, is_active boolean NOT NULL DEFAULT true,
 UNIQUE(company_id,id), UNIQUE(company_id,code)
);
CREATE TABLE IF NOT EXISTS pos_categories (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 parent_id uuid NULL, code varchar(40) NOT NULL, name varchar(150) NOT NULL, is_active boolean NOT NULL DEFAULT true,
 UNIQUE(company_id,id), UNIQUE(company_id,code),
 FOREIGN KEY(company_id,parent_id) REFERENCES pos_categories(company_id,id) ON DELETE RESTRICT,
 CHECK(parent_id IS NULL OR parent_id<>id)
);
CREATE TABLE IF NOT EXISTS pos_units (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 code varchar(20) NOT NULL, name varchar(80) NOT NULL, decimal_places smallint NOT NULL DEFAULT 3 CHECK(decimal_places BETWEEN 0 AND 4),
 is_active boolean NOT NULL DEFAULT true, UNIQUE(company_id,id), UNIQUE(company_id,code)
);
CREATE TABLE IF NOT EXISTS pos_products (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 category_id uuid NULL, base_unit_id uuid NOT NULL, tax_profile_id uuid NULL, sku varchar(60) NOT NULL,
 name varchar(200) NOT NULL, description varchar(1000), product_type smallint NOT NULL DEFAULT 1 CHECK(product_type IN(1,2,3)),
 track_inventory boolean NOT NULL DEFAULT true, is_active boolean NOT NULL DEFAULT true, created_at timestamptz NOT NULL DEFAULT now(),
 UNIQUE(company_id,id), UNIQUE(company_id,sku),
 FOREIGN KEY(company_id,category_id) REFERENCES pos_categories(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,base_unit_id) REFERENCES pos_units(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,tax_profile_id) REFERENCES pos_tax_profiles(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_product_units (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, product_id uuid NOT NULL, unit_id uuid NOT NULL,
 conversion_to_base numeric(19,6) NOT NULL CHECK(conversion_to_base>0), is_base boolean NOT NULL DEFAULT false,
 is_active boolean NOT NULL DEFAULT true, UNIQUE(company_id,id), UNIQUE(company_id,product_id,unit_id),
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,unit_id) REFERENCES pos_units(company_id,id) ON DELETE RESTRICT,
 CHECK(NOT is_base OR conversion_to_base=1)
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_pos_product_one_base_unit ON pos_product_units(company_id,product_id) WHERE is_base;
CREATE TABLE IF NOT EXISTS pos_product_barcodes (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, product_id uuid NOT NULL,
 barcode varchar(80) NOT NULL, is_primary boolean NOT NULL DEFAULT false,
 UNIQUE(company_id,id), UNIQUE(company_id,barcode),
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_pos_barcode_one_primary ON pos_product_barcodes(company_id,product_id) WHERE is_primary;
CREATE TABLE IF NOT EXISTS pos_product_prices (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, product_id uuid NOT NULL,
 price_type smallint NOT NULL DEFAULT 1, price numeric(19,4) NOT NULL CHECK(price>=0),
 effective_from timestamptz NOT NULL DEFAULT now(), effective_to timestamptz NULL,
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT,
 CHECK(effective_to IS NULL OR effective_to>effective_from)
);
CREATE TABLE IF NOT EXISTS pos_customers (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 code varchar(40) NOT NULL, name varchar(200) NOT NULL, phone varchar(40), email varchar(254), address varchar(500),
 tax_registration_no varchar(80), notes varchar(500), credit_limit numeric(19,4) CHECK(credit_limit IS NULL OR credit_limit>=0),
 is_active boolean NOT NULL DEFAULT true, UNIQUE(company_id,id), UNIQUE(company_id,code)
);
CREATE TABLE IF NOT EXISTS pos_suppliers (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 code varchar(40) NOT NULL, name varchar(200) NOT NULL, phone varchar(40), email varchar(254), address varchar(500),
 tax_registration_no varchar(80), notes varchar(500), is_active boolean NOT NULL DEFAULT true,
 UNIQUE(company_id,id), UNIQUE(company_id,code)
);
CREATE TABLE IF NOT EXISTS pos_payment_methods (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 code varchar(30) NOT NULL, name varchar(100) NOT NULL, is_cash boolean NOT NULL DEFAULT false, is_active boolean NOT NULL DEFAULT true,
 UNIQUE(company_id,id), UNIQUE(company_id,code)
);
CREATE TABLE IF NOT EXISTS pos_stock_balances (
 company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT, warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 product_id uuid NOT NULL, quantity_on_hand numeric(19,4) NOT NULL DEFAULT 0,
 average_unit_cost numeric(19,4) NOT NULL DEFAULT 0 CHECK(average_unit_cost>=0), updated_at timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(company_id,warehouse_id,product_id),
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_stock_documents (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 document_type smallint NOT NULL CHECK(document_type IN(1,2)), document_no varchar(50) NOT NULL,
 status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)), business_date date NOT NULL, occurred_at timestamptz NOT NULL,
 notes varchar(500), idempotency_key varchar(100) NOT NULL, created_at timestamptz NOT NULL DEFAULT now(), posted_at timestamptz,
 UNIQUE(company_id,id), UNIQUE(company_id,branch_id,document_type,document_no), UNIQUE(company_id,idempotency_key),
 CHECK((status=1 AND posted_at IS NOT NULL) OR (status<>1 AND posted_at IS NULL))
);
CREATE TABLE IF NOT EXISTS pos_stock_document_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, stock_document_id uuid NOT NULL,
 line_number integer NOT NULL, product_id uuid NOT NULL, unit_id uuid NOT NULL, quantity numeric(19,4) NOT NULL CHECK(quantity>0),
 conversion_snapshot numeric(19,6) NOT NULL CHECK(conversion_snapshot>0), base_quantity numeric(19,4) NOT NULL CHECK(base_quantity>0),
 unit_cost numeric(19,4) CHECK(unit_cost IS NULL OR unit_cost>=0), line_cost numeric(19,4) CHECK(line_cost IS NULL OR line_cost>=0),
 description_snapshot varchar(200), UNIQUE(company_id,stock_document_id,line_number),
 FOREIGN KEY(company_id,stock_document_id) REFERENCES pos_stock_documents(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id,unit_id) REFERENCES pos_product_units(company_id,product_id,unit_id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_stock_transfers (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 from_branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, from_warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 to_branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, to_warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 document_no varchar(50) NOT NULL, status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)), business_date date NOT NULL,
 occurred_at timestamptz NOT NULL, notes varchar(500), idempotency_key varchar(100) NOT NULL,
 created_at timestamptz NOT NULL DEFAULT now(), posted_at timestamptz, UNIQUE(company_id,id), UNIQUE(company_id,document_no),
 UNIQUE(company_id,idempotency_key), CHECK(from_warehouse_id<>to_warehouse_id),
 CHECK((status=1 AND posted_at IS NOT NULL) OR (status<>1 AND posted_at IS NULL))
);
CREATE TABLE IF NOT EXISTS pos_stock_transfer_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, transfer_id uuid NOT NULL,
 line_number integer NOT NULL, product_id uuid NOT NULL, unit_id uuid NOT NULL, quantity numeric(19,4) NOT NULL CHECK(quantity>0),
 conversion_snapshot numeric(19,6) NOT NULL CHECK(conversion_snapshot>0), base_quantity numeric(19,4) NOT NULL CHECK(base_quantity>0),
 description_snapshot varchar(200), UNIQUE(company_id,transfer_id,line_number),
 FOREIGN KEY(company_id,transfer_id) REFERENCES pos_stock_transfers(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id,unit_id) REFERENCES pos_product_units(company_id,product_id,unit_id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_stock_counts (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 document_no varchar(50) NOT NULL, status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2,3)), business_date date NOT NULL,
 snapshot_at timestamptz, submitted_at timestamptz, approved_at timestamptz, notes varchar(500), idempotency_key varchar(100) NOT NULL,
 created_at timestamptz NOT NULL DEFAULT now(), UNIQUE(company_id,id), UNIQUE(company_id,branch_id,document_no), UNIQUE(company_id,idempotency_key)
);
CREATE TABLE IF NOT EXISTS pos_stock_count_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, stock_count_id uuid NOT NULL,
 product_id uuid NOT NULL, system_quantity numeric(19,4) NOT NULL DEFAULT 0 CHECK(system_quantity>=0),
 counted_quantity numeric(19,4) CHECK(counted_quantity IS NULL OR counted_quantity>=0),
 average_cost_snapshot numeric(19,4) NOT NULL DEFAULT 0 CHECK(average_cost_snapshot>=0), is_counted boolean NOT NULL DEFAULT false,
 UNIQUE(company_id,stock_count_id,product_id),
 FOREIGN KEY(company_id,stock_count_id) REFERENCES pos_stock_counts(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT,
 CHECK((NOT is_counted AND counted_quantity IS NULL) OR (is_counted AND counted_quantity IS NOT NULL))
);
CREATE TABLE IF NOT EXISTS pos_stock_movements (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 product_id uuid NOT NULL, movement_type smallint NOT NULL, quantity_delta numeric(19,4) NOT NULL CHECK(quantity_delta<>0),
 unit_cost numeric(19,4) CHECK(unit_cost IS NULL OR unit_cost>=0), source_document_id uuid, source_document_type smallint,
 occurred_at timestamptz NOT NULL, idempotency_key varchar(100) NOT NULL, created_at timestamptz NOT NULL DEFAULT now(),
 UNIQUE(company_id,id), UNIQUE(company_id,idempotency_key),
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_purchase_invoices (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 supplier_id uuid NOT NULL, document_no varchar(50) NOT NULL, supplier_invoice_no varchar(80), business_date date NOT NULL, due_date date,
 status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)), currency_code char(3) NOT NULL DEFAULT 'EGP',
 exchange_rate numeric(19,6) NOT NULL DEFAULT 1 CHECK(exchange_rate>0), subtotal numeric(19,4) NOT NULL DEFAULT 0 CHECK(subtotal>=0),
 discount_total numeric(19,4) NOT NULL DEFAULT 0 CHECK(discount_total>=0), tax_total numeric(19,4) NOT NULL DEFAULT 0 CHECK(tax_total>=0),
 grand_total numeric(19,4) NOT NULL DEFAULT 0 CHECK(grand_total>=0), notes varchar(500), idempotency_key varchar(100) NOT NULL,
 created_at timestamptz NOT NULL DEFAULT now(), posted_at timestamptz, UNIQUE(company_id,id),
 UNIQUE(company_id,supplier_id,id), UNIQUE(company_id,branch_id,document_no), UNIQUE(company_id,idempotency_key),
 FOREIGN KEY(company_id,supplier_id) REFERENCES pos_suppliers(company_id,id) ON DELETE RESTRICT,
 CHECK((status=1 AND posted_at IS NOT NULL) OR (status<>1 AND posted_at IS NULL))
);
CREATE TABLE IF NOT EXISTS pos_purchase_invoice_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, invoice_id uuid NOT NULL, line_number integer NOT NULL,
 product_id uuid NOT NULL, unit_id uuid NOT NULL, quantity numeric(19,4) NOT NULL CHECK(quantity>0),
 conversion_snapshot numeric(19,6) NOT NULL CHECK(conversion_snapshot>0), base_quantity numeric(19,4) NOT NULL CHECK(base_quantity>0),
 unit_cost numeric(19,4) NOT NULL CHECK(unit_cost>=0), discount_amount numeric(19,4) NOT NULL DEFAULT 0 CHECK(discount_amount>=0),
 tax_profile_id uuid, tax_rate_snapshot numeric(9,4) NOT NULL DEFAULT 0, tax_inclusive_snapshot boolean NOT NULL DEFAULT false,
 tax_amount numeric(19,4) NOT NULL DEFAULT 0, line_net numeric(19,4) NOT NULL, line_total numeric(19,4) NOT NULL,
 description_snapshot varchar(200), UNIQUE(company_id,invoice_id,line_number), UNIQUE(company_id,id),
 FOREIGN KEY(company_id,invoice_id) REFERENCES pos_purchase_invoices(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id,unit_id) REFERENCES pos_product_units(company_id,product_id,unit_id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,tax_profile_id) REFERENCES pos_tax_profiles(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_supplier_payments (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 supplier_id uuid NOT NULL, purchase_invoice_id uuid, payment_method_id uuid NOT NULL,
 method_code_snapshot varchar(30) NOT NULL, method_name_snapshot varchar(100) NOT NULL, is_cash_snapshot boolean NOT NULL,
 payment_date date NOT NULL, amount numeric(19,4) NOT NULL CHECK(amount>0), reference varchar(100), notes varchar(500),
 status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)), idempotency_key varchar(100) NOT NULL,
 created_at timestamptz NOT NULL DEFAULT now(), posted_at timestamptz, UNIQUE(company_id,id), UNIQUE(company_id,idempotency_key),
 FOREIGN KEY(company_id,supplier_id) REFERENCES pos_suppliers(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,supplier_id,purchase_invoice_id) REFERENCES pos_purchase_invoices(company_id,supplier_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,payment_method_id) REFERENCES pos_payment_methods(company_id,id) ON DELETE RESTRICT,
 CHECK((status=1 AND posted_at IS NOT NULL) OR (status<>1 AND posted_at IS NULL))
);
CREATE TABLE IF NOT EXISTS pos_purchase_returns (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 supplier_id uuid NOT NULL, purchase_invoice_id uuid, document_no varchar(50) NOT NULL, business_date date NOT NULL,
 status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)), subtotal numeric(19,4) NOT NULL DEFAULT 0,
 discount_total numeric(19,4) NOT NULL DEFAULT 0, tax_total numeric(19,4) NOT NULL DEFAULT 0, grand_total numeric(19,4) NOT NULL DEFAULT 0,
 notes varchar(500), idempotency_key varchar(100) NOT NULL, created_at timestamptz NOT NULL DEFAULT now(), posted_at timestamptz,
 UNIQUE(company_id,id), UNIQUE(company_id,branch_id,document_no), UNIQUE(company_id,idempotency_key),
 FOREIGN KEY(company_id,supplier_id) REFERENCES pos_suppliers(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,supplier_id,purchase_invoice_id) REFERENCES pos_purchase_invoices(company_id,supplier_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_purchase_return_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, purchase_return_id uuid NOT NULL,
 line_number integer NOT NULL, purchase_invoice_line_id uuid, product_id uuid NOT NULL, unit_id uuid NOT NULL,
 quantity numeric(19,4) NOT NULL CHECK(quantity>0), conversion_snapshot numeric(19,6) NOT NULL CHECK(conversion_snapshot>0),
 base_quantity numeric(19,4) NOT NULL CHECK(base_quantity>0), return_unit_price numeric(19,4) NOT NULL CHECK(return_unit_price>=0),
 tax_rate_snapshot numeric(9,4) NOT NULL DEFAULT 0, tax_inclusive_snapshot boolean NOT NULL DEFAULT false,
 tax_amount numeric(19,4) NOT NULL DEFAULT 0, line_net numeric(19,4) NOT NULL, line_total numeric(19,4) NOT NULL,
 description_snapshot varchar(200), UNIQUE(company_id,purchase_return_id,line_number),
 FOREIGN KEY(company_id,purchase_return_id) REFERENCES pos_purchase_returns(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,purchase_invoice_line_id) REFERENCES pos_purchase_invoice_lines(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id,unit_id) REFERENCES pos_product_units(company_id,product_id,unit_id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_sales_invoices (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 customer_id uuid, document_no varchar(50) NOT NULL, device_id uuid, status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2,3)),
 business_date date NOT NULL, currency_code char(3) NOT NULL DEFAULT 'EGP', subtotal numeric(19,4) NOT NULL DEFAULT 0,
 discount_total numeric(19,4) NOT NULL DEFAULT 0, tax_total numeric(19,4) NOT NULL DEFAULT 0, grand_total numeric(19,4) NOT NULL DEFAULT 0,
 idempotency_key varchar(100) NOT NULL, notes varchar(500), customer_name_snapshot varchar(200),
 created_at timestamptz NOT NULL DEFAULT now(), posted_at timestamptz,
 UNIQUE(company_id,id), UNIQUE(company_id,branch_id,document_no), UNIQUE(company_id,idempotency_key),
 FOREIGN KEY(company_id,customer_id) REFERENCES pos_customers(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_sales_invoice_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, invoice_id uuid NOT NULL, line_number integer NOT NULL,
 product_id uuid NOT NULL, unit_id uuid NOT NULL, quantity numeric(19,4) NOT NULL CHECK(quantity>0),
 conversion_snapshot numeric(19,6) NOT NULL CHECK(conversion_snapshot>0), base_quantity numeric(19,4) NOT NULL CHECK(base_quantity>0),
 unit_price numeric(19,4) NOT NULL CHECK(unit_price>=0), discount_amount numeric(19,4) NOT NULL DEFAULT 0,
 tax_profile_id uuid, tax_rate_snapshot numeric(9,4) NOT NULL DEFAULT 0, tax_inclusive_snapshot boolean NOT NULL DEFAULT false,
 tax_amount numeric(19,4) NOT NULL DEFAULT 0, line_net numeric(19,4) NOT NULL, line_total numeric(19,4) NOT NULL,
 cogs_unit_cost_snapshot numeric(19,4) NOT NULL DEFAULT 0, cogs_amount numeric(19,4) NOT NULL DEFAULT 0,
 description_snapshot varchar(200), UNIQUE(company_id,invoice_id,line_number), UNIQUE(company_id,id),
 FOREIGN KEY(company_id,invoice_id) REFERENCES pos_sales_invoices(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id,unit_id) REFERENCES pos_product_units(company_id,product_id,unit_id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,tax_profile_id) REFERENCES pos_tax_profiles(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_sales_returns (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, warehouse_id uuid NOT NULL REFERENCES core_warehouse(id) ON DELETE RESTRICT,
 sales_invoice_id uuid NOT NULL, customer_id uuid, document_no varchar(50) NOT NULL, business_date date NOT NULL,
 status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)), subtotal numeric(19,4) NOT NULL DEFAULT 0,
 discount_total numeric(19,4) NOT NULL DEFAULT 0, tax_total numeric(19,4) NOT NULL DEFAULT 0, grand_total numeric(19,4) NOT NULL DEFAULT 0,
 notes varchar(500), idempotency_key varchar(100) NOT NULL, created_at timestamptz NOT NULL DEFAULT now(), posted_at timestamptz,
 UNIQUE(company_id,id), UNIQUE(company_id,branch_id,document_no), UNIQUE(company_id,idempotency_key),
 FOREIGN KEY(company_id,sales_invoice_id) REFERENCES pos_sales_invoices(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,customer_id) REFERENCES pos_customers(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_sales_return_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, sales_return_id uuid NOT NULL,
 sales_invoice_line_id uuid NOT NULL, product_id uuid NOT NULL, unit_id uuid NOT NULL,
 quantity numeric(19,4) NOT NULL CHECK(quantity>0), conversion_snapshot numeric(19,6) NOT NULL CHECK(conversion_snapshot>0),
 base_quantity numeric(19,4) NOT NULL CHECK(base_quantity>0), unit_price_snapshot numeric(19,4) NOT NULL,
 discount_amount numeric(19,4) NOT NULL, tax_rate_snapshot numeric(9,4) NOT NULL, tax_inclusive_snapshot boolean NOT NULL,
 tax_amount numeric(19,4) NOT NULL, line_net numeric(19,4) NOT NULL, line_total numeric(19,4) NOT NULL,
 cogs_unit_cost_snapshot numeric(19,4) NOT NULL, cogs_amount numeric(19,4) NOT NULL, description_snapshot varchar(200),
 UNIQUE(company_id,sales_return_id,sales_invoice_line_id),
 FOREIGN KEY(company_id,sales_return_id) REFERENCES pos_sales_returns(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,sales_invoice_line_id) REFERENCES pos_sales_invoice_lines(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id,unit_id) REFERENCES pos_product_units(company_id,product_id,unit_id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_payments (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, customer_id uuid, sales_invoice_id uuid, sales_return_id uuid,
 payment_method_id uuid NOT NULL, method_code_snapshot varchar(30) NOT NULL, method_name_snapshot varchar(100) NOT NULL,
 is_cash_snapshot boolean NOT NULL, amount numeric(19,4) NOT NULL CHECK(amount>0), direction smallint NOT NULL CHECK(direction IN(1,2)),
 reference_no varchar(100), received_at timestamptz NOT NULL DEFAULT now(), notes varchar(500),
 status smallint NOT NULL DEFAULT 1 CHECK(status IN(0,1,2)), idempotency_key varchar(100) NOT NULL, posted_at timestamptz,
 UNIQUE(company_id,id), UNIQUE(company_id,idempotency_key),
 FOREIGN KEY(company_id,customer_id) REFERENCES pos_customers(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,sales_invoice_id) REFERENCES pos_sales_invoices(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,sales_return_id) REFERENCES pos_sales_returns(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,payment_method_id) REFERENCES pos_payment_methods(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_cash_registers (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, code varchar(30) NOT NULL, name varchar(100) NOT NULL,
 is_active boolean NOT NULL DEFAULT true, UNIQUE(company_id,id), UNIQUE(company_id,branch_id,code)
);
CREATE TABLE IF NOT EXISTS pos_cash_shifts (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, register_id uuid NOT NULL REFERENCES pos_cash_registers(id) ON DELETE RESTRICT,
 status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)), opened_at timestamptz NOT NULL DEFAULT now(),
 opening_amount numeric(19,4) NOT NULL DEFAULT 0 CHECK(opening_amount>=0), closed_at timestamptz,
 counted_amount numeric(19,4), expected_amount numeric(19,4), closing_difference numeric(19,4), notes varchar(500), UNIQUE(company_id,id)
);
CREATE TABLE IF NOT EXISTS pos_cash_transactions (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, shift_id uuid NOT NULL REFERENCES pos_cash_shifts(id) ON DELETE RESTRICT,
 payment_id uuid, transaction_type smallint NOT NULL, amount numeric(19,4) NOT NULL CHECK(amount>0),
 description varchar(250), occurred_at timestamptz NOT NULL DEFAULT now(), idempotency_key varchar(100) NOT NULL,
 UNIQUE(company_id,idempotency_key)
);
CREATE TABLE IF NOT EXISTS pos_accounts (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 parent_id uuid, code varchar(40) NOT NULL, name varchar(150) NOT NULL, account_type smallint NOT NULL CHECK(account_type IN(1,2,3,4,5)),
 is_posting boolean NOT NULL DEFAULT true, is_active boolean NOT NULL DEFAULT true, UNIQUE(company_id,id), UNIQUE(company_id,code),
 FOREIGN KEY(company_id,parent_id) REFERENCES pos_accounts(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_fiscal_periods (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 code varchar(30) NOT NULL, starts_on date NOT NULL, ends_on date NOT NULL, status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)),
 UNIQUE(company_id,id), UNIQUE(company_id,code), CHECK(ends_on>=starts_on)
);
CREATE TABLE IF NOT EXISTS pos_journal_entries (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, fiscal_period_id uuid NOT NULL,
 entry_no varchar(50) NOT NULL, entry_date date NOT NULL, description varchar(500), status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2)),
 source_type varchar(50), source_id uuid, reversal_of_id uuid, created_at timestamptz NOT NULL DEFAULT now(), posted_at timestamptz,
 UNIQUE(company_id,id), UNIQUE(company_id,branch_id,entry_no),
 FOREIGN KEY(company_id,fiscal_period_id) REFERENCES pos_fiscal_periods(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,reversal_of_id) REFERENCES pos_journal_entries(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_journal_entry_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, journal_entry_id uuid NOT NULL,
 account_id uuid NOT NULL, line_number integer NOT NULL, debit numeric(19,4) NOT NULL DEFAULT 0 CHECK(debit>=0),
 credit numeric(19,4) NOT NULL DEFAULT 0 CHECK(credit>=0), description varchar(300),
 UNIQUE(company_id,journal_entry_id,line_number),
 FOREIGN KEY(company_id,journal_entry_id) REFERENCES pos_journal_entries(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,account_id) REFERENCES pos_accounts(company_id,id) ON DELETE RESTRICT,
 CHECK((debit>0 AND credit=0) OR (credit>0 AND debit=0))
);
CREATE TABLE IF NOT EXISTS pos_posting_rules (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 event_type varchar(60) NOT NULL, debit_account_id uuid, credit_account_id uuid, is_active boolean NOT NULL DEFAULT true,
 UNIQUE(company_id,event_type),
 FOREIGN KEY(company_id,debit_account_id) REFERENCES pos_accounts(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,credit_account_id) REFERENCES pos_accounts(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_restaurant_areas (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, code varchar(30) NOT NULL, name varchar(100) NOT NULL,
 UNIQUE(company_id,branch_id,code), UNIQUE(company_id,id)
);
CREATE TABLE IF NOT EXISTS pos_restaurant_tables (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, area_id uuid, code varchar(30) NOT NULL,
 name varchar(100) NOT NULL, capacity smallint NOT NULL DEFAULT 2 CHECK(capacity>0), status smallint NOT NULL DEFAULT 0,
 UNIQUE(company_id,branch_id,code), UNIQUE(company_id,id), FOREIGN KEY(company_id,area_id) REFERENCES pos_restaurant_areas(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_restaurant_orders (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, table_id uuid, order_no varchar(50) NOT NULL,
 order_type smallint NOT NULL CHECK(order_type IN(1,2,3)), status smallint NOT NULL DEFAULT 0,
 customer_id uuid, opened_at timestamptz NOT NULL DEFAULT now(), closed_at timestamptz, notes varchar(500),
 UNIQUE(company_id,branch_id,order_no), UNIQUE(company_id,id), FOREIGN KEY(company_id,table_id) REFERENCES pos_restaurant_tables(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,customer_id) REFERENCES pos_customers(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_restaurant_order_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, order_id uuid NOT NULL, product_id uuid NOT NULL,
 quantity numeric(19,4) NOT NULL CHECK(quantity>0), unit_price numeric(19,4) NOT NULL CHECK(unit_price>=0),
 notes varchar(300), status smallint NOT NULL DEFAULT 0, sent_to_kitchen_at timestamptz,
 FOREIGN KEY(company_id,order_id) REFERENCES pos_restaurant_orders(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_recipes (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, product_id uuid NOT NULL,
 version integer NOT NULL DEFAULT 1, yield_quantity numeric(19,4) NOT NULL DEFAULT 1 CHECK(yield_quantity>0),
 is_active boolean NOT NULL DEFAULT true, UNIQUE(company_id,product_id,version), UNIQUE(company_id,id),
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_recipe_lines (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, recipe_id uuid NOT NULL, ingredient_product_id uuid NOT NULL,
 quantity numeric(19,4) NOT NULL CHECK(quantity>0), unit_id uuid NOT NULL,
 FOREIGN KEY(company_id,recipe_id) REFERENCES pos_recipes(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,ingredient_product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,unit_id) REFERENCES pos_units(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_kitchen_tickets (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, order_id uuid NOT NULL,
 ticket_no varchar(50) NOT NULL, station_code varchar(40), status smallint NOT NULL DEFAULT 0,
 created_at timestamptz NOT NULL DEFAULT now(), completed_at timestamptz,
 UNIQUE(company_id,ticket_no), FOREIGN KEY(company_id,order_id) REFERENCES pos_restaurant_orders(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_devices (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid NOT NULL REFERENCES core_branch(id) ON DELETE RESTRICT, device_code varchar(60) NOT NULL,
 device_name varchar(120) NOT NULL, device_key_hash varchar(255), last_seen_at timestamptz, is_active boolean NOT NULL DEFAULT true,
 UNIQUE(company_id,id), UNIQUE(company_id,device_code)
);
CREATE TABLE IF NOT EXISTS pos_sync_operations (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, device_id uuid NOT NULL,
 idempotency_key varchar(100) NOT NULL, operation_type varchar(80) NOT NULL, payload jsonb NOT NULL,
 payload_hash bytea NOT NULL, status smallint NOT NULL DEFAULT 0 CHECK(status IN(0,1,2,3)),
 received_at timestamptz NOT NULL DEFAULT now(), processed_at timestamptz, result_reference_id uuid, error_code varchar(80),
 UNIQUE(company_id,device_id,idempotency_key), UNIQUE(company_id,id),
 FOREIGN KEY(company_id,device_id) REFERENCES pos_devices(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_sync_conflicts (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, sync_operation_id uuid NOT NULL,
 conflict_type varchar(80) NOT NULL, details jsonb NOT NULL DEFAULT '{}'::jsonb, resolution_status smallint NOT NULL DEFAULT 0,
 resolved_at timestamptz, resolution_notes varchar(500),
 FOREIGN KEY(company_id,sync_operation_id) REFERENCES pos_sync_operations(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_audit_logs (
 id bigserial PRIMARY KEY, company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 branch_id uuid, device_id uuid, actor_user_id varchar(450), action varchar(100) NOT NULL,
 entity_name varchar(128) NOT NULL, entity_id uuid, occurred_at timestamptz NOT NULL DEFAULT now(),
 details jsonb, correlation_id uuid
);

CREATE INDEX IF NOT EXISTS ix_pos_products_company_name ON pos_products(company_id,name);
CREATE INDEX IF NOT EXISTS ix_pos_products_category ON pos_products(company_id,category_id,is_active);
CREATE INDEX IF NOT EXISTS ix_pos_barcodes_product ON pos_product_barcodes(company_id,product_id);
CREATE INDEX IF NOT EXISTS ix_pos_stock_movement_product_date ON pos_stock_movements(company_id,warehouse_id,product_id,occurred_at DESC);
CREATE INDEX IF NOT EXISTS ix_pos_purchase_supplier_date ON pos_purchase_invoices(company_id,supplier_id,business_date DESC,status);
CREATE INDEX IF NOT EXISTS ix_pos_sales_customer_date ON pos_sales_invoices(company_id,customer_id,business_date DESC,status);
CREATE INDEX IF NOT EXISTS ix_pos_payments_customer_date ON pos_payments(company_id,customer_id,received_at DESC,status);
CREATE INDEX IF NOT EXISTS ix_pos_journal_entry_date ON pos_journal_entries(company_id,entry_date DESC,status);
CREATE INDEX IF NOT EXISTS ix_pos_restaurant_orders_branch_status ON pos_restaurant_orders(company_id,branch_id,status,opened_at DESC);
CREATE INDEX IF NOT EXISTS ix_pos_sync_pending ON pos_sync_operations(company_id,status,received_at);

-- Tenant-safe composite references back to the Django organization tables.
CREATE UNIQUE INDEX IF NOT EXISTS uq_core_branch_company_id ON core_branch(company_id,id);
CREATE UNIQUE INDEX IF NOT EXISTS uq_core_warehouse_company_id ON core_warehouse(company_id,id);
CREATE UNIQUE INDEX IF NOT EXISTS uq_core_warehouse_company_branch_id ON core_warehouse(company_id,branch_id,id);

DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_balance_warehouse_tenant') THEN
  ALTER TABLE pos_stock_balances ADD CONSTRAINT fk_pos_stock_balance_warehouse_tenant
   FOREIGN KEY(company_id,warehouse_id) REFERENCES core_warehouse(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_document_branch_tenant') THEN
  ALTER TABLE pos_stock_documents ADD CONSTRAINT fk_pos_stock_document_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_document_warehouse_tenant') THEN
  ALTER TABLE pos_stock_documents ADD CONSTRAINT fk_pos_stock_document_warehouse_tenant
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_purchase_invoice_branch_tenant') THEN
  ALTER TABLE pos_purchase_invoices ADD CONSTRAINT fk_pos_purchase_invoice_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_purchase_invoice_warehouse_tenant') THEN
  ALTER TABLE pos_purchase_invoices ADD CONSTRAINT fk_pos_purchase_invoice_warehouse_tenant
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_purchase_return_branch_tenant') THEN
  ALTER TABLE pos_purchase_returns ADD CONSTRAINT fk_pos_purchase_return_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_purchase_return_warehouse_tenant') THEN
  ALTER TABLE pos_purchase_returns ADD CONSTRAINT fk_pos_purchase_return_warehouse_tenant
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_sales_invoice_branch_tenant') THEN
  ALTER TABLE pos_sales_invoices ADD CONSTRAINT fk_pos_sales_invoice_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_sales_invoice_warehouse_tenant') THEN
  ALTER TABLE pos_sales_invoices ADD CONSTRAINT fk_pos_sales_invoice_warehouse_tenant
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_sales_return_branch_tenant') THEN
  ALTER TABLE pos_sales_returns ADD CONSTRAINT fk_pos_sales_return_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_sales_return_warehouse_tenant') THEN
  ALTER TABLE pos_sales_returns ADD CONSTRAINT fk_pos_sales_return_warehouse_tenant
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

-- Indexes used by daily cashier, stock ledger, supplier/customer statements and reporting.
CREATE INDEX IF NOT EXISTS ix_pos_stock_documents_warehouse_date ON pos_stock_documents(company_id,warehouse_id,business_date DESC,status);
CREATE INDEX IF NOT EXISTS ix_pos_stock_counts_warehouse_status ON pos_stock_counts(company_id,warehouse_id,status);
CREATE INDEX IF NOT EXISTS ix_pos_purchase_return_supplier_date ON pos_purchase_returns(company_id,supplier_id,business_date DESC,status);
CREATE INDEX IF NOT EXISTS ix_pos_sales_return_invoice ON pos_sales_returns(company_id,sales_invoice_id,status);
CREATE INDEX IF NOT EXISTS ix_pos_sales_return_line_original ON pos_sales_return_lines(company_id,sales_invoice_line_id);
CREATE INDEX IF NOT EXISTS ix_pos_cash_shifts_register_status ON pos_cash_shifts(company_id,register_id,status);
CREATE INDEX IF NOT EXISTS ix_pos_kitchen_tickets_order_status ON pos_kitchen_tickets(company_id,order_id,status);

-- A product must have exactly one base product-unit mapping at transaction commit.
CREATE OR REPLACE FUNCTION pos_assert_product_base_unit() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE target_company uuid; target_product uuid;
BEGIN
 IF TG_TABLE_NAME = 'pos_products' THEN
  target_company := COALESCE(NEW.company_id, OLD.company_id);
  target_product := COALESCE(NEW.id, OLD.id);
 ELSE
  target_company := COALESCE(NEW.company_id, OLD.company_id);
  target_product := COALESCE(NEW.product_id, OLD.product_id);
 END IF;
 IF EXISTS (SELECT 1 FROM pos_products p WHERE p.company_id=target_company AND p.id=target_product)
    AND (SELECT count(*) FROM pos_product_units u WHERE u.company_id=target_company AND u.product_id=target_product AND u.is_base) <> 1 THEN
   RAISE EXCEPTION 'Product % must have exactly one base unit mapping', target_product;
 END IF;
 RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_pos_product_base_unit_from_product ON pos_products;
CREATE CONSTRAINT TRIGGER trg_pos_product_base_unit_from_product
 AFTER INSERT OR UPDATE ON pos_products DEFERRABLE INITIALLY DEFERRED
 FOR EACH ROW EXECUTE FUNCTION pos_assert_product_base_unit();
DROP TRIGGER IF EXISTS trg_pos_product_base_unit_from_unit ON pos_product_units;
CREATE CONSTRAINT TRIGGER trg_pos_product_base_unit_from_unit
 AFTER INSERT OR UPDATE OR DELETE ON pos_product_units DEFERRABLE INITIALLY DEFERRED
 FOR EACH ROW EXECUTE FUNCTION pos_assert_product_base_unit();

-- Close the remaining tenant-scope gaps on branch and warehouse references.
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_core_warehouse_branch_tenant') THEN
  ALTER TABLE core_warehouse ADD CONSTRAINT fk_core_warehouse_branch_tenant
   FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

DO $$
DECLARE t text; c text;
BEGIN
 FOREACH t IN ARRAY ARRAY[
  'pos_stock_counts','pos_stock_movements','pos_cash_registers','pos_cash_shifts',
  'pos_cash_transactions','pos_journal_entries','pos_restaurant_areas','pos_restaurant_tables',
  'pos_restaurant_orders','pos_devices','pos_audit_logs'
 ] LOOP
  IF to_regclass(t) IS NOT NULL AND NOT EXISTS (
   SELECT 1 FROM pg_constraint WHERE conname=('fk_'||t||'_branch_tenant')
  ) THEN
   EXECUTE format('ALTER TABLE %I ADD CONSTRAINT %I FOREIGN KEY(company_id,branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT',
     t,'fk_'||t||'_branch_tenant');
  END IF;
 END LOOP;
END $$;

DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_movement_warehouse_tenant') THEN
  ALTER TABLE pos_stock_movements ADD CONSTRAINT fk_pos_stock_movement_warehouse_tenant
   FOREIGN KEY(company_id,branch_id,warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_transfer_from_warehouse_tenant') THEN
  ALTER TABLE pos_stock_transfers ADD CONSTRAINT fk_pos_stock_transfer_from_warehouse_tenant
   FOREIGN KEY(company_id,from_branch_id,from_warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_transfer_to_warehouse_tenant') THEN
  ALTER TABLE pos_stock_transfers ADD CONSTRAINT fk_pos_stock_transfer_to_warehouse_tenant
   FOREIGN KEY(company_id,to_branch_id,to_warehouse_id) REFERENCES core_warehouse(company_id,branch_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='uq_pos_sales_invoice_customer_id') THEN
  ALTER TABLE pos_sales_invoices ADD CONSTRAINT uq_pos_sales_invoice_customer_id UNIQUE(company_id,customer_id,id);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_sales_return_invoice_customer') THEN
  ALTER TABLE pos_sales_returns ADD CONSTRAINT fk_pos_sales_return_invoice_customer
   FOREIGN KEY(company_id,customer_id,sales_invoice_id) REFERENCES pos_sales_invoices(company_id,customer_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_transfer_from_branch_tenant') THEN
  ALTER TABLE pos_stock_transfers ADD CONSTRAINT fk_pos_stock_transfer_from_branch_tenant
   FOREIGN KEY(company_id,from_branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_stock_transfer_to_branch_tenant') THEN
  ALTER TABLE pos_stock_transfers ADD CONSTRAINT fk_pos_stock_transfer_to_branch_tenant
   FOREIGN KEY(company_id,to_branch_id) REFERENCES core_branch(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_cash_transaction_payment') THEN
  ALTER TABLE pos_cash_transactions ADD CONSTRAINT fk_pos_cash_transaction_payment
   FOREIGN KEY(company_id,payment_id) REFERENCES pos_payments(company_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

-- Enforce tenant ownership for the remaining cross-domain references.
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_cash_shift_register_tenant') THEN
  ALTER TABLE pos_cash_shifts ADD CONSTRAINT fk_pos_cash_shift_register_tenant
   FOREIGN KEY(company_id,register_id) REFERENCES pos_cash_registers(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_cash_transaction_shift_tenant') THEN
  ALTER TABLE pos_cash_transactions ADD CONSTRAINT fk_pos_cash_transaction_shift_tenant
   FOREIGN KEY(company_id,shift_id) REFERENCES pos_cash_shifts(company_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='uq_pos_sales_return_customer_id') THEN
  ALTER TABLE pos_sales_returns ADD CONSTRAINT uq_pos_sales_return_customer_id UNIQUE(company_id,customer_id,id);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_payment_invoice_customer_tenant') THEN
  ALTER TABLE pos_payments ADD CONSTRAINT fk_pos_payment_invoice_customer_tenant
   FOREIGN KEY(company_id,customer_id,sales_invoice_id) REFERENCES pos_sales_invoices(company_id,customer_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_payment_return_customer_tenant') THEN
  ALTER TABLE pos_payments ADD CONSTRAINT fk_pos_payment_return_customer_tenant
   FOREIGN KEY(company_id,customer_id,sales_return_id) REFERENCES pos_sales_returns(company_id,customer_id,id) ON DELETE RESTRICT;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_pos_audit_device_tenant') THEN
  ALTER TABLE pos_audit_logs ADD CONSTRAINT fk_pos_audit_device_tenant
   FOREIGN KEY(company_id,device_id) REFERENCES pos_devices(company_id,id) ON DELETE RESTRICT;
 END IF;
END $$;

-- Company-level operational policies and price lists.
CREATE TABLE IF NOT EXISTS pos_company_settings (
 company_id uuid PRIMARY KEY REFERENCES core_company(id) ON DELETE RESTRICT,
 allow_negative_stock boolean NOT NULL DEFAULT false,
 default_tax_rounding smallint NOT NULL DEFAULT 2 CHECK(default_tax_rounding BETWEEN 0 AND 4),
 tax_calculation_mode smallint NOT NULL DEFAULT 1 CHECK(tax_calculation_mode IN(1,2)),
 require_customer_for_credit_sale boolean NOT NULL DEFAULT true,
 updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS pos_price_lists (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 code varchar(30) NOT NULL, name varchar(100) NOT NULL, currency_code char(3) NOT NULL DEFAULT 'EGP',
 is_default boolean NOT NULL DEFAULT false, is_active boolean NOT NULL DEFAULT true,
 UNIQUE(company_id,id), UNIQUE(company_id,code)
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_pos_one_default_price_list ON pos_price_lists(company_id) WHERE is_default;
CREATE TABLE IF NOT EXISTS pos_price_list_items (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, price_list_id uuid NOT NULL,
 product_id uuid NOT NULL, unit_id uuid NOT NULL, unit_price numeric(19,4) NOT NULL CHECK(unit_price>=0),
 effective_from timestamptz NOT NULL DEFAULT now(), effective_to timestamptz,
 UNIQUE(company_id,price_list_id,product_id,unit_id,effective_from),
 FOREIGN KEY(company_id,price_list_id) REFERENCES pos_price_lists(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,product_id,unit_id) REFERENCES pos_product_units(company_id,product_id,unit_id) ON DELETE RESTRICT,
 CHECK(effective_to IS NULL OR effective_to>effective_from)
);

-- One payment can be allocated across several customer invoices; unallocated balance remains on the payment.
CREATE TABLE IF NOT EXISTS pos_payment_allocations (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, payment_id uuid NOT NULL,
 sales_invoice_id uuid NOT NULL, amount numeric(19,4) NOT NULL CHECK(amount>0), allocated_at timestamptz NOT NULL DEFAULT now(),
 UNIQUE(company_id,payment_id,sales_invoice_id),
 FOREIGN KEY(company_id,payment_id) REFERENCES pos_payments(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,sales_invoice_id) REFERENCES pos_sales_invoices(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_supplier_payment_allocations (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, supplier_payment_id uuid NOT NULL,
 purchase_invoice_id uuid NOT NULL, amount numeric(19,4) NOT NULL CHECK(amount>0), allocated_at timestamptz NOT NULL DEFAULT now(),
 UNIQUE(company_id,supplier_payment_id,purchase_invoice_id),
 FOREIGN KEY(company_id,supplier_payment_id) REFERENCES pos_supplier_payments(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,purchase_invoice_id) REFERENCES pos_purchase_invoices(company_id,id) ON DELETE RESTRICT
);

-- Restaurant modifiers are catalog items/options, not free-form text-only price adjustments.
CREATE TABLE IF NOT EXISTS pos_modifier_groups (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL REFERENCES core_company(id) ON DELETE RESTRICT,
 code varchar(40) NOT NULL, name varchar(120) NOT NULL, min_select smallint NOT NULL DEFAULT 0 CHECK(min_select>=0),
 max_select smallint NOT NULL DEFAULT 1 CHECK(max_select>=min_select), is_required boolean NOT NULL DEFAULT false,
 is_active boolean NOT NULL DEFAULT true, UNIQUE(company_id,id), UNIQUE(company_id,code)
);
CREATE TABLE IF NOT EXISTS pos_modifier_options (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, group_id uuid NOT NULL,
 code varchar(40) NOT NULL, name varchar(120) NOT NULL, price_delta numeric(19,4) NOT NULL DEFAULT 0,
 is_active boolean NOT NULL DEFAULT true, UNIQUE(company_id,group_id,code), UNIQUE(company_id,id),
 FOREIGN KEY(company_id,group_id) REFERENCES pos_modifier_groups(company_id,id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS pos_product_modifier_groups (
 company_id uuid NOT NULL, product_id uuid NOT NULL, modifier_group_id uuid NOT NULL, sort_order integer NOT NULL DEFAULT 0,
 PRIMARY KEY(company_id,product_id,modifier_group_id),
 FOREIGN KEY(company_id,product_id) REFERENCES pos_products(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,modifier_group_id) REFERENCES pos_modifier_groups(company_id,id) ON DELETE RESTRICT
);
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='uq_pos_restaurant_order_line_company_id') THEN
  ALTER TABLE pos_restaurant_order_lines ADD CONSTRAINT uq_pos_restaurant_order_line_company_id UNIQUE(company_id,id);
 END IF;
END $$;
CREATE TABLE IF NOT EXISTS pos_restaurant_order_line_modifiers (
 id uuid PRIMARY KEY DEFAULT gen_random_uuid(), company_id uuid NOT NULL, order_line_id uuid NOT NULL,
 modifier_option_id uuid NOT NULL, quantity numeric(19,4) NOT NULL DEFAULT 1 CHECK(quantity>0),
 price_delta_snapshot numeric(19,4) NOT NULL DEFAULT 0,
 FOREIGN KEY(company_id,order_line_id) REFERENCES pos_restaurant_order_lines(company_id,id) ON DELETE RESTRICT,
 FOREIGN KEY(company_id,modifier_option_id) REFERENCES pos_modifier_options(company_id,id) ON DELETE RESTRICT
);

-- Enforce fiscal-period non-overlap within a company.
CREATE EXTENSION IF NOT EXISTS btree_gist;
DO $$
BEGIN
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='ex_pos_fiscal_period_no_overlap') THEN
  ALTER TABLE pos_fiscal_periods ADD CONSTRAINT ex_pos_fiscal_period_no_overlap
   EXCLUDE USING gist(company_id WITH =, daterange(starts_on,ends_on,'[]') WITH &&);
 END IF;
END $$;

-- Journal entries may be posted only when their lines balance exactly.
CREATE OR REPLACE FUNCTION pos_assert_journal_balanced() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE target_company uuid; target_entry uuid; entry_status smallint; debit_total numeric(19,4); credit_total numeric(19,4);
BEGIN
 IF TG_TABLE_NAME='pos_journal_entries' THEN
  target_company:=COALESCE(NEW.company_id,OLD.company_id); target_entry:=COALESCE(NEW.id,OLD.id);
 ELSE
  target_company:=COALESCE(NEW.company_id,OLD.company_id);
  target_entry:=COALESCE(NEW.journal_entry_id,OLD.journal_entry_id);
 END IF;
 SELECT status INTO entry_status FROM pos_journal_entries WHERE company_id=target_company AND id=target_entry;
 IF entry_status=1 THEN
  SELECT COALESCE(sum(debit),0),COALESCE(sum(credit),0) INTO debit_total,credit_total
   FROM pos_journal_entry_lines WHERE company_id=target_company AND journal_entry_id=target_entry;
  IF debit_total<=0 OR debit_total<>credit_total THEN
   RAISE EXCEPTION 'Posted journal entry % is not balanced (debit %, credit %)',target_entry,debit_total,credit_total;
  END IF;
 END IF;
 RETURN NULL;
END $$;
DROP TRIGGER IF EXISTS trg_pos_journal_header_balanced ON pos_journal_entries;
CREATE CONSTRAINT TRIGGER trg_pos_journal_header_balanced AFTER INSERT OR UPDATE ON pos_journal_entries
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION pos_assert_journal_balanced();
DROP TRIGGER IF EXISTS trg_pos_journal_lines_balanced ON pos_journal_entry_lines;
CREATE CONSTRAINT TRIGGER trg_pos_journal_lines_balanced AFTER INSERT OR UPDATE OR DELETE ON pos_journal_entry_lines
 DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION pos_assert_journal_balanced();

-- Posted business documents and their lines are immutable; corrections are separate reversal/return documents.
CREATE OR REPLACE FUNCTION pos_reject_posted_header_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
 IF OLD.status=1 THEN RAISE EXCEPTION 'Posted document % is immutable',OLD.id; END IF;
 IF TG_OP='DELETE' THEN RETURN OLD; END IF;
 RETURN NEW;
END $$;
DO $$
DECLARE t text;
BEGIN
 FOREACH t IN ARRAY ARRAY['pos_stock_documents','pos_stock_transfers','pos_purchase_invoices','pos_supplier_payments',
  'pos_purchase_returns','pos_sales_invoices','pos_sales_returns','pos_payments','pos_journal_entries'] LOOP
  EXECUTE format('DROP TRIGGER IF EXISTS trg_immutable_%I ON %I',t,t);
  EXECUTE format('CREATE TRIGGER trg_immutable_%I BEFORE UPDATE OR DELETE ON %I FOR EACH ROW EXECUTE FUNCTION pos_reject_posted_header_mutation()',t,t);
 END LOOP;
END $$;

CREATE OR REPLACE FUNCTION pos_reject_posted_line_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE parent_status smallint; parent_id uuid; parent_company uuid;
BEGIN
 parent_company:=CASE WHEN TG_OP='DELETE' THEN OLD.company_id ELSE NEW.company_id END;
 IF TG_TABLE_NAME='pos_stock_document_lines' THEN
  parent_id:=CASE WHEN TG_OP='DELETE' THEN OLD.stock_document_id ELSE NEW.stock_document_id END;
  SELECT status INTO parent_status FROM pos_stock_documents WHERE company_id=parent_company AND id=parent_id;
 ELSIF TG_TABLE_NAME='pos_stock_transfer_lines' THEN
  parent_id:=CASE WHEN TG_OP='DELETE' THEN OLD.transfer_id ELSE NEW.transfer_id END;
  SELECT status INTO parent_status FROM pos_stock_transfers WHERE company_id=parent_company AND id=parent_id;
 ELSIF TG_TABLE_NAME='pos_purchase_invoice_lines' THEN
  parent_id:=CASE WHEN TG_OP='DELETE' THEN OLD.invoice_id ELSE NEW.invoice_id END;
  SELECT status INTO parent_status FROM pos_purchase_invoices WHERE company_id=parent_company AND id=parent_id;
 ELSIF TG_TABLE_NAME='pos_purchase_return_lines' THEN
  parent_id:=CASE WHEN TG_OP='DELETE' THEN OLD.purchase_return_id ELSE NEW.purchase_return_id END;
  SELECT status INTO parent_status FROM pos_purchase_returns WHERE company_id=parent_company AND id=parent_id;
 ELSIF TG_TABLE_NAME='pos_sales_invoice_lines' THEN
  parent_id:=CASE WHEN TG_OP='DELETE' THEN OLD.invoice_id ELSE NEW.invoice_id END;
  SELECT status INTO parent_status FROM pos_sales_invoices WHERE company_id=parent_company AND id=parent_id;
 ELSIF TG_TABLE_NAME='pos_sales_return_lines' THEN
  parent_id:=CASE WHEN TG_OP='DELETE' THEN OLD.sales_return_id ELSE NEW.sales_return_id END;
  SELECT status INTO parent_status FROM pos_sales_returns WHERE company_id=parent_company AND id=parent_id;
 ELSIF TG_TABLE_NAME='pos_journal_entry_lines' THEN
  parent_id:=CASE WHEN TG_OP='DELETE' THEN OLD.journal_entry_id ELSE NEW.journal_entry_id END;
  SELECT status INTO parent_status FROM pos_journal_entries WHERE company_id=parent_company AND id=parent_id;
 ELSIF TG_TABLE_NAME='pos_stock_count_lines' THEN
  parent_id:=CASE WHEN TG_OP='DELETE' THEN OLD.stock_count_id ELSE NEW.stock_count_id END;
  SELECT status INTO parent_status FROM pos_stock_counts WHERE company_id=parent_company AND id=parent_id;
  IF parent_status IN(1,2) THEN RAISE EXCEPTION 'Submitted or approved stock count lines are immutable'; END IF;
  IF TG_OP='DELETE' THEN RETURN OLD; END IF;
  RETURN NEW;
 ELSE
  RAISE EXCEPTION 'Unsupported posted-line table %',TG_TABLE_NAME;
 END IF;
 IF parent_status=1 THEN RAISE EXCEPTION 'Lines of a posted document are immutable'; END IF;
 IF TG_OP='DELETE' THEN RETURN OLD; END IF;
 RETURN NEW;
END $$;
CREATE OR REPLACE FUNCTION pos_reject_stock_movement_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN RAISE EXCEPTION 'Stock movements are append-only'; END $$;
DROP TRIGGER IF EXISTS trg_pos_stock_movement_append_only ON pos_stock_movements;
CREATE TRIGGER trg_pos_stock_movement_append_only BEFORE UPDATE OR DELETE ON pos_stock_movements
 FOR EACH ROW EXECUTE FUNCTION pos_reject_stock_movement_mutation();

CREATE INDEX IF NOT EXISTS ix_pos_payment_alloc_invoice ON pos_payment_allocations(company_id,sales_invoice_id);
CREATE INDEX IF NOT EXISTS ix_pos_supplier_alloc_invoice ON pos_supplier_payment_allocations(company_id,purchase_invoice_id);
CREATE INDEX IF NOT EXISTS ix_pos_modifier_product_group ON pos_product_modifier_groups(company_id,product_id,sort_order);
