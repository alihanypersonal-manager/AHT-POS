"""Unmanaged Django mappings for the PostgreSQL POS schema.

The physical schema is owned by versioned SQL bundled with Django migrations.
These models provide typed ORM access without asking Django to recreate those tables.
"""
import uuid
from django.db import models


class CompanyRow(models.Model):
    id = models.UUIDField(primary_key=True)
    company_id = models.UUIDField()

    class Meta:
        abstract = True
        managed = False


class TaxProfile(CompanyRow):
    code = models.CharField(max_length=30)
    name = models.CharField(max_length=100)
    rate = models.DecimalField(max_digits=9, decimal_places=4)
    is_inclusive = models.BooleanField()
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_tax_profiles"


class Category(CompanyRow):
    parent_id = models.UUIDField(null=True)
    code = models.CharField(max_length=40)
    name = models.CharField(max_length=150)
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_categories"


class Unit(CompanyRow):
    code = models.CharField(max_length=20)
    name = models.CharField(max_length=80)
    decimal_places = models.SmallIntegerField()
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_units"


class Product(CompanyRow):
    category_id = models.UUIDField(null=True)
    base_unit_id = models.UUIDField()
    tax_profile_id = models.UUIDField(null=True)
    sku = models.CharField(max_length=60)
    name = models.CharField(max_length=200)
    description = models.CharField(max_length=1000, null=True)
    product_type = models.SmallIntegerField()
    track_inventory = models.BooleanField()
    is_active = models.BooleanField()
    created_at = models.DateTimeField()
    class Meta:
        managed = False
        db_table = "pos_products"


class ProductUnit(CompanyRow):
    product_id = models.UUIDField()
    unit_id = models.UUIDField()
    conversion_to_base = models.DecimalField(max_digits=19, decimal_places=6)
    is_base = models.BooleanField()
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_product_units"


class ProductBarcode(CompanyRow):
    product_id = models.UUIDField()
    barcode = models.CharField(max_length=80)
    is_primary = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_product_barcodes"


class ProductPrice(CompanyRow):
    product_id = models.UUIDField()
    price_type = models.SmallIntegerField()
    price = models.DecimalField(max_digits=19, decimal_places=4)
    effective_from = models.DateTimeField()
    effective_to = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_product_prices"


class Customer(CompanyRow):
    code = models.CharField(max_length=40)
    name = models.CharField(max_length=200)
    phone = models.CharField(max_length=40, null=True)
    email = models.CharField(max_length=254, null=True)
    address = models.CharField(max_length=500, null=True)
    tax_registration_no = models.CharField(max_length=80, null=True)
    notes = models.CharField(max_length=500, null=True)
    credit_limit = models.DecimalField(max_digits=19, decimal_places=4, null=True)
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_customers"


class Supplier(CompanyRow):
    code = models.CharField(max_length=40)
    name = models.CharField(max_length=200)
    phone = models.CharField(max_length=40, null=True)
    email = models.CharField(max_length=254, null=True)
    address = models.CharField(max_length=500, null=True)
    tax_registration_no = models.CharField(max_length=80, null=True)
    notes = models.CharField(max_length=500, null=True)
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_suppliers"


class PaymentMethod(CompanyRow):
    code = models.CharField(max_length=30)
    name = models.CharField(max_length=100)
    is_cash = models.BooleanField()
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_payment_methods"


class CompanySettings(models.Model):
    company_id = models.UUIDField(primary_key=True)
    allow_negative_stock = models.BooleanField()
    default_tax_rounding = models.SmallIntegerField()
    tax_calculation_mode = models.SmallIntegerField()
    require_customer_for_credit_sale = models.BooleanField()
    updated_at = models.DateTimeField()
    class Meta:
        managed = False
        db_table = "pos_company_settings"


class PriceList(CompanyRow):
    code = models.CharField(max_length=30)
    name = models.CharField(max_length=100)
    currency_code = models.CharField(max_length=3)
    is_default = models.BooleanField()
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_price_lists"


