# AHT POS — Detailed Initial ERD

**Status:** Updated schema reference v1.1 — includes implemented catalog and inventory migrations 001–003; remaining ERP modules are forward design.  
**Database:** Microsoft SQL Server  
**Key strategy:** uniqueidentifier for distributed client-generated operation/document IDs; bigint IDENTITY may be used for internal row keys.  
**Tenant rule:** Every tenant-owned business row is scoped by CompanyId. Branch/warehouse scope is added where business meaning requires it.

## 1. Entity relationship diagram

```mermaid
erDiagram
    COMPANIES ||--o{ BRANCHES : owns
    COMPANIES ||--o{ USERS : employs
    COMPANIES ||--o{ PRODUCTS : catalogs
    COMPANIES ||--o{ CUSTOMERS : serves
    COMPANIES ||--o{ SUPPLIERS : buys_from
    BRANCHES ||--o{ WAREHOUSES : contains
    BRANCHES ||--o{ CASH_REGISTERS : operates
    USERS ||--o{ USER_ROLES : assigned
    ROLES ||--o{ USER_ROLES : grants
    ROLES ||--o{ ROLE_PERMISSIONS : defines
    PERMISSIONS ||--o{ ROLE_PERMISSIONS : included
    COMPANIES ||--o{ CATEGORIES : classifies
    CATEGORIES ||--o{ PRODUCTS : groups
    UNITS ||--o{ PRODUCTS : base_unit
    PRODUCTS ||--o{ PRODUCT_UNITS : supports
    UNITS ||--o{ PRODUCT_UNITS : conversion_unit
    PRODUCTS ||--o{ PRODUCT_BARCODES : identified_by
    PRODUCTS ||--o{ PRODUCT_PRICES : priced_by
    WAREHOUSES ||--o{ STOCK_BALANCES : stores
    PRODUCTS ||--o{ STOCK_BALANCES : balanced
    PRODUCTS ||--o{ STOCK_MOVEMENTS : moved
    WAREHOUSES ||--o{ STOCK_MOVEMENTS : source_or_destination
    WAREHOUSES ||--o{ STOCK_DOCUMENTS : stores
    STOCK_DOCUMENTS ||--o{ STOCK_DOCUMENT_LINES : contains
    PRODUCTS ||--o{ STOCK_DOCUMENT_LINES : item
    PRODUCT_UNITS ||--o{ STOCK_DOCUMENT_LINES : transaction_unit
    WAREHOUSES ||--o{ STOCK_TRANSFERS : transfer_endpoint
    STOCK_TRANSFERS ||--o{ STOCK_TRANSFER_LINES : contains
    PRODUCTS ||--o{ STOCK_TRANSFER_LINES : item
    PRODUCT_UNITS ||--o{ STOCK_TRANSFER_LINES : transaction_unit
    WAREHOUSES ||--o{ STOCK_COUNTS : counted
    STOCK_COUNTS ||--o{ STOCK_COUNT_LINES : contains
    PRODUCTS ||--o{ STOCK_COUNT_LINES : counted_item
    BRANCHES ||--o{ SALES_INVOICES : issues
    CUSTOMERS o|--o{ SALES_INVOICES : billed
    USERS ||--o{ SALES_INVOICES : creates
    SALES_INVOICES ||--|{ SALES_INVOICE_LINES : contains
    PRODUCTS ||--o{ SALES_INVOICE_LINES : sold
    SALES_INVOICES ||--o{ PAYMENTS : settled_by
    SALES_INVOICES ||--o{ SALES_RETURNS : returned_by
    SALES_RETURNS ||--|{ SALES_RETURN_LINES : contains
    SALES_INVOICE_LINES ||--o{ SALES_RETURN_LINES : references
    SUPPLIERS ||--o{ PURCHASE_INVOICES : supplies
    PURCHASE_INVOICES ||--|{ PURCHASE_INVOICE_LINES : contains
    PRODUCTS ||--o{ PURCHASE_INVOICE_LINES : purchased
    PRODUCT_UNITS ||--o{ PURCHASE_INVOICE_LINES : invoiced_unit
    PURCHASE_INVOICES ||--o{ SUPPLIER_PAYMENTS : paid_by
    SUPPLIERS ||--o{ SUPPLIER_PAYMENTS : receives_payment
    SUPPLIERS ||--o{ PURCHASE_RETURNS : receives_return
    PURCHASE_RETURNS ||--|{ PURCHASE_RETURN_LINES : contains
    PRODUCTS ||--o{ PURCHASE_RETURN_LINES : returned_item
    PURCHASE_INVOICES o|--o{ PURCHASE_RETURNS : credited_by
    CUSTOMERS ||--o{ SALES_INVOICES : buys
    SALES_INVOICES ||--|{ SALES_INVOICE_LINES : contains
    PRODUCTS ||--o{ SALES_INVOICE_LINES : sold
    PRODUCT_UNITS ||--o{ SALES_INVOICE_LINES : sold_unit
    SALES_INVOICES ||--o{ PAYMENTS : receipts
    CUSTOMERS ||--o{ SALES_RETURNS : returns
    SALES_INVOICES ||--o{ SALES_RETURNS : source_invoice
    SALES_RETURNS ||--|{ SALES_RETURN_LINES : contains
    SALES_INVOICE_LINES ||--o{ SALES_RETURN_LINES : returned_line
    PRODUCTS ||--o{ SALES_RETURN_LINES : returned_product
    COMPANIES ||--o{ ACCOUNTS : defines
    COMPANIES ||--o{ FISCAL_PERIODS : closes
    JOURNAL_ENTRIES ||--|{ JOURNAL_ENTRY_LINES : contains
    ACCOUNTS ||--o{ JOURNAL_ENTRY_LINES : posted_to
    SALES_INVOICES o|--o{ JOURNAL_ENTRIES : source
    PURCHASE_INVOICES o|--o{ JOURNAL_ENTRIES : source
    SALES_RETURNS o|--o{ JOURNAL_ENTRIES : source
    COMPANIES ||--o{ RESTAURANT_TABLES : configures
    RESTAURANT_TABLES ||--o{ RESTAURANT_ORDERS : hosts
    RESTAURANT_ORDERS ||--|{ RESTAURANT_ORDER_LINES : contains
    RESTAURANT_ORDER_LINES }o--|| PRODUCTS : menu_item
    RESTAURANT_ORDERS ||--o{ KITCHEN_TICKETS : routes
    PRODUCTS ||--o{ RECIPES : has
    RECIPES ||--|{ RECIPE_LINES : consumes
    RECIPE_LINES }o--|| PRODUCTS : ingredient
    COMPANIES ||--o{ SYNC_OPERATIONS : owns
    SYNC_OPERATIONS ||--o| SYNC_CONFLICTS : may_create
    COMPANIES ||--o{ AUDIT_LOGS : records
```

