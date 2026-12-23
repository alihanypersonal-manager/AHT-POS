# AHT POS — Django / PostgreSQL Migration Plan

**Target:** align AHT POS with the AHT ERP application stack while retaining separate product repositories and domain boundaries.

## Target stack
- Frontend: existing React + TypeScript + Vite + PWA.
- Backend: Python 3.12, Django 5.x, Django REST Framework.
- Database: PostgreSQL 16 (sole supported runtime database).
- Runtime: Gunicorn behind Nginx.
- Deployment: Docker Compose.
- CI: GitHub Actions with PostgreSQL service, Django checks/tests, and frontend build.

## Safety rules
1. All work is isolated on `migration/django-postgresql`; `main` remains unchanged.
2. PostgreSQL-native Django migrations and SQL scripts are the only database schema source in this branch. Legacy SQL Server migration scripts and catalog-capture files have been removed.
3. Do not configure the application to connect to SQL Server.
4. Any future data import must use a separately supplied, owner-approved source export and a repeatable ETL/import process with row counts, totals, referential-integrity checks, and rollback/backup instructions. No SQL Server source schema or production data is included in this repository.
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
12. Regression, PostgreSQL backup/restore and release acceptance.

## PostgreSQL database requirements
- Use PostgreSQL-native types, constraints, indexes and Django ORM migrations.
- Use Django `transaction.atomic()` and `select_for_update()` for critical stock and financial posting workflows.
- Preserve decimal precision for money and quantities.
- Add database-enforced company-scoped unique constraints and foreign keys.
- Verify concurrent sales/stock posting and duplicate-request idempotency against PostgreSQL.
- Do not introduce SQL Server-specific types, T-SQL batches, locking hints, or SQL Server connection dependencies.

## Legacy source boundary

`backend/AhtPos.Api` is retained legacy ASP.NET Core / SQL Server reference code. It is not built into or deployed by the target Docker Compose runtime. Its CI build is compile-only and must not be interpreted as a second supported backend. Do not add new product features or identity integration to this legacy project as part of the Django/PostgreSQL migration.

## Current gate
The Django/PostgreSQL runtime scaffold and business schema are present. Business-domain APIs and frontend integrations remain subject to their respective implementation and test gates. SQL Server schema scripts are not part of this repository or runtime.
