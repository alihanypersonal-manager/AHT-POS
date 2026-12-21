# AHT POS — Delivery Roadmap

**Progress rule:** A task is complete only when its output exists and has been verified. Documentation does not count as implemented application functionality.

## Phase 0 — Product and technical baseline
- [x] Confirm target audience: retail and restaurants.
- [x] Confirm hybrid offline/online operation.
- [x] Confirm POS foundation with ERP expansion path.
- [x] Record initial technology direction.
- [x] Create initial requirements baseline.
- [x] Record initial architecture and database domains.
- [x] Record provisional architecture decisions and implementation defaults (docs/DECISIONS.md).
- [x] Produce detailed logical ERD baseline (docs/ERD.md).
- [x] Resolve first-release defaults for costing, offline numbering, tenant isolation, and accounting controls.
- [x] Draft initial physical SQL Server core schema migration (database/migrations/001_initial_core.sql).
- [ ] Validate schema by executing migration on SQL Server and reviewing generated constraints/indexes.
- [ ] Complete physical data dictionary and customer-specific design review.

## Phase 1 — Repository and engineering foundation
- [x] Initialize repository documentation.
- [x] Create frontend application scaffold (React + TypeScript + Vite; build verified by CI).
- [x] Create ASP.NET Core API host scaffold (backend/AhtPos.Api).
- [x] Add liveness and SQL Server readiness endpoints.
- [x] Add non-secret configuration template and local setup guide.
- [x] Add repository ignore rules for local secrets/build output.
- [ ] Configure shared local development environment.
- [ ] Add environment-specific secret handling and deployment configuration.
- [x] Add GitHub Actions workflow for frontend typecheck/build and backend restore/build.
- [ ] Obtain a successful CI run for both jobs (frontend job passed; backend restore previously failed on vulnerable transitive dependencies; patched package versions and rerun pending).
- [ ] Add automated unit/integration tests.
- [ ] Add code formatting and static analysis.

## Phase 2 — Identity and company structure
- [ ] Authentication and session lifecycle.
- [ ] Companies and branches.
- [ ] Roles, permissions, and branch access.
- [ ] Tenant isolation tests and audit baseline.

## Phase 3 — Catalog and inventory
- [ ] Products, categories, units, and barcodes.
- [ ] Warehouses and stock movements.
- [ ] Stock balances and adjustments.
- [ ] Transfers and stock counts.
- [ ] Costing policy and valuation tests.

## Phase 4 — Sales and checkout
- [ ] POS screen and barcode workflow.
- [ ] Discounts and tax configuration.
- [ ] Cash, card, and mixed payments.
- [ ] Receipt output and device compatibility.
- [ ] Returns, voids, and refunds.
- [ ] Cash shifts and reconciliation.

## Phase 5 — Offline operation and synchronization
- [ ] IndexedDB persistence and outbox.
- [ ] Operation IDs and idempotency API.
- [ ] Retry, rejection, and conflict handling.
- [ ] Multi-device offline policy.
- [ ] Synchronization integration tests.

## Phase 6 — Purchasing and accounting
- [ ] Customers and suppliers.
- [ ] Purchase invoices and returns.
- [ ] Payments and collections.
- [ ] Chart of accounts and fiscal periods.
- [ ] Balanced posting rules.
- [ ] Reversals and closed-period protection.

## Phase 7 — Restaurant operations
- [ ] Tables and order types.
- [ ] Kitchen tickets and status flow.
- [ ] Recipes and ingredient consumption.
- [ ] Kitchen printer / display integration.

## Phase 8 — Reporting and operations
- [ ] Sales and cashier reports.
- [ ] Inventory and purchasing reports.
- [ ] Accounting and cash reports.
- [ ] Audit review and operational monitoring.
- [ ] Backup and restore test.

## Phase 9 — Subscription, release, and deployment
- [ ] Plans and feature entitlements.
- [ ] License activation and offline policy.
- [ ] Security and acceptance test suite.
- [ ] Server deployment automation.
- [ ] Pilot installation and first test release.

## Current verified status
- [x] Repository documentation and detailed logical ERD are committed to main.
- [x] Architecture decisions baseline committed (provisional; customer-specific items remain open).
- [x] Initial SQL Server core schema migration committed; includes company/branch, catalog, sales, payments, stock, accounting, sync, and audit tables.
- [ ] Migration has not yet been executed against a live SQL Server; runtime validation remains outstanding.
- [x] Initial frontend and backend source scaffolds are committed.
- [ ] Latest CI rerun after dependency security updates is queued; frontend build/typecheck passed in the previous corrected run, backend restore failed due to vulnerable transitive package versions.
- [ ] SQL migration has not yet been executed against SQL Server.
- [ ] Automated tests, CI/CD, and server deployment are not complete.

## Verified status at initialization
- Repository exists and was confirmed accessible.
- Repository was empty before this documentation initialization.
- No application code, automated tests, CI/CD, or server deployment are complete.
