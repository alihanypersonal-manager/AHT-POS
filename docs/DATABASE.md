# AHT POS — PostgreSQL Database Specification

**Target database:** PostgreSQL 16  
**Backend target:** Django 5 + Django REST Framework  
**Status:** PostgreSQL 16 is the sole runtime database engine on this branch. Migrations build the complete business schema without inserting business/master data. A CI check asserts all business tables are empty immediately after migration. Populated synthetic backup/restore and 100,000-row performance checks run afterward as isolated test fixtures.

## Migration order

1. `core.0001_initial`: creates companies, branches, and warehouses.
2. `core.0002_pos_business_schema`: applies PostgreSQL scripts 001–003 for all POS domains, tenant constraints, and document invariants.
3. `core.0003_orm_compatible_keys`: applies script 004 and adds surrogate keys where Django ORM requires a single-column primary key.
4. `core.0004_query_indexes`: applies script 005 for query and foreign-key access paths.
5. `core.0005_integrity_hardening`: applies script 006 for missing branch/warehouse ownership, base-unit consistency, posted-line immutability, quantity reconciliation, and recipe-unit validation.
6. `core.0006_company_rls`: applies script 007 to enable and force company-scoped RLS on every `pos_` table.
7. `backend/core/domain_models.py`: typed unmanaged Django ORM mappings for the physical POS tables; the SQL migrations remain the schema owner.
6. `database/postgresql/verify_schema.sql`: validates table/constraint presence and executes transactional integrity tests.

All schema scripts under `database/postgresql/` are PostgreSQL-native and are the only standalone SQL schema scripts retained in this repository. Each numbered schema script is mirrored byte-for-byte under `backend/core/migrations/sql/` and is applied by its corresponding Django migration.

## Domain inventory

### Organization and configuration
- Django core: Company, Branch, Warehouse.
- `core_companymembership`: company/user membership with owner, admin, manager, cashier, and viewer roles.
- `core_branchmembership`: branch-specific manager, cashier, and viewer access, with composite foreign keys enforcing company ownership.
- `pos_company_settings`: negative-stock policy, tax rounding, tax calculation mode, credit-sale policy.
- `pos_tax_profiles`: percentage, inclusive/exclusive mode, active lifecycle.
- `pos_devices`, `pos_audit_logs`: terminal identity and audit events.

### Catalog and pricing
- `pos_categories`: company-scoped hierarchy.
- `pos_units`: precision 0–4.
- `pos_products`: SKU, category, base unit, tax profile, type, inventory tracking.
- `pos_product_units`: product-specific unit conversion snapshots; exactly one base unit per product is enforced at commit.
- `pos_product_barcodes`: tenant-unique barcodes and one primary barcode per product.
- `pos_product_prices`, `pos_price_lists`, `pos_price_list_items`: standard and customer/branch price-list foundation.

### Inventory
- `pos_stock_balances`: current quantity and weighted-average cost by company/warehouse/product.
- `pos_stock_movements`: append-only inventory ledger with idempotency.
- `pos_stock_documents`, `pos_stock_document_lines`: receipts and issues.
- `pos_stock_transfers`, `pos_stock_transfer_lines`: warehouse transfers.
- `pos_stock_counts`, `pos_stock_count_lines`: count snapshots, submission, approval and variances.

### Purchasing and suppliers
- `pos_suppliers`: company-scoped supplier master.
- `pos_purchase_invoices`, `pos_purchase_invoice_lines`: supplier invoices, unit/tax/cost snapshots.
- `pos_supplier_payments`, `pos_supplier_payment_allocations`: partial and multi-invoice payments.
- `pos_purchase_returns`, `pos_purchase_return_lines`: returns and source invoice references.

### Sales, customers and collections
- `pos_customers`: contact, tax and credit data.
- `pos_sales_invoices`, `pos_sales_invoice_lines`: invoices, line-level tax and COGS snapshots.
- `pos_sales_returns`, `pos_sales_return_lines`: source invoice-line references and return valuation snapshots.
- `pos_payment_methods`, `pos_payments`, `pos_payment_allocations`: cash/card/other methods, receipts/refunds, split allocation and unallocated amounts.

### Cash and accounting
- `pos_cash_registers`, `pos_cash_shifts`, `pos_cash_transactions`: register sessions and cash movement tracking.
- `pos_accounts`: company chart of accounts.
- `pos_fiscal_periods`: date-bounded periods with a no-overlap exclusion constraint.
- `pos_journal_entries`, `pos_journal_entry_lines`: journal header and debit/credit lines.
- `pos_posting_rules`: event-to-account mapping.

### Restaurants and cafés
- `pos_restaurant_areas`, `pos_restaurant_tables`: branch areas and seating.
- `pos_restaurant_orders`, `pos_restaurant_order_lines`: dine-in, takeaway, delivery order foundation.
- `pos_modifier_groups`, `pos_modifier_options`, `pos_product_modifier_groups`, `pos_restaurant_order_line_modifiers`: configurable extras and price snapshots.
- `pos_recipes`, `pos_recipe_lines`: recipe and ingredient consumption foundation.
- `pos_kitchen_tickets`: kitchen station workflow.