## 2. Core table definitions

### Tenant and access
| Table | Primary key | Important columns / constraints |
|---|---|---|
| Companies | CompanyId | Name, Code, CurrencyCode, TimeZoneId, IsActive; unique Code |
| Branches | BranchId | CompanyId, Code, Name, IsActive; unique (CompanyId, Code) |
| Warehouses | WarehouseId | CompanyId, BranchId, Code, Name; unique (CompanyId, Code) |
| Users | UserId | CompanyId, UserName, Email, Identity subject, IsActive; unique normalized username per company |
| Roles | RoleId | CompanyId, Code, Name; unique (CompanyId, Code) |
| Permissions | PermissionId | Code, Description; global permission catalog |
| UserRoles | UserRoleId | CompanyId, UserId, RoleId; unique (UserId, RoleId) |
| RolePermissions | RolePermissionId | CompanyId, RoleId, PermissionId; unique (RoleId, PermissionId) |
| UserBranchAccess | UserBranchAccessId | CompanyId, UserId, BranchId; unique (UserId, BranchId) |

### Catalog and pricing
| Table | Primary key | Important columns / constraints |
|---|---|---|
| Categories | CategoryId | CompanyId, ParentCategoryId nullable, Code, Name, IsActive; company-scoped parent FK and acyclic hierarchy enforced by API |
| Units | UnitId | CompanyId, Code, Name, DecimalPlaces (0–4), IsActive |
| Products | ProductId | CompanyId, CategoryId, SKU, Name, Description, UnitId, TaxProfileId, ProductType, TrackInventory, IsActive; unique (CompanyId, SKU) |
| ProductUnits | ProductUnitId | CompanyId, ProductId, UnitId, ConversionToBase decimal(19,6), IsBaseUnit, IsActive; unique product/unit and one base unit |
| ProductBarcodes | ProductBarcodeId | CompanyId, ProductId, Barcode, IsPrimary; unique (CompanyId, Barcode) and one primary per product |
| ProductPrices | ProductPriceId | CompanyId, ProductId, PriceListId nullable, BranchId nullable, Price, EffectiveFrom, EffectiveTo |
| TaxProfiles | TaxProfileId | CompanyId, Code, Rate, IsInclusive, IsActive |

