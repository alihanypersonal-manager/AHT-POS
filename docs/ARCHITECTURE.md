# AHT POS — Initial Architecture

**Status:** Proposed baseline; validate through a technical proof of concept before production use.

## 1. System context

The system consists of:
- A browser-based Progressive Web App (PWA) used by cashiers and managers.
- An ASP.NET Core Web API for authentication, business rules, posting, and synchronization.
- Microsoft SQL Server as the authoritative central database.
- Browser-local durable storage for offline workflows.
- Optional device adapters for receipt printers, barcode scanners, cash drawers, kitchen printers, and scales.

The AHT POS repository remains separate from the AHT ERP repository. Future integration should use versioned APIs and explicit data contracts rather than sharing application tables.

## 2. Logical components

### Frontend
- React / Next.js with TypeScript.
- Arabic RTL-ready component system.
- PWA manifest and Service Worker for application-shell caching.
- IndexedDB for local catalog/cache data and pending operations.
- Outbox processor with retry and status tracking.

### Backend
- ASP.NET Core Web API using C#.
- Authentication and authorization.
- Company / branch / warehouse context resolution.
- Sales, purchasing, inventory, accounting, restaurant, and reporting services.
- Synchronization endpoints with idempotency enforcement.
- Audit logging.

### Data
- SQL Server is the source of truth for accepted central transactions.
- Database constraints and transactions protect critical invariants.
- Tenant ownership is explicit in business records.
- Schema migrations are versioned and repeatable.

## 3. Offline synchronization pattern

1. The client creates an operation with a UUID and records it in IndexedDB.
2. The operation is added to a durable outbox before the UI marks it as queued.
3. When online, the client submits operations with their IDs and required context.
4. The API checks the idempotency key and processes each operation in a database transaction.
5. The API returns accepted, already-processed, rejected, or conflict status.
6. The client updates the local operation state without deleting unresolved records.

The server must validate prices, permissions, company/branch scope, tax rules, and inventory policy. Client-calculated totals are not trusted as authoritative.

### Conflict policy principles
- Duplicate retries return the original result and do not post twice.
- Payments and posted financial documents are never merged silently.
- Stock conflicts follow an explicit policy (reject, allow negative stock by configuration, or require manager resolution).
- Document IDs are globally unique; human-readable numbering is assigned according to server-side company/branch rules.
- Every conflict is traceable and resolvable by an authorized role.

Offline sales from multiple disconnected devices cannot guarantee a single globally current stock balance. The product must communicate this limitation and apply a selected stock policy.

## 4. Accounting and inventory integrity

- Posting a business document and its related ledger/stock effects occurs atomically.
- Every journal entry must balance: total debit equals total credit.
- Posted documents are immutable; corrections use reversal or adjustment documents.
- Inventory movements are append-only business events; balances are derived or maintained transactionally.
- Costing method must be selected and documented before implementing COGS.

## 5. Multi-tenancy and security

- Every tenant-owned entity carries CompanyId.
- Branch and warehouse access is checked server-side.
- Database queries must be scoped to the authenticated tenant context.
- Never trust CompanyId supplied only by the browser.
- Sensitive actions are recorded in an audit log.
- Secrets are stored outside source control.
- Backup encryption, retention, and restore tests are required.

## 6. Deployment direction

Initial target: an on-premises/company server hosting the API and SQL Server, with clients accessing the web app over the company network. Remote access and cloud hosting are separate deployment decisions. Production topology, TLS, firewall rules, backup destination, monitoring, and disaster recovery must be specified before deployment.

## 7. Key architecture decisions still open

- Exact .NET and frontend framework versions.
- Authentication strategy and identity lifecycle.
- SQL Server edition/version and licensing.
- Inventory costing method (e.g., weighted average or FIFO).
- Negative-stock policy and offline limits.
- Receipt numbering rules across branches and offline devices.
- Device integration approach per supported browser/OS.
- Subscription validation and offline grace period.
- Hosting topology and remote access requirements.
