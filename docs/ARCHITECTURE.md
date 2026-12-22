# AHT POS — Target Architecture (Django / PostgreSQL)

**Status:** Migration branch foundation; business modules are being ported and are not yet production-ready.

## 1. System context
AHT POS remains a separate product and repository from AHT ERP. The two products share a technology baseline, not a shared database or coupled runtime. Future integration must use versioned APIs and explicit data contracts.

## 2. Technology stack
- Frontend: React + TypeScript + Vite, Arabic RTL, PWA.
- Backend: Python 3.12 + Django 5.x + Django REST Framework.
- Database: PostgreSQL 16.
- Application server: Gunicorn.
- Reverse proxy/static frontend: Nginx.
- Packaging: Docker Compose.
- CI: GitHub Actions with PostgreSQL integration checks and frontend build.

## 3. Frontend
- Keep the existing React + TypeScript + Vite application.
- Preserve Arabic RTL and responsive cashier workflows.
- Use IndexedDB and a durable outbox for offline operations in phase 9.
- Do not treat client-calculated totals or client-side company IDs as authoritative.

## 4. Backend
- Organize business domains into Django apps/services and DRF endpoints.
- Use serializers for request/response validation.
- Use Django ORM and versioned migrations as the default schema management.
- Use `transaction.atomic()` and row-level locking for inventory and financial posting.
- Enforce tenant ownership and business invariants on the server.
- Authentication, users, and permissions remain scheduled for phase 10 per the product owner's approved order.

## 5. Database
PostgreSQL is the authoritative database for the migrated application. SQL Server migrations are retained temporarily as historical implementation references only; they are not executable PostgreSQL migrations. Every table and constraint must be recreated and validated through Django/PostgreSQL migrations.

## 6. Transaction and accounting integrity
- Posting a business document and its stock/accounting effects must be atomic.
- Debit and credit totals must balance exactly.
- Posted documents are immutable; corrections use reversal or adjustment documents.
- Inventory movements remain append-only and balances are updated transactionally.
- Weighted-average costing and concurrency behavior must be preserved from the legacy implementation.

## 7. Offline synchronization
1. Client records an operation with a UUID in IndexedDB.
2. The operation is durably queued before the UI reports it as queued.
3. The client submits operations with idempotency identifiers when online.
4. The API validates company/branch scope and processes each operation transactionally.
5. The server returns accepted, already-processed, rejected, or conflict status.
6. The client retains unresolved operations until reconciliation.

Offline stock cannot be globally current across disconnected devices. Product behavior must state the selected conflict and negative-stock policy.

## 8. Deployment and security
- Run PostgreSQL, Django/Gunicorn, and the React static frontend behind Nginx using Docker Compose.
- Keep secrets in environment variables or secret files, never in source control.
- Use backups and test restoration before upgrades.
- Until phase 10 is implemented and verified, business APIs must not be exposed to the public internet or used with real customer data.

## 9. Migration boundary
The migration is incremental. Legacy ASP.NET Core source and SQL Server schema files remain available for behavioral reference until each domain has a Django model, PostgreSQL migration, DRF endpoint, automated tests, and frontend integration. No legacy module is considered migrated merely because the new runtime starts.