class PriceListItem(CompanyRow):
    price_list_id = models.UUIDField()
    product_id = models.UUIDField()
    unit_id = models.UUIDField()
    unit_price = models.DecimalField(max_digits=19, decimal_places=4)
    effective_from = models.DateTimeField()
    effective_to = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_price_list_items"


class StockBalance(CompanyRow):
    warehouse_id = models.UUIDField()
    product_id = models.UUIDField()
    quantity_on_hand = models.DecimalField(max_digits=19, decimal_places=4)
    average_unit_cost = models.DecimalField(max_digits=19, decimal_places=4)
    updated_at = models.DateTimeField()
    class Meta:
        managed = False
        db_table = "pos_stock_balances"


class StockDocument(CompanyRow):
    branch_id = models.UUIDField()
    warehouse_id = models.UUIDField()
    document_type = models.SmallIntegerField()
    document_no = models.CharField(max_length=50)
    status = models.SmallIntegerField()
    business_date = models.DateField()
    occurred_at = models.DateTimeField()
    notes = models.CharField(max_length=500, null=True)
    idempotency_key = models.CharField(max_length=100)
    created_at = models.DateTimeField()
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_stock_documents"


class StockDocumentLine(CompanyRow):
    stock_document_id = models.UUIDField()
    line_number = models.IntegerField()
    product_id = models.UUIDField()
    unit_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    conversion_snapshot = models.DecimalField(max_digits=19, decimal_places=6)
    base_quantity = models.DecimalField(max_digits=19, decimal_places=4)
    unit_cost = models.DecimalField(max_digits=19, decimal_places=4, null=True)
    line_cost = models.DecimalField(max_digits=19, decimal_places=4, null=True)
    description_snapshot = models.CharField(max_length=200, null=True)
    class Meta:
        managed = False
        db_table = "pos_stock_document_lines"


class StockTransfer(CompanyRow):
    from_branch_id = models.UUIDField()
    from_warehouse_id = models.UUIDField()
    to_branch_id = models.UUIDField()
    to_warehouse_id = models.UUIDField()
    document_no = models.CharField(max_length=50)
    status = models.SmallIntegerField()
    business_date = models.DateField()
    occurred_at = models.DateTimeField()
    notes = models.CharField(max_length=500, null=True)
    idempotency_key = models.CharField(max_length=100)
    created_at = models.DateTimeField()
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_stock_transfers"


class StockTransferLine(CompanyRow):
    transfer_id = models.UUIDField()
    line_number = models.IntegerField()
    product_id = models.UUIDField()
    unit_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    conversion_snapshot = models.DecimalField(max_digits=19, decimal_places=6)
    base_quantity = models.DecimalField(max_digits=19, decimal_places=4)
    description_snapshot = models.CharField(max_length=200, null=True)
    class Meta:
        managed = False
        db_table = "pos_stock_transfer_lines"


class StockCount(CompanyRow):
    branch_id = models.UUIDField()
    warehouse_id = models.UUIDField()
    document_no = models.CharField(max_length=50)
    status = models.SmallIntegerField()
    business_date = models.DateField()
    snapshot_at = models.DateTimeField(null=True)
    submitted_at = models.DateTimeField(null=True)
    approved_at = models.DateTimeField(null=True)
    notes = models.CharField(max_length=500, null=True)
    idempotency_key = models.CharField(max_length=100)
    created_at = models.DateTimeField()
    class Meta:
        managed = False
        db_table = "pos_stock_counts"


class StockCountLine(CompanyRow):
    stock_count_id = models.UUIDField()
    product_id = models.UUIDField()
    system_quantity = models.DecimalField(max_digits=19, decimal_places=4)
    counted_quantity = models.DecimalField(max_digits=19, decimal_places=4, null=True)
    average_cost_snapshot = models.DecimalField(max_digits=19, decimal_places=4)
    is_counted = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_stock_count_lines"


