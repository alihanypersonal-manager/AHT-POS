# AHT POS — Delivery Roadmap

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
- [ ] Verify API smoke suite for company/branch/warehouse CRUD, tenant boundary, and cascading deactivation (script added; CI run #20 pending).
- [ ] Confirm SQL migration and tenant-integrity smoke tests pass in CI (validator harness added; latest run #15 pending).

## Phase 2 — Products, categories, units, and barcodes
- [ ] Category hierarchy and lifecycle.
- [ ] Units and decimal precision.
- [ ] Product catalog, SKU uniqueness, and active state.
- [ ] Multiple barcodes with company-scoped uniqueness.
- [ ] Product management screens and API validation.
- [ ] Automated catalog tests.

## Phase 3 — Inventory and stock operations
- [ ] Stock receipt and issue documents.
- [ ] Warehouse-to-warehouse transfers with paired movements.
- [ ] Stock counts, variances, and adjustment approval.
- [ ] Moving weighted-average costing.
- [ ] Negative-stock prevention and concurrency-safe balances.
- [ ] Inventory screens, reports, and automated transaction tests.

## Phase 4 — Purchasing, suppliers, and returns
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
- [ ] ASP.NET Core Identity and secure session lifecycle.
- [ ] User invitations, activation, password reset, and lockout.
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
- [ ] Automated application tests, code analysis, and SQL Server runtime validation.

## Current verified status
- [x] Initial requirements, architecture, decisions, and logical ERD are committed.
- [x] Initial SQL Server migration contains Companies, Branches, and Warehouses with company-scoped keys and foreign keys.
- [x] Phase 1 API endpoints and Arabic RTL management UI are committed.
- [x] CI run #10 (2026-12-21) passed backend restore/build and frontend typecheck/production build.
- [x] Latest frontend proxy configuration passed TypeScript typecheck in run #13; its full build and backend job were still running at last check.
- [x] SQL migration and database tenant-constraint smoke tests passed in CI run #18.
- [ ] API CRUD smoke suite was added to CI run #20; final result pending.
- [ ] SQL migration has not yet passed the new SQL Server CI validator; latest run #15 is pending after fixing a vulnerable transitive package warning in the validator.
- [ ] No application-level workflow tests or production deployment have been completed.

**Security boundary:** Until phase 10 is completed and verified, the application is development/test only and must not be exposed as an unauthenticated production service.
