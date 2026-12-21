# AHT POS — Initial Database Domain Map

**Status:** Conceptual domain map only. This is not a finalized ERD or executable migration.

## 1. Tenant and access
- Companies
- Branches
- Warehouses
- Devices
- Users
- Roles
- Permissions
- UserRoles
- RolePermissions
- UserBranchAccess

## 2. Catalog
- Products
- ProductVariants
- Categories
- Units
- ProductUnits
- Barcodes
- TaxProfiles
- PriceLists
- ProductPrices

## 3. Sales and payments
- SalesInvoices
- SalesInvoiceLines
- SalesReturns
- SalesReturnLines
- Payments
- PaymentAllocations
- PaymentMethods
- CashRegisters
- CashShifts
- CashTransactions

## 4. Inventory
- StockMovements
- StockBalances
- StockTransfers
- StockTransferLines
- StockCounts
- StockCountLines
- CostLayers (subject to selected costing method)

## 5. Purchasing and parties
- Customers
- Suppliers
- PurchaseInvoices
- PurchaseInvoiceLines
- PurchaseReturns
- PurchaseReturnLines
- SupplierPayments
- CustomerCollections

## 6. Accounting
- Accounts
- FiscalPeriods
- JournalEntries
- JournalEntryLines
- PostingRules
- CostCenters (later / optional)

## 7. Restaurant
- DiningTables
- RestaurantOrders
- RestaurantOrderLines
- Recipes
- RecipeLines
- KitchenTickets
- KitchenTicketLines

## 8. Synchronization and audit
- SyncOperations
- SyncConflicts
- IdempotencyRecords
- AuditLogs

## 9. Subscription and licensing
- SubscriptionPlans
- Subscriptions
- FeatureEntitlements
- LicenseActivations

## 10. Modeling rules to preserve
- Define primary keys, foreign keys, unique constraints, and indexes explicitly.
- Tenant-owned rows must be scoped by CompanyId.
- Branch and warehouse scope must be explicit where relevant.
- Use decimal types with documented precision for quantities, prices, and amounts.
- Store timestamps consistently and define business timezone behavior.
- Use status transitions rather than deleting posted business documents.
- Keep source document references on journal entries and inventory movements.
- Define idempotency uniqueness scope before writing synchronization migrations.
- Do not treat StockBalances as the only inventory history; retain movement records.