class StockMovement(CompanyRow):
    branch_id = models.UUIDField()
    warehouse_id = models.UUIDField()
    product_id = models.UUIDField()
    movement_type = models.SmallIntegerField()
    quantity_delta = models.DecimalField(max_digits=19, decimal_places=4)
    unit_cost = models.DecimalField(max_digits=19, decimal_places=4, null=True)
    source_document_id = models.UUIDField(null=True)
    source_document_type = models.SmallIntegerField(null=True)
    occurred_at = models.DateTimeField()
    idempotency_key = models.CharField(max_length=100)
    created_at = models.DateTimeField()
    class Meta:
        managed = False
        db_table = "pos_stock_movements"


class PurchaseInvoice(CompanyRow):
    branch_id = models.UUIDField()
    warehouse_id = models.UUIDField()
    supplier_id = models.UUIDField()
    document_no = models.CharField(max_length=50)
    supplier_invoice_no = models.CharField(max_length=80, null=True)
    business_date = models.DateField()
    due_date = models.DateField(null=True)
    status = models.SmallIntegerField()
    currency_code = models.CharField(max_length=3)
    exchange_rate = models.DecimalField(max_digits=19, decimal_places=6)
    subtotal = models.DecimalField(max_digits=19, decimal_places=4)
    discount_total = models.DecimalField(max_digits=19, decimal_places=4)
    tax_total = models.DecimalField(max_digits=19, decimal_places=4)
    grand_total = models.DecimalField(max_digits=19, decimal_places=4)
    notes = models.CharField(max_length=500, null=True)
    idempotency_key = models.CharField(max_length=100)
    created_at = models.DateTimeField()
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_purchase_invoices"


class PurchaseInvoiceLine(CompanyRow):
    invoice_id = models.UUIDField()
    line_number = models.IntegerField()
    product_id = models.UUIDField()
    unit_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    conversion_snapshot = models.DecimalField(max_digits=19, decimal_places=6)
    base_quantity = models.DecimalField(max_digits=19, decimal_places=4)
    unit_cost = models.DecimalField(max_digits=19, decimal_places=4)
    discount_amount = models.DecimalField(max_digits=19, decimal_places=4)
    tax_profile_id = models.UUIDField(null=True)
    tax_rate_snapshot = models.DecimalField(max_digits=9, decimal_places=4)
    tax_inclusive_snapshot = models.BooleanField()
    tax_amount = models.DecimalField(max_digits=19, decimal_places=4)
    line_net = models.DecimalField(max_digits=19, decimal_places=4)
    line_total = models.DecimalField(max_digits=19, decimal_places=4)
    description_snapshot = models.CharField(max_length=200, null=True)
    class Meta:
        managed = False
        db_table = "pos_purchase_invoice_lines"


class SupplierPayment(CompanyRow):
    supplier_id = models.UUIDField()
    purchase_invoice_id = models.UUIDField(null=True)
    payment_method_id = models.UUIDField()
    method_code_snapshot = models.CharField(max_length=30)
    method_name_snapshot = models.CharField(max_length=100)
    is_cash_snapshot = models.BooleanField()
    payment_date = models.DateField()
    amount = models.DecimalField(max_digits=19, decimal_places=4)
    reference = models.CharField(max_length=100, null=True)
    notes = models.CharField(max_length=500, null=True)
    status = models.SmallIntegerField()
    idempotency_key = models.CharField(max_length=100)
    created_at = models.DateTimeField()
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_supplier_payments"


class SupplierPaymentAllocation(CompanyRow):
    supplier_id = models.UUIDField()
    supplier_payment_id = models.UUIDField()
    purchase_invoice_id = models.UUIDField()
    amount = models.DecimalField(max_digits=19, decimal_places=4)
    allocated_at = models.DateTimeField()
    is_reversed = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_supplier_payment_allocations"