### Offline and synchronization
- `pos_sync_operations`: device-scoped idempotency, JSON payload and processing result.
- `pos_sync_conflicts`: conflict resolution state.
- `pos_devices`: company/branch device registry.

## Database invariants enforced

1. Company ownership is part of unique keys and composite foreign keys for cross-domain relationships.
2. Branch/warehouse references must belong to the same company; warehouse-bound documents must match both company and branch.
3. Money, costs, tax and quantities use PostgreSQL `numeric`, not floating point.
4. A product must have exactly one base product-unit mapping at transaction commit.
5. Product barcode is unique per company; only one primary barcode per product.
6. A payment allocation cannot exceed its payment; allocations must reference the same customer/supplier and are immutable except for a one-way reversal marker.
7. Journal entries cannot be posted unless debit equals credit and the total is greater than zero.
8. Journal entries cannot be posted into closed periods or outside their selected fiscal period.
9. Fiscal periods cannot overlap within a company.
10. Posted financial/stock documents and their lines are immutable; corrections use return, reversal or adjustment documents.
11. Stock movements are append-only.
12. Negative stock is rejected unless the company explicitly enables it.
13. Sales/purchase returns cannot exceed the original invoice-line quantity when posted.
14. Two open shifts cannot use the same cash register simultaneously; a table cannot have multiple active dine-in orders.
15. Idempotency keys prevent duplicate receipts, invoices, stock documents and synchronization operations in their defined company/device scope.
16. Payments and warehouse-bound business documents must reference a branch and warehouse belonging to the same company and branch.
17. A product's declared base unit must be its single base product-unit mapping; converted base quantities must reconcile to quantity × conversion snapshot at four decimal places.
18. Submitted/approved stock-count lines and posted document lines reject inserts, updates, deletes, and moves between parents.
19. Recipe ingredient units must be active product-specific units; sales invoice device references are company-scoped.
20. Every POS business table has forced company-level RLS; missing tenant context is default-deny. The context must be set transaction-locally from authenticated membership.

## Numeric and date conventions

| Data | PostgreSQL type |
|---|---|
| Money, tax, cost, balances | `numeric(19,4)` |
| Quantity | `numeric(19,4)` |
| Unit conversion | `numeric(19,6)` |
| Tax percentage | `numeric(9,4)` |
| Exchange rate | `numeric(19,6)` |
| Entity IDs | `uuid` |
| Stored timestamps | `timestamptz` |
| Business dates | `date` |
| Flexible sync/audit payload | `jsonb` |

Store timestamps in UTC. Use `Africa/Cairo` for the company business timezone and business-date interpretation.

## Fresh empty database and populated backup/restore

- The live Django runtime and schema are PostgreSQL-only.
- SQL Server migration scripts, catalog-capture utilities, and SQL Server-to-PostgreSQL mapping documents have been removed from this repository. No legacy SQL Server schema files are used by the build, migrations, or runtime.
- `database/postgresql/verify_empty_database.sql` asserts that migrations create no business data. CI then seeds deterministic synthetic company, branch, warehouse, unit, product and product-unit records, generates a 100,000-row movement workload, and validates populated backup/restore.

## Explicitly deferred from the database-first gate

- Django ORM models for every table and generated/verified Django migration state.
- Authentication users, roles, permissions and branch access: phase 10 as approved. Audit actor fields are nullable until then.
- Import from any external/legacy system: deferred unless an owner-approved source export and separate import specification are provided.
- Backup/restore, point-in-time recovery and production performance tests.
- Stored posting services for stock/cost/accounting; database constraints protect invariants, while Django services will perform atomic workflows with `transaction.atomic()` and row locks.

## Verification

CI applies Django migrations, verifies that all business tables are initially empty, then tests a synthetic populated workload and verifies the PostgreSQL 16 schema, constraints, Django registration, and backend test suite. The CI workload seeds deterministic company/branch/warehouse/unit/product rows, generates 100,000 synthetic stock movements, runs `EXPLAIN (ANALYZE, BUFFERS)` for a product stock-card lookup, dumps the populated database, restores it into a separate database, and verifies the fixture company, product, and all 100,000 movements survived. This validates a repeatable synthetic workload and populated restore path; it is not a production-data rehearsal or a performance SLA. The verification covers table presence, tenant boundary rejection, base-unit integrity, payment over-allocation rejection, balanced/unbalanced journals, return quantity limits, negative-stock policy, and immutability of posted invoices and stock movements.

The `aht.current_company_id` GUC is a transaction-local scope, not an authentication credential. Organization APIs use authenticated company memberships and branch grants; the initial company creator is assigned owner. Existing companies need an explicit owner bootstrap using `python manage.py bootstrap_company_owner --company-code CODE --username SUPERUSER`. Only trusted server code may set it after validating the user's company membership. Branch-level authorization, role permissions, MFA, and production release acceptance remain separate gates.

Do not call the database production-ready until ORM mapping, full application integration, backup/restore, and release acceptance are complete.