### Sales and payments
| Table | Primary key | Important columns / constraints |
|---|---|---|
| SalesInvoices | SalesInvoiceId | CompanyId, BranchId, WarehouseId, CustomerId nullable, DocumentNo, DocumentStatus, BusinessDate, Subtotal, DiscountTotal, TaxTotal, GrandTotal, IdempotencyKey, PostedAtUtc |
| SalesInvoiceLines | SalesInvoiceLineId | CompanyId, SalesInvoiceId, ProductId, UnitId, Quantity, ConversionToBaseSnapshot, BaseQuantity, UnitPrice, DiscountAmount, TaxProfileId, TaxRateSnapshot, TaxInclusiveSnapshot, TaxAmount, LineNet, LineTotal, COGSUnitCostSnapshot, COGSAmount |
| SalesReturns | SalesReturnId | CompanyId, BranchId, WarehouseId, SalesInvoiceId, CustomerId, DocumentNo, Status, Subtotal, TaxTotal, GrandTotal, IdempotencyKey |
| SalesReturnLines | SalesReturnLineId | CompanyId, SalesReturnId, SalesInvoiceLineId, ProductId, UnitId, Quantity, ConversionToBaseSnapshot, BaseQuantity, TaxRateSnapshot, TaxAmount, LineTotal, COGSUnitCostSnapshot, COGSAmount |
| Payments | PaymentId | CompanyId, CustomerId, SalesInvoiceId, SalesReturnId, PaymentMethodId and snapshots, Amount, Direction, Status, IdempotencyKey |
| PaymentMethods | PaymentMethodId | CompanyId, Code, Name, IsCash, IsActive |
| CashRegisters | CashRegisterId | CompanyId, BranchId, Code, Name, IsActive |
| CashShifts | CashShiftId | CompanyId, CashRegisterId, OpenedBy, OpenedAtUtc, OpeningAmount, ClosedAtUtc, CountedAmount, Status |

### Purchasing and inventory
| Table | Primary key | Important columns / constraints |
|---|---|---|
| Customers | CustomerId | CompanyId, Code, Name, Phone, IsActive |
| Suppliers | SupplierId | CompanyId, Code, Name, Phone, IsActive |
| PurchaseInvoices | PurchaseInvoiceId | CompanyId, BranchId, WarehouseId, SupplierId, DocumentNo, SupplierInvoiceNo, BusinessDate, DueDate, Status, Subtotal, DiscountTotal, TaxTotal, GrandTotal, IdempotencyKey |
| PurchaseInvoiceLines | PurchaseInvoiceLineId | CompanyId, PurchaseInvoiceId, ProductId, UnitId, Quantity, ConversionToBaseSnapshot, BaseQuantity, UnitCost, DiscountAmount, TaxRateSnapshot, TaxInclusiveSnapshot, TaxAmount, LineNet, LineTotal |
| SupplierPayments | SupplierPaymentId | CompanyId, SupplierId, optional PurchaseInvoiceId, PaymentMethodId, PaymentDate, Amount, Reference, Status, IdempotencyKey |
| PurchaseReturns | PurchaseReturnId | CompanyId, BranchId, WarehouseId, SupplierId, optional PurchaseInvoiceId, DocumentNo, Status, Subtotal, TaxTotal, GrandTotal, IdempotencyKey |
| PurchaseReturnLines | PurchaseReturnLineId | CompanyId, PurchaseReturnId, optional PurchaseInvoiceLineId, ProductId, UnitId, Quantity, ConversionToBaseSnapshot, BaseQuantity, ReturnUnitPrice, TaxRateSnapshot, TaxAmount, LineNet, LineTotal |
| StockDocuments | StockDocumentId | CompanyId, BranchId, WarehouseId, DocumentType (1 receipt / 2 issue), DocumentNo, Status, BusinessDate, OccurredAtUtc, IdempotencyKey, PostedAtUtc |
| StockDocumentLines | StockDocumentLineId | CompanyId, StockDocumentId, ProductId, UnitId, Quantity, ConversionToBaseSnapshot, BaseQuantity, UnitCost, LineCost |
| StockTransfers | StockTransferId | CompanyId, FromBranchId, FromWarehouseId, ToBranchId, ToWarehouseId, DocumentNo, Status, IdempotencyKey, PostedAtUtc |
| StockTransferLines | StockTransferLineId | CompanyId, StockTransferId, ProductId, UnitId, Quantity, ConversionToBaseSnapshot, BaseQuantity |
| StockCounts | StockCountId | CompanyId, BranchId, WarehouseId, DocumentNo, Status, SnapshotAtUtc, SubmittedAtUtc, ApprovedAtUtc, IdempotencyKey |
| StockCountLines | StockCountLineId | CompanyId, StockCountId, ProductId, SystemQuantity, CountedQuantity, AverageUnitCostSnapshot, IsCounted |
| StockMovements | StockMovementId | CompanyId, BranchId, WarehouseId, ProductId, MovementType, signed QuantityDelta, UnitCost, SourceDocumentId, SourceDocumentType, IdempotencyKey, OccurredAtUtc |
| StockBalances | Composite (CompanyId, WarehouseId, ProductId) | QuantityOnHand, AverageUnitCost, UpdatedAtUtc; one current balance per company/warehouse/product |