class PurchaseReturn(CompanyRow):
    branch_id = models.UUIDField()
    warehouse_id = models.UUIDField()
    supplier_id = models.UUIDField()
    purchase_invoice_id = models.UUIDField(null=True)
    document_no = models.CharField(max_length=50)
    business_date = models.DateField()
    status = models.SmallIntegerField()
    subtotal = models.DecimalField(max_digits=19, decimal_places=4)
    discount_total = models.DecimalField(max_digits=19, decimal_places=4)
    tax_total = models.DecimalField(max_digits=19, decimal_places=4)
    grand_total = models.DecimalField(max_digits=19, decimal_places=4)
    notes = models.CharField(max_length=500, null=True)
    idempotency_key = models.CharField(max_length=100)
    created_at = models.DateTimeField()
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_purchase_returns"


class PurchaseReturnLine(CompanyRow):
    purchase_return_id = models.UUIDField()
    line_number = models.IntegerField()
    purchase_invoice_line_id = models.UUIDField(null=True)
    product_id = models.UUIDField()
    unit_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    conversion_snapshot = models.DecimalField(max_digits=19, decimal_places=6)
    base_quantity = models.DecimalField(max_digits=19, decimal_places=4)
    return_unit_price = models.DecimalField(max_digits=19, decimal_places=4)
    tax_rate_snapshot = models.DecimalField(max_digits=9, decimal_places=4)
    tax_inclusive_snapshot = models.BooleanField()
    tax_amount = models.DecimalField(max_digits=19, decimal_places=4)
    line_net = models.DecimalField(max_digits=19, decimal_places=4)
    line_total = models.DecimalField(max_digits=19, decimal_places=4)
    description_snapshot = models.CharField(max_length=200, null=True)
    class Meta:
        managed = False
        db_table = "pos_purchase_return_lines"


class SalesInvoice(CompanyRow):
    branch_id = models.UUIDField()
    warehouse_id = models.UUIDField()
    customer_id = models.UUIDField(null=True)
    document_no = models.CharField(max_length=50)
    device_id = models.UUIDField(null=True)
    status = models.SmallIntegerField()
    business_date = models.DateField()
    currency_code = models.CharField(max_length=3)
    subtotal = models.DecimalField(max_digits=19, decimal_places=4)
    discount_total = models.DecimalField(max_digits=19, decimal_places=4)
    tax_total = models.DecimalField(max_digits=19, decimal_places=4)
    grand_total = models.DecimalField(max_digits=19, decimal_places=4)
    idempotency_key = models.CharField(max_length=100)
    notes = models.CharField(max_length=500, null=True)
    customer_name_snapshot = models.CharField(max_length=200, null=True)
    created_at = models.DateTimeField()
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_sales_invoices"


class SalesInvoiceLine(CompanyRow):
    invoice_id = models.UUIDField()
    line_number = models.IntegerField()
    product_id = models.UUIDField()
    unit_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    conversion_snapshot = models.DecimalField(max_digits=19, decimal_places=6)
    base_quantity = models.DecimalField(max_digits=19, decimal_places=4)
    unit_price = models.DecimalField(max_digits=19, decimal_places=4)
    discount_amount = models.DecimalField(max_digits=19, decimal_places=4)
    tax_profile_id = models.UUIDField(null=True)
    tax_rate_snapshot = models.DecimalField(max_digits=9, decimal_places=4)
    tax_inclusive_snapshot = models.BooleanField()
    tax_amount = models.DecimalField(max_digits=19, decimal_places=4)
    line_net = models.DecimalField(max_digits=19, decimal_places=4)
    line_total = models.DecimalField(max_digits=19, decimal_places=4)
    cogs_unit_cost_snapshot = models.DecimalField(max_digits=19, decimal_places=4)
    cogs_amount = models.DecimalField(max_digits=19, decimal_places=4)
    description_snapshot = models.CharField(max_length=200, null=True)
    class Meta:
        managed = False
        db_table = "pos_sales_invoice_lines"


