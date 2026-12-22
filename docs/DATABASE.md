# AHT POS — PostgreSQL Data Model and Migration Notes

**Status:** Domain map only. The Django/PostgreSQL runtime is present, but the business schema has not yet been ported.

## Domain map to implement
- Organization: Companies, Branches, Warehouses.
- Catalog: Products, Categories, Units, ProductUnits, Barcodes, TaxProfiles, PriceLists.
- Inventory: StockMovements, StockBalances, StockTransfers, StockCounts, CostLayers.
- Purchasing: Suppliers, PurchaseInvoices, PurchaseInvoiceLines, PurchaseReturns, SupplierPayments.
- Sales: Customers, SalesInvoices, SalesInvoiceLines, SalesReturns, Payments, PaymentAllocations, CustomerCollections.
- Cash management: CashRegisters, CashShifts, CashTransactions, PaymentMethods.
- Accounting: Accounts, FiscalPeriods, JournalEntries, JournalEntryLines, PostingRules.
- Restaurant: DiningTables, RestaurantOrders, RestaurantOrderLines, Recipes, KitchenTickets.
- Synchronization: SyncOperations, SyncConflicts, IdempotencyRecords, AuditLogs.

## Modeling rules
1. Every tenant-owned row carries a company relationship; branch/warehouse ownership is explicit where applicable.
2. Use database-enforced unique constraints and foreign keys, including company-scoped uniqueness.
3. Use `DecimalField` for quantities, prices, costs, tax, and totals; never binary floating point for money.
4. Use timezone-aware timestamps and the `Africa/Cairo` business timezone.
5. Posted documents are immutable; corrections use reversal or adjustment documents.
6. Stock movements are retained as ledger events; balances are not the only inventory history.
7. Use `transaction.atomic()` and `select_for_update()` for concurrent stock and financial posting.
8. Keep source-document references on inventory movements and journal entries.
9. Implement idempotency before enabling retryable/offline posting.

## Legacy schema boundary
The existing `database/migrations/*.sql` files are SQL Server/T-SQL scripts. They must not be executed against PostgreSQL. They remain reference material until equivalent Django ORM migrations have been created and tested.

## Data conversion
A future SQL Server-to-PostgreSQL importer must:
- take a verified source backup;
- preserve primary keys and document references where practical;
- import in dependency order;
- report source/target row counts and financial/inventory control totals;
- validate company/branch/product relationships and orphan records;
- compare per-company stock quantities and valuation, sales/purchase totals, receivables/payables, and journal debit/credit totals;
- support dry-run and a documented rollback path.