### Accounting
| Table | Primary key | Important columns / constraints |
|---|---|---|
| Accounts | AccountId | CompanyId, ParentAccountId nullable, AccountCode, Name, AccountType, IsActive; unique (CompanyId, AccountCode) |
| FiscalPeriods | FiscalPeriodId | CompanyId, Name, StartDate, EndDate, Status; no overlapping open periods |
| JournalEntries | JournalEntryId | CompanyId, BranchId nullable, FiscalPeriodId, EntryNo, SourceType, SourceId, Status, EntryDate, PostedAtUtc |
| JournalEntryLines | JournalEntryLineId | CompanyId, JournalEntryId, AccountId, Debit, Credit, Description |
| PostingRules | PostingRuleId | CompanyId, EventType, AccountId, IsActive |

### Restaurant
| Table | Primary key | Important columns / constraints |
|---|---|---|
| RestaurantTables | RestaurantTableId | CompanyId, BranchId, Code, Name, Capacity, Status |
| RestaurantOrders | RestaurantOrderId | CompanyId, BranchId, TableId nullable, OrderType, Status, OpenedBy, OpenedAtUtc |
| RestaurantOrderLines | RestaurantOrderLineId | CompanyId, RestaurantOrderId, ProductId, Quantity, UnitPrice, Notes, Status |
| Recipes | RecipeId | CompanyId, ProductId, Version, YieldQuantity, IsActive |
| RecipeLines | RecipeLineId | CompanyId, RecipeId, IngredientProductId, Quantity |
| KitchenTickets | KitchenTicketId | CompanyId, RestaurantOrderId, Status, StationCode, CreatedAtUtc |

### Synchronization, audit, and licensing
| Table | Primary key | Important columns / constraints |
|---|---|---|
| SyncOperations | SyncOperationId | CompanyId, DeviceId, OperationId, OperationType, Payload, Status, ReceivedAtUtc; unique (CompanyId, DeviceId, OperationId) |
| SyncConflicts | SyncConflictId | CompanyId, SyncOperationId, ConflictType, Details, ResolutionStatus, ResolvedBy |
| Devices | DeviceId | CompanyId, BranchId, DeviceKeyHash, Name, LastSeenAtUtc, IsActive |
| AuditLogs | AuditLogId | CompanyId, UserId nullable, Action, EntityType, EntityId, OccurredAtUtc, CorrelationId |
| SubscriptionPlans | SubscriptionPlanId | Code, Name, IsActive |
| Subscriptions | SubscriptionId | CompanyId, SubscriptionPlanId, StartsAtUtc, EndsAtUtc, Status |
| FeatureEntitlements | FeatureEntitlementId | SubscriptionPlanId, FeatureCode, IsEnabled |

## 3. Mandatory integrity rules

1. Use decimal(19,4) for quantities and a documented decimal precision for prices/costs; never use floating point for money.
2. Tenant-owned foreign key relationships must include CompanyId in the relationship or be protected by equivalent composite unique keys and server-side tenant checks.
3. Unique business keys must be tenant-scoped, e.g. (CompanyId, DocumentNo).
4. Client operation IDs must be unique in a defined scope and persisted with the resulting business document.
5. Posting must be atomic: document status, stock movements, balance updates, and journal entries commit or roll back together.
6. Posted documents are immutable. Correct through returns, reversals, or adjustment documents.
7. Journal entries must balance before posting; enforce in application/domain service and transaction boundary (a row CHECK constraint cannot validate aggregate line totals).
8. StockBalances is a maintained projection; StockMovements is the auditable movement history.
9. Use UTC timestamps for storage and company timezone for display/business-date calculation.
10. Add rowversion to mutable aggregate roots for optimistic concurrency.

## 4. Decisions required before production migrations

- Inventory valuation: weighted average vs FIFO.
- Negative inventory policy per company/branch.
- Tax rounding and inclusive/exclusive tax policy.
- Document numbering under offline operation.
- Whether customer/supplier accounts share a unified party table.
- Identity provider and password/session lifecycle.
- SQL Server edition and target version.
- Restaurant recipe costing and wastage policy.
- Data retention, audit retention, and backup policy.

## 5. ERD completion status

This is a detailed logical ERD baseline, not yet a physical SQL Server schema. The next engineering gate is to resolve the decisions above, define exact column types/indexes/delete behaviors, then create versioned migrations and automated integrity tests.