class SalesReturn(CompanyRow):
    branch_id = models.UUIDField()
    warehouse_id = models.UUIDField()
    sales_invoice_id = models.UUIDField()
    customer_id = models.UUIDField(null=True)
    document_no = models.CharField(max_length=50)
    business_date = models.DateField()
    status = models.SmallIntegerField()
    subtotal = models.DecimalField(max_digits=19, decimal_places=4)
    discount_total = models.DecimalField(max_digits=19, decimal_places=4)
    tax_total = models.DecimalField(max_digits=19, decimal_places=4)
    grand_total = models.DecimalField(max_digits=19, decimal_places=4)
    notes = models.CharField(max_length=500, null=True)
    idempotency_key = models.CharField(max_length=100)
    created_at = models.DateTimeField()
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_sales_returns"


class SalesReturnLine(CompanyRow):
    sales_return_id = models.UUIDField()
    sales_invoice_line_id = models.UUIDField()
    product_id = models.UUIDField()
    unit_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    conversion_snapshot = models.DecimalField(max_digits=19, decimal_places=6)
    base_quantity = models.DecimalField(max_digits=19, decimal_places=4)
    unit_price_snapshot = models.DecimalField(max_digits=19, decimal_places=4)
    discount_amount = models.DecimalField(max_digits=19, decimal_places=4)
    tax_rate_snapshot = models.DecimalField(max_digits=9, decimal_places=4)
    tax_inclusive_snapshot = models.BooleanField()
    tax_amount = models.DecimalField(max_digits=19, decimal_places=4)
    line_net = models.DecimalField(max_digits=19, decimal_places=4)
    line_total = models.DecimalField(max_digits=19, decimal_places=4)
    cogs_unit_cost_snapshot = models.DecimalField(max_digits=19, decimal_places=4)
    cogs_amount = models.DecimalField(max_digits=19, decimal_places=4)
    description_snapshot = models.CharField(max_length=200, null=True)
    class Meta:
        managed = False
        db_table = "pos_sales_return_lines"


class Payment(CompanyRow):
    branch_id = models.UUIDField()
    customer_id = models.UUIDField(null=True)
    sales_invoice_id = models.UUIDField(null=True)
    sales_return_id = models.UUIDField(null=True)
    payment_method_id = models.UUIDField()
    method_code_snapshot = models.CharField(max_length=30)
    method_name_snapshot = models.CharField(max_length=100)
    is_cash_snapshot = models.BooleanField()
    amount = models.DecimalField(max_digits=19, decimal_places=4)
    direction = models.SmallIntegerField()
    reference_no = models.CharField(max_length=100, null=True)
    received_at = models.DateTimeField()
    notes = models.CharField(max_length=500, null=True)
    status = models.SmallIntegerField()
    idempotency_key = models.CharField(max_length=100)
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_payments"


class PaymentAllocation(CompanyRow):
    payment_id = models.UUIDField()
    sales_invoice_id = models.UUIDField()
    amount = models.DecimalField(max_digits=19, decimal_places=4)
    allocated_at = models.DateTimeField()
    customer_id = models.UUIDField()
    is_reversed = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_payment_allocations"


class CashRegister(CompanyRow):
    branch_id = models.UUIDField()
    code = models.CharField(max_length=30)
    name = models.CharField(max_length=100)
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_cash_registers"


class CashShift(CompanyRow):
    branch_id = models.UUIDField()
    register_id = models.UUIDField()
    status = models.SmallIntegerField()
    opened_at = models.DateTimeField()
    opening_amount = models.DecimalField(max_digits=19, decimal_places=4)
    closed_at = models.DateTimeField(null=True)
    counted_amount = models.DecimalField(max_digits=19, decimal_places=4, null=True)
    expected_amount = models.DecimalField(max_digits=19, decimal_places=4, null=True)
    closing_difference = models.DecimalField(max_digits=19, decimal_places=4, null=True)
    notes = models.CharField(max_length=500, null=True)
    class Meta:
        managed = False
        db_table = "pos_cash_shifts"


