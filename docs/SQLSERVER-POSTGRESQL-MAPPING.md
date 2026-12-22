# SQL Server → PostgreSQL data conversion map

**Status: source-schema inventory and mapping plan only. No production data has been exported or imported.**

## Sources inspected

The legacy SQL Server T-SQL reference migrations in `database/migrations/`:
- `001_initial_core.sql`
- `002_product_catalog.sql`
- `003_inventory_operations.sql`
- `004_purchasing.sql`
- `005_sales_pos.sql`

These files define the legacy source as schema `pos` and use SQL Server identifiers such as `uniqueidentifier`, `nvarchar`, `datetime2`, `bit`, `rowversion`, `NEWSEQUENTIALID()`, and T-SQL batches. They are not executable PostgreSQL migrations.

## Table mapping inventory

| Legacy SQL Server table | PostgreSQL target |
|---|---|
| `pos.Companies` | `core_company` |
| `pos.Branches` | `core_branch` |
| `pos.Warehouses` | `core_warehouse` |
| `pos.TaxProfiles` | `pos_tax_profiles` |
| `pos.Categories` | `pos_categories` |
| `pos.Units` | `pos_units` |
| `pos.Products` | `pos_products` |
| `pos.ProductUnits` | `pos_product_units` |
| `pos.ProductBarcodes` | `pos_product_barcodes` |
| `pos.ProductPrices` | `pos_product_prices` |
| `pos.Customers` | `pos_customers` |
| `pos.Suppliers` | `pos_suppliers` |
| `pos.PaymentMethods` | `pos_payment_methods` |
| `pos.StockBalances` | `pos_stock_balances` |
| `pos.StockDocuments` / `pos.StockDocumentLines` | `pos_stock_documents` / `pos_stock_document_lines` |
| `pos.StockTransfers` / `pos.StockTransferLines` | `pos_stock_transfers` / `pos_stock_transfer_lines` |
| `pos.StockCounts` / `pos.StockCountLines` | `pos_stock_counts` / `pos_stock_count_lines` |
| `pos.StockMovements` | `pos_stock_movements` |
| `pos.PurchaseInvoices` / `pos.PurchaseInvoiceLines` | `pos_purchase_invoices` / `pos_purchase_invoice_lines` |
| `pos.SupplierPayments` | `pos_supplier_payments` |
| `pos.PurchaseReturns` / `pos.PurchaseReturnLines` | `pos_purchase_returns` / `pos_purchase_return_lines` |
| `pos.SalesInvoices` / `pos.SalesInvoiceLines` | `pos_sales_invoices` / `pos_sales_invoice_lines` |
| `pos.Payments` | `pos_payments` |
| `pos.SalesReturns` / `pos.SalesReturnLines` | `pos_sales_returns` / `pos_sales_return_lines` |

Accounting, cash, restaurant, modifiers, recipe, device, audit and sync tables have PostgreSQL targets documented in `DATABASE.md`. Their legacy-source table/column mapping must be completed against the actual deployed SQL Server catalog before a production ETL is approved; do not infer undocumented tables or columns.

## Conversion rules

| SQL Server source | PostgreSQL target / rule |
|---|---|
| `uniqueidentifier` | `uuid`; preserve IDs to retain all FK relationships |
| `nvarchar(n)` | `varchar(n)` or `text`; preserve Unicode |
| `bit` | `boolean` |
| `datetime2` / UTC columns | `timestamptz`; normalize source UTC values explicitly |
| `date` | `date` |
| `decimal(p,s)` / `numeric` | `numeric` with target precision; reject overflow, never cast through float |
| SQL Server `rowversion` | Do not copy as a concurrency token; generate a new target version strategy if required |
| `NEWID()` / `NEWSEQUENTIALID()` defaults | Target UUID defaults apply only to newly created rows; imported IDs are retained |
| SQL Server identity | Preserve source key values and reset target sequences only if the target uses identity columns |
| SQL Server status/tinyint enums | Preserve numeric values; validate against PostgreSQL CHECK constraints |
| nullable legacy idempotency keys | Backfill deterministic unique migration keys before target NOT NULL constraints, recording the generated mapping |

## Required ETL order

1. Companies → branches → warehouses.
2. Tax profiles, categories, units, payment methods.
3. Products → product units → barcodes → prices.
4. Customers and suppliers.
5. Stock documents, transfers, counts, movements and balances (preserve movement history; reconcile balances against ledger).
6. Purchase invoices and lines → supplier payments and allocations → purchase returns and lines.
7. Sales invoices and lines → payments and allocations → sales returns and lines.
8. Cash/accounting, restaurant, recipes/modifiers, devices/audit and sync only after exact legacy source catalog mapping is confirmed.

For every batch: stage to temporary tables, validate source and target row counts, preserve UUIDs, load parent before child, capture rejected rows with reasons, and commit the batch atomically. Do not disable constraints to force a load. Reconcile monetary totals by company and business date, inventory quantities/value by company/warehouse/product, and payment allocation totals.

## Rehearsal and release criteria

- A read-only source connection and an encrypted, access-controlled backup are required.
- Capture SQL Server catalog metadata (tables, columns, types, nullability, PK, FK, unique indexes, defaults) from the actual source database; compare it with this map before building final column-level transforms.
- First run is dry-run/staging only. Second run loads a disposable PostgreSQL instance.
- A rehearsal report must include source/target row counts per table, rejected rows, FK orphans, duplicate keys, numeric overflow, invoice totals, stock valuation reconciliation and elapsed time.
- No source database or real customer data is included in this repository.
- Production import is blocked until an owner-approved downtime/cutover and rollback plan exists.
