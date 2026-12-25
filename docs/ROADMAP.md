# AHT POS — Delivery Roadmap

> **Migration branch notice:** The completion marks below describe the previous ASP.NET Core / SQL Server implementation. They are historical reference only. On `migration/django-postgresql`, no business phase is considered migrated until its Django models, PostgreSQL migrations, DRF APIs, automated tests, and frontend integration are ported and verified. See [MIGRATION-PLAN.md](MIGRATION-PLAN.md).

## Migration execution gate
- [x] Dedicated migration branch created; main remains unchanged.
- [x] Django / DRF project scaffold added.
- [x] PostgreSQL 16 configuration and Docker Compose service added.
- [x] Nginx + Gunicorn deployment scaffold added.
- [x] CI changed to Django checks, PostgreSQL migrations/tests, and frontend build.
- [x] Port company / branch / warehouse domain (Django models, PostgreSQL migration, DRF CRUD API, tenant-scope checks, soft deactivation; CI run #159 passed, including company deactivation cascade tests).
- [x] Define complete PostgreSQL physical schema for catalog, inventory, purchasing, sales, cash, accounting, restaurant, devices, audit and sync.
- [x] Add tenant-scoped composite keys, branch/warehouse ownership constraints, and uniqueness rules.
- [x] Add PostgreSQL query and foreign-key indexes through Django migration `core.0004_query_indexes` (CI run #211).
- [x] Add posting/immutability, weighted-average balance policy guard, payment allocation limits, return quantity limits, fiscal-period and journal balancing invariants.
- [x] Verify v4 database hardening, company RLS migration, and expanded SQL acceptance tests in CI (CI run #291 passed on the reviewed code commit).
- [x] Apply complete PostgreSQL schema through Django migrations and pass database integrity verification in CI run #201.
- [x] Expand integrity verification for return quantity limits, negative-stock policy, allocation caps, journal balancing, and posted-document immutability (CI run #205, 10 backend tests passed).
- [x] Add typed unmanaged Django ORM mappings for all PostgreSQL business tables and verify every mapping resolves to a real table (CI run #205).
- [x] Inspect legacy SQL Server T-SQL migration sources and document the verified table-level PostgreSQL target map and type-conversion/ETL rules (`docs/SQLSERVER-POSTGRESQL-MAPPING.md`).
- [x] Add deterministic populated PostgreSQL backup/restore fixture and CI assertions for restored company/product records.
- [x] Add synthetic 100,000-row stock-ledger performance workload and product/date index; CI runs `EXPLAIN (ANALYZE, BUFFERS)` and verifies all generated rows survive backup/restore.
- [x] Declare PostgreSQL 16 as the only runtime database engine on the migration branch; Django settings use PostgreSQL only.
- [x] Add a fresh-database verifier and CI gate proving schema migrations insert no business/master data.
- [x] Document empty PostgreSQL provisioning and safe reset boundaries in `docs/FRESH-POSTGRESQL-SETUP.md`.
- [ ] Confirm whether legacy SQL Server T-SQL reference files should be deleted from Git; they are not used by the PostgreSQL runtime.
- [ ] Identify and explicitly authorize retirement/deletion of any existing SQL Server database instance; no database host or destructive target has been identified.
- [ ] Review benchmark execution plan/latency from successful CI and establish a representative production-scale acceptance threshold.
- [ ] Complete production backup/restore, regression and release acceptance.
- [x] Implement authenticated company membership, branch-level grants, role checks, and authorization tests for the development-only organization APIs (CI run #311).
- [ ] Integrate `core.tenant_context.company_scope()` into every POS business service/API as those services are ported; do not expose business APIs before this gate.
- [x] Implement administrator-only endpoint for revoking all active sessions of a target user; authorization, multi-session deletion, invalid-ID, and unknown-user tests passed in CI run #344.
- [x] Verify administrative session revocation tests in CI (run #344, commit `447385eb7405ad781da57f06940ba3fb5b3eabfc`).
- [ ] Implement MFA, password recovery, login lockout, and production secrets management.
- [x] Confirm the target runtime is Django 5 + PostgreSQL only; the remaining ASP.NET Core / SQL Server project is legacy reference code, is not part of Docker Compose deployment, and its business endpoints remain Development-only. Do not build cross-backend identity integration for this migration.
- [ ] Implement the complete Django session login UI/API, verified-email account recovery, durable login lockout, MFA, and production secrets management. Session login API and CSRF bootstrap are now present; automated coverage is being expanded.
- [x] Add an ASP.NET Core API Release build to GitHub Actions; verify the new job in CI before treating .NET source as covered by CI.
- [x] Verify session-only authentication, current-session logout, and password-change endpoints in CI (run #327 passed).


**Execution order:** The product is delivered in the 11 user-approved phases below. Authentication and permissions are intentionally phase 10.
**Progress rule:** A task is complete only when its output exists and has been verified. Documentation does not count as implemented application functionality.

## Phase 0 — Product and technical baseline
- [x] Confirm retail and restaurant target.
- [x] Confirm hybrid offline/online direction and ERP-ready foundation.
- [x] Record requirements, architecture, decisions, and logical ERD.
- [x] Draft initial SQL Server core schema (migration 001).
- [x] Execute and validate migration 001 against SQL Server 2022 in CI (run #18 passed).
- [ ] Complete physical data dictionary and customer design review.

## Phase 1 — Companies, branches, and warehouses
- [x] Company create, read, update, and deactivate API workflows (parameterized SQL).
- [x] Branch create, read, update, and deactivate API workflows scoped to CompanyId.
- [x] Warehouse create, read, update, and deactivate API workflows scoped to CompanyId + BranchId.
- [x] Enforce company/branch ownership in the existing composite foreign keys and scoped API queries.
- [x] Frontend Arabic RTL management screens with API integration, selection, validation, edit, and soft-deactivation.
- [x] Verify API smoke suite for company/branch/warehouse CRUD, tenant boundary, and cascading deactivation (CI run #20 passed).
- [x] Confirm SQL migration 001 and tenant-integrity smoke tests pass in CI (CI run #20 passed).

## Phase 2 — Products, categories, units, and barcodes
- [x] Category hierarchy and lifecycle (CRUD API, Arabic RTL UI, parent ownership, cycle guard, and in-use lifecycle guard).
- [x] Units and decimal precision 0–4, including per-product conversion units and immutable base-unit rule.
- [x] Product catalog with company-scoped SKU uniqueness, description, product type, inventory tracking, and soft deactivation.
- [x] Multiple barcodes with company-scoped uniqueness and one primary barcode per product.
- [x] Product management screens and API validation, including category/unit/product updates and alternate-unit conversion management.
- [x] Automated catalog SQL Server/API smoke tests (CI run #45 passed).

## Phase 3 — Inventory and stock operations
- [x] Draft inventory posting, weighted-average costing, transfer, and count-lock design documented in docs/INVENTORY-DESIGN.md.
- [x] Migration 003 for stock documents, transfers, and physical counts; SQL Server migration execution passed in CI run #50.
- [x] Development APIs for stock receipt/issue posting, balance reads, movement history, warehouse transfers, and count submit/approve workflows.
- [x] SQL Server API integration tests for weighted average, transfer conservation, negative-stock rollback, idempotency, stock-count locking, approval variance, and lock release (CI run #78 passed).
- [x] Multi-product count submission with positive and negative variance adjustments (CI run #82 passed).
- [x] Arabic RTL inventory workspace for balances, receipts/issues, transfers, multi-product counts, and movement history (TypeScript and production build passed in CI run #82).
- [x] Concurrent issue requests cannot overspend stock (one of two simultaneous issues succeeds; the other is rejected; final balance remains non-negative; CI run #85 passed).
- [ ] Stock receipt and issue documents.
- [ ] Warehouse-to-warehouse transfers with paired movements.
- [ ] Stock counts, variances, and adjustment approval.
- [ ] Moving weighted-average costing.
- [ ] Negative-stock prevention and concurrency-safe balances.
- [ ] Inventory screens, reports, and automated transaction tests.

## Phase 4 — Purchasing, suppliers, and returns
- [x] Purchasing design and subledger rules documented in docs/PURCHASING-DESIGN.md.
- [x] Migration 004 adds supplier contact fields, purchase invoices/lines, supplier payments, and purchase returns/lines; SQL Server execution passed CI run #102.
- [x] Supplier CRUD, payment-method CRUD, and tax-profile CRUD APIs; supplier CRUD integration tests passed in CI run #102.
- [x] Purchase invoice draft/line/tax calculation and atomic stock-receipt posting APIs implemented.
- [x] Supplier payment partial/unallocated posting and supplier statement APIs implemented.
- [x] Purchase return draft/line and atomic stock-decrease posting APIs implemented.
- [x] End-to-end purchasing API tests for tax inclusive/exclusive totals, weighted-average invoice receipts, partial/unallocated payments, overpayment rejection, return valuation/quantity limits, and supplier statement (CI run #109 passed).
- [x] Revalidated active supplier/warehouse checks and serialized purchase return posting against invoice payment posting (CI run #113 passed).
- [x] Arabic RTL purchasing workspace for suppliers, invoices, tax profiles, supplier payments, returns, and statements; TypeScript and production build passed CI run #119.
- [x] Final full CI after correcting supplier payment/statement connection scope; migration 004, Backend build, Frontend typecheck/build, and all API smoke suites passed CI run #120.
- [x] Expanded purchasing hardening tests for unallocated-credit overpayment and protecting product, supplier, and payment-method master data referenced by drafts (CI run #123 passed).
- [ ] Supplier master data.
- [ ] Purchase invoices and line validation.
- [ ] Supplier returns and credit adjustments.
- [ ] Supplier payments and outstanding balances.
- [ ] Atomic stock/cost/accounting integration.
- [ ] Purchasing screens and workflow tests.

## Phase 5 — Cashier, sales, returns, and collections
- [ ] POS checkout and barcode workflow.
- [ ] Discounts, tax profiles, and totals.
- [ ] Cash, card, and split payments.
- [ ] Sales returns, refunds, and reversals.
- [ ] Cash shifts and reconciliation.
- [ ] Receipt output and device compatibility.
- [ ] End-to-end sales tests.

## Phase 6 — Restaurant and café operations
- [ ] Branch tables, zones, and seating status.
- [ ] Dine-in, takeaway, and delivery orders.
- [ ] Order line changes and kitchen ticket lifecycle.
- [ ] Recipes and ingredient consumption.
- [ ] Kitchen display/printing integration.
- [ ] Restaurant workflow tests.

## Phase 7 — Accounting, treasury, and taxes
- [ ] Chart of accounts and opening balances.
- [ ] Cashboxes, banks, receipts, and disbursements.
- [ ] Tax configuration and invoice tax snapshots.
- [ ] Balanced journal entries and posting rules.
- [ ] Period close, reversals, and immutable posted history.
- [ ] Reconciliation and accounting tests.

## Phase 8 — Reports and analytics
- [ ] Sales, margin, cashier, and payment reports.
- [ ] Inventory valuation, movement, and reorder reports.
- [ ] Purchasing and supplier reports.
- [ ] Financial statements and cash reports.
- [ ] Date/branch/product filters and export.
- [ ] Report calculation tests.

## Phase 9 — Offline operation and synchronization
- [ ] PWA installability and IndexedDB persistence.
- [ ] Durable local outbox and operation identifiers.
- [ ] Idempotent synchronization API.
- [ ] Retry, conflict, rejection, and reconciliation flows.
- [ ] Multi-device and clock/numbering policies.
- [ ] Offline/online integration tests.

## Phase 10 — Login, users, and permissions
- [x] Django session-only authentication, current-session logout, password change, and administrator session revocation (CI runs #327 and #344).
- [ ] User invitations, activation, password reset, MFA, and lockout.
- [ ] Roles and permission catalog.
- [ ] Company, branch, and warehouse access scopes.
- [ ] API authorization on every protected operation.
- [ ] Audit actor attribution and security tests.
- [ ] Remove development-only access restrictions only after security verification.

## Phase 11 — Final testing and release preparation
- [ ] Full regression and acceptance suite across all modules.
- [ ] Tenant-isolation, authorization, concurrency, and offline recovery tests.
- [ ] SQL Server migration/upgrade and backup/restore rehearsal.
- [ ] Performance and operational monitoring baseline.
- [ ] Production configuration, secrets, TLS, and deployment automation.
- [ ] Pilot deployment, handover documentation, and release sign-off.

## Engineering foundation — verified
- [x] React + TypeScript + Vite frontend scaffold.
- [x] ASP.NET Core API scaffold and health endpoints.
- [x] GitHub Actions frontend typecheck/build and backend restore/build.
- [x] Successful CI run #6 on 2026-12-21 (frontend and backend jobs passed).
- [x] Automated SQL Server migration and company-structure API smoke tests (CI run #20).
- [ ] Catalog API integration tests and final SQL Server validation (CI run #31 in progress).

## Current verified status
- [x] Initial requirements, architecture, decisions, and logical ERD are committed.
- [x] Initial SQL Server migration contains Companies, Branches, and Warehouses with company-scoped keys and foreign keys.
- [x] Phase 1 API endpoints and Arabic RTL management UI are committed.
- [x] CI run #10 (2026-12-21) passed backend restore/build and frontend typecheck/production build.
- [x] Latest frontend proxy configuration passed TypeScript typecheck in run #13; its full build and backend job were still running at last check.
- [x] SQL migration 001, tenant constraints, and company/branch/warehouse CRUD API smoke tests passed in CI run #20.
- [x] Catalog migration 002, catalog API, and frontend catalog screens have been committed.
- [x] Catalog migration 002, catalog CRUD/API integration suite, company isolation, barcode uniqueness/primary rules, product/unit updates, and frontend build all passed in CI run #45.
- [ ] No production deployment has been completed.

**Security boundary:** Until phase 10 is completed and verified, the application is development/test only and must not be exposed as an unauthenticated production service.