class CashTransaction(CompanyRow):
    branch_id = models.UUIDField()
    shift_id = models.UUIDField()
    payment_id = models.UUIDField(null=True)
    transaction_type = models.SmallIntegerField()
    amount = models.DecimalField(max_digits=19, decimal_places=4)
    description = models.CharField(max_length=250, null=True)
    occurred_at = models.DateTimeField()
    idempotency_key = models.CharField(max_length=100)
    class Meta:
        managed = False
        db_table = "pos_cash_transactions"


class Account(CompanyRow):
    parent_id = models.UUIDField(null=True)
    code = models.CharField(max_length=40)
    name = models.CharField(max_length=150)
    account_type = models.SmallIntegerField()
    is_posting = models.BooleanField()
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_accounts"


class FiscalPeriod(CompanyRow):
    code = models.CharField(max_length=30)
    starts_on = models.DateField()
    ends_on = models.DateField()
    status = models.SmallIntegerField()
    class Meta:
        managed = False
        db_table = "pos_fiscal_periods"


class JournalEntry(CompanyRow):
    branch_id = models.UUIDField()
    fiscal_period_id = models.UUIDField()
    entry_no = models.CharField(max_length=50)
    entry_date = models.DateField()
    description = models.CharField(max_length=500, null=True)
    status = models.SmallIntegerField()
    source_type = models.CharField(max_length=50, null=True)
    source_id = models.UUIDField(null=True)
    reversal_of_id = models.UUIDField(null=True)
    created_at = models.DateTimeField()
    posted_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_journal_entries"


class JournalEntryLine(CompanyRow):
    journal_entry_id = models.UUIDField()
    account_id = models.UUIDField()
    line_number = models.IntegerField()
    debit = models.DecimalField(max_digits=19, decimal_places=4)
    credit = models.DecimalField(max_digits=19, decimal_places=4)
    description = models.CharField(max_length=300, null=True)
    class Meta:
        managed = False
        db_table = "pos_journal_entry_lines"


class PostingRule(CompanyRow):
    event_type = models.CharField(max_length=60)
    debit_account_id = models.UUIDField(null=True)
    credit_account_id = models.UUIDField(null=True)
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_posting_rules"


class RestaurantArea(CompanyRow):
    branch_id = models.UUIDField()
    code = models.CharField(max_length=30)
    name = models.CharField(max_length=100)
    class Meta:
        managed = False
        db_table = "pos_restaurant_areas"


class RestaurantTable(CompanyRow):
    branch_id = models.UUIDField()
    area_id = models.UUIDField(null=True)
    code = models.CharField(max_length=30)
    name = models.CharField(max_length=100)
    capacity = models.SmallIntegerField()
    status = models.SmallIntegerField()
    class Meta:
        managed = False
        db_table = "pos_restaurant_tables"


class RestaurantOrder(CompanyRow):
    branch_id = models.UUIDField()
    table_id = models.UUIDField(null=True)
    order_no = models.CharField(max_length=50)
    order_type = models.SmallIntegerField()
    status = models.SmallIntegerField()
    customer_id = models.UUIDField(null=True)
    opened_at = models.DateTimeField()
    closed_at = models.DateTimeField(null=True)
    notes = models.CharField(max_length=500, null=True)
    class Meta:
        managed = False
        db_table = "pos_restaurant_orders"


class RestaurantOrderLine(CompanyRow):
    order_id = models.UUIDField()
    product_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    unit_price = models.DecimalField(max_digits=19, decimal_places=4)
    notes = models.CharField(max_length=300, null=True)
    status = models.SmallIntegerField()
    sent_to_kitchen_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_restaurant_order_lines"


