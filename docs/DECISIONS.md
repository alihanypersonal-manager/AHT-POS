# AHT POS — Architecture Decisions

**Status:** Approved migration target on branch `migration/django-postgresql`.

## 1. Runtime
- Frontend: React + TypeScript + Vite + PWA.
- Backend: Python + Django REST Framework.
- Database: PostgreSQL 16.
- Deployment: Docker Compose, Gunicorn, Nginx.
- CI: GitHub Actions with PostgreSQL service.

## 2. Product boundaries
- AHT POS and AHT ERP remain separate applications, repositories, and databases.
- They share a technology baseline and may integrate through versioned APIs.
- Do not share tables or couple application internals.

## 3. Delivery order and identity deferral
- Preserve the approved module order: companies/catalog/inventory/purchasing/sales/restaurant/accounting/reports/offline/auth/final acceptance.
- Authentication, user management, roles, and permissions remain phase 10.
- CompanyId and BranchId ownership must be built into business models from the start.
- Before phase 10 is complete, unauthenticated business APIs are isolated development/test only and must not be exposed publicly.

## 4. Data integrity
- Use Django ORM migrations for PostgreSQL; legacy SQL Server scripts are references only.
- Use DecimalField for monetary and quantity values.
- Use database constraints and tenant-scoped uniqueness.
- Use transaction.atomic and select_for_update for stock and financial posting.
- Posted documents are immutable; correct them with reversals/adjustments.
- Preserve weighted-average costing, stock concurrency guards, and idempotency.

## 5. Migration discipline
- Work on a dedicated migration branch; do not replace main until the complete migration is reviewed and accepted.
- Port and test each module before moving to the next.
- Do not claim a feature is migrated until model, PostgreSQL migration, API, tests, and frontend integration are verified.
- Do not delete legacy code until replacement coverage and data conversion have passed.
