# AHT POS — Django / PostgreSQL Migration Plan

**Target:** align AHT POS with the AHT ERP application stack while retaining separate product repositories and domain boundaries.

## Target stack
- Frontend: existing React + TypeScript + Vite + PWA.
- Backend: Python 3.12, Django 5.x, Django REST Framework.
- Database: PostgreSQL 16.
- Runtime: Gunicorn behind Nginx.
- Deployment: Docker Compose.
- CI: GitHub Actions with PostgreSQL service, Django checks/tests, and frontend build.

## Safety rules
1. All work is isolated on `migration/django-postgresql`; `main` remains unchanged.
2. Existing ASP.NET Core files and SQL Server migrations are retained as read-only migration references until replacements are implemented and verified.
3. Do not point the new application at the old SQL Server database.
4. Data conversion must be a separate, repeatable ETL/import process with row counts, totals, referential-integrity checks, and rollback/backup instructions.
5. Port behavior, not just endpoint names: tenant scoping, atomic posting, immutable posted documents, weighted-average costing, concurrency controls, and idempotency must be preserved.
6. Authentication remains in the user-approved phase 10. Until then, business endpoints must remain restricted to isolated development/test environments and never be exposed publicly.
7. No module is marked migrated until its Django API, PostgreSQL migrations, automated tests, and frontend integration pass.

## Port order
1. Platform: Django project, PostgreSQL, health checks, container deployment, CI.
2. Companies, branches, warehouses.
3. Product catalog, categories, units, barcodes, tax profiles, payment methods.
4. Inventory receipts/issues, weighted-average valuation, transfers, stock counts, locking and rollback.
5. Suppliers, purchase invoices, supplier payments, purchase returns.
6. Sales invoices, customer collections, sales returns, refunds and statements.
7. Restaurant operations.
8. Accounting, cash management and tax posting.
9. Reports.
10. Offline outbox and synchronization.
11. Authentication, users and permissions.
12. Regression, data migration rehearsal, backup/restore and release acceptance.

## PostgreSQL conversion requirements
- Replace SQL Server-specific types, identity syntax, T-SQL batches, locking hints, and SQL Server-specific constraints with Django ORM migrations or PostgreSQL-compatible SQL.
- Use Django `transaction.atomic()` and `select_for_update()` for critical stock and financial posting workflows.
- Preserve decimal precision for money and quantities.
- Add database-enforced company-scoped unique constraints and foreign keys.
- Verify concurrent sales/stock posting and duplicate-request idempotency against PostgreSQL.
- Use explicit migration scripts for any import from SQL Server; never assume old SQL migrations can run unchanged on PostgreSQL.

## Current gate
The Django/PostgreSQL runtime scaffold exists. Business-domain models and endpoints have not yet been ported. Legacy .NET/SQL Server code remains in the repository as a reference and must not be represented as migrated functionality.