class Recipe(CompanyRow):
    product_id = models.UUIDField()
    version = models.IntegerField()
    yield_quantity = models.DecimalField(max_digits=19, decimal_places=4)
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_recipes"


class RecipeLine(CompanyRow):
    recipe_id = models.UUIDField()
    ingredient_product_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    unit_id = models.UUIDField()
    class Meta:
        managed = False
        db_table = "pos_recipe_lines"


class KitchenTicket(CompanyRow):
    order_id = models.UUIDField()
    ticket_no = models.CharField(max_length=50)
    station_code = models.CharField(max_length=40, null=True)
    status = models.SmallIntegerField()
    created_at = models.DateTimeField()
    completed_at = models.DateTimeField(null=True)
    class Meta:
        managed = False
        db_table = "pos_kitchen_tickets"


class ModifierGroup(CompanyRow):
    code = models.CharField(max_length=40)
    name = models.CharField(max_length=120)
    min_select = models.SmallIntegerField()
    max_select = models.SmallIntegerField()
    is_required = models.BooleanField()
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_modifier_groups"


class ModifierOption(CompanyRow):
    group_id = models.UUIDField()
    code = models.CharField(max_length=40)
    name = models.CharField(max_length=120)
    price_delta = models.DecimalField(max_digits=19, decimal_places=4)
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_modifier_options"


class ProductModifierGroup(CompanyRow):
    product_id = models.UUIDField()
    modifier_group_id = models.UUIDField()
    sort_order = models.IntegerField()
    class Meta:
        managed = False
        db_table = "pos_product_modifier_groups"


class RestaurantOrderLineModifier(CompanyRow):
    order_line_id = models.UUIDField()
    modifier_option_id = models.UUIDField()
    quantity = models.DecimalField(max_digits=19, decimal_places=4)
    price_delta_snapshot = models.DecimalField(max_digits=19, decimal_places=4)
    class Meta:
        managed = False
        db_table = "pos_restaurant_order_line_modifiers"


class Device(CompanyRow):
    branch_id = models.UUIDField()
    device_code = models.CharField(max_length=60)
    device_name = models.CharField(max_length=120)
    device_key_hash = models.CharField(max_length=255, null=True)
    last_seen_at = models.DateTimeField(null=True)
    is_active = models.BooleanField()
    class Meta:
        managed = False
        db_table = "pos_devices"


class SyncOperation(CompanyRow):
    device_id = models.UUIDField()
    idempotency_key = models.CharField(max_length=100)
    operation_type = models.CharField(max_length=80)
    payload = models.JSONField()
    payload_hash = models.BinaryField()
    status = models.SmallIntegerField()
    received_at = models.DateTimeField()
    processed_at = models.DateTimeField(null=True)
    result_reference_id = models.UUIDField(null=True)
    error_code = models.CharField(max_length=80, null=True)
    class Meta:
        managed = False
        db_table = "pos_sync_operations"


class SyncConflict(CompanyRow):
    sync_operation_id = models.UUIDField()
    conflict_type = models.CharField(max_length=80)
    details = models.JSONField()
    resolution_status = models.SmallIntegerField()
    resolved_at = models.DateTimeField(null=True)
    resolution_notes = models.CharField(max_length=500, null=True)
    class Meta:
        managed = False
        db_table = "pos_sync_conflicts"


class AuditLog(models.Model):
    id = models.BigAutoField(primary_key=True)
    company_id = models.UUIDField()
    branch_id = models.UUIDField(null=True)
    device_id = models.UUIDField(null=True)
    actor_user_id = models.CharField(max_length=450, null=True)
    action = models.CharField(max_length=100)
    entity_name = models.CharField(max_length=128)
    entity_id = models.UUIDField(null=True)
    occurred_at = models.DateTimeField()
    details = models.JSONField(null=True)
    correlation_id = models.UUIDField(null=True)
    class Meta:
        managed = False
        db_table = "pos_audit_logs"
