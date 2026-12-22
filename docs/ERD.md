# AHT POS — PostgreSQL Entity Relationship Overview

**Database:** PostgreSQL 16  
**Schema scripts:** Django migrations `core.0002_pos_business_schema` and `core.0003_orm_compatible_keys` bundle PostgreSQL scripts 001–004  
**Status:** Physical schema v1. See [DATABASE.md](DATABASE.md) for table inventory, constraints and deferred gates.

## Entity relationship diagram

```mermaid
erDiagram
  COMPANY ||--o{ BRANCH : owns
  COMPANY ||--o{ WAREHOUSE : owns
  BRANCH ||--o{ WAREHOUSE : contains
  COMPANY ||--o{ PRODUCT : catalogs
  COMPANY ||--o{ CATEGORY : groups
  CATEGORY ||--o{ PRODUCT : classifies
  UNIT ||--o{ PRODUCT : base_unit
  PRODUCT ||--o{ PRODUCT_UNIT : converts
  PRODUCT ||--o{ PRODUCT_BARCODE : identified_by
  PRODUCT ||--o{ PRODUCT_PRICE : priced
  COMPANY ||--o{ CUSTOMER : serves
  COMPANY ||--o{ SUPPLIER : buys_from
  COMPANY ||--o{ TAX_PROFILE : configures
  WAREHOUSE ||--o{ STOCK_BALANCE : holds
  PRODUCT ||--o{ STOCK_BALANCE : balanced
  PRODUCT ||--o{ STOCK_MOVEMENT : moves
  WAREHOUSE ||--o{ STOCK_MOVEMENT : movement_location
  STOCK_DOCUMENT ||--|{ STOCK_DOCUMENT_LINE : contains
  STOCK_TRANSFER ||--|{ STOCK_TRANSFER_LINE : contains
  STOCK_COUNT ||--|{ STOCK_COUNT_LINE : counts
  SUPPLIER ||--o{ PURCHASE_INVOICE : supplies
  PURCHASE_INVOICE ||--|{ PURCHASE_INVOICE_LINE : contains
  PURCHASE_INVOICE ||--o{ SUPPLIER_PAYMENT_ALLOCATION : settled_by
  PURCHASE_INVOICE ||--o{ PURCHASE_RETURN : credited_by
  CUSTOMER ||--o{ SALES_INVOICE : billed
  SALES_INVOICE ||--|{ SALES_INVOICE_LINE : contains
  SALES_INVOICE ||--o{ PAYMENT_ALLOCATION : settled_by
  SALES_INVOICE ||--o{ SALES_RETURN : credited_by
  SALES_RETURN ||--|{ SALES_RETURN_LINE : contains
  PAYMENT ||--o{ PAYMENT_ALLOCATION : allocated
  SUPPLIER_PAYMENT ||--o{ SUPPLIER_PAYMENT_ALLOCATION : allocated
  CASH_REGISTER ||--o{ CASH_SHIFT : opens
  CASH_SHIFT ||--o{ CASH_TRANSACTION : records
  ACCOUNT ||--o{ JOURNAL_ENTRY_LINE : posts
  JOURNAL_ENTRY ||--|{ JOURNAL_ENTRY_LINE : contains
  FISCAL_PERIOD ||--o{ JOURNAL_ENTRY : controls
  RESTAURANT_AREA ||--o{ RESTAURANT_TABLE : contains
  RESTAURANT_TABLE ||--o{ RESTAURANT_ORDER : seats
  RESTAURANT_ORDER ||--|{ RESTAURANT_ORDER_LINE : contains
  RESTAURANT_ORDER_LINE ||--o{ ORDER_LINE_MODIFIER : customized_by
  MODIFIER_GROUP ||--o{ MODIFIER_OPTION : offers
  PRODUCT ||--o{ RECIPE : prepared_as
  RECIPE ||--|{ RECIPE_LINE : consumes
  RESTAURANT_ORDER ||--o{ KITCHEN_TICKET : routes
  DEVICE ||--o{ SYNC_OPERATION : submits
  SYNC_OPERATION ||--o{ SYNC_CONFLICT : may_create
```

## Relationship rules

- Every operational entity belongs to one company.
- Branch and warehouse references are constrained by company; warehouse-bound documents also match the warehouse's branch.
- Product-unit and tax snapshots preserve the transaction-time values used by posted documents.
- Customer and supplier payment allocations cannot cross party ownership or exceed their parent payment.
- Return lines must reference the original invoice line; cumulative posted returns cannot exceed original quantity.
- Journal lines belong to the same company as the journal and account; posted journals must balance.
- Posted documents are immutable; corrections are represented by separate returns/reversals/adjustments.
- Sync operations are unique by company, device and idempotency key.

