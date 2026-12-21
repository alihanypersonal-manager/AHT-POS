# Architecture & Product Decisions

**Document:** DECISIONS  
**Baseline:** 0.1 (provisional engineering baseline)  
**Status:** Approved as implementation defaults; business-specific overrides remain configurable.

This document resolves the initial design questions sufficiently to begin implementation. These are defaults, not claims that every deployment has identical legal or operational requirements.

## 1. Runtime and deployment
- Backend: ASP.NET Core Web API on a supported .NET LTS release selected when the scaffold is created.
- Database: Microsoft SQL Server. Target SQL Server 2022 initially; verify the customer's installed edition/version before deployment.
- Initial deployment: one company-controlled server, with browser/PWA clients on the local network.
- Client: React + TypeScript PWA, Arabic RTL first, with English-ready localization.
- Offline-first behavior: IndexedDB local queue; server remains authoritative after synchronization.

## 2. Tenant and branch isolation
- Every business record is scoped by CompanyId; branch-owned records also carry BranchId.
- Composite unique keys and foreign keys include CompanyId wherever practical to prevent cross-company references.
- Authorization is enforced by the API and database access patterns, never only by hiding UI controls.
- A user may belong to more than one company in a later release; the first release still requires an explicit active company context.

## 3. Inventory and costing
- Initial costing method: moving weighted average per product and warehouse.
- FIFO is deferred until a customer requirement justifies the added complexity.
- Negative stock is disabled by default. Any override must be an explicit company/branch policy and must be audited.
- Stock is changed only through immutable stock movements; balances are derived/maintained transactionally.
- Transfers use paired issue/receipt movements and must not create stock.

## 4. Sales, numbering, and offline operations
- Every document has a globally unique GUID identifier generated on the client or server.
- Server-issued human-readable numbers are authoritative and unique within company, branch, document type, and fiscal period.
- Offline receipts may show a device-scoped temporary reference; it must be reconciled to a server number after sync.
- Sync requests carry an idempotency key. Replaying the same operation must not create duplicate invoices or payments.
- A successful local save is not represented as a centrally synchronized transaction until the server acknowledges it.

## 5. Tax and money
- Monetary values use decimal(19,4) in the database; display precision is configured per currency.
- Tax profiles define rate and whether prices are tax-inclusive or tax-exclusive.
- Tax calculation and rounding policy must be consistent across invoice lines and totals; the first implementation uses decimal arithmetic and rounds posted tax amounts to 2 decimal places for EGP, with the unrounded calculation retained only where needed for audit.
- Tax rates are configuration data, not hard-coded assumptions. E-invoice/e-receipt compliance is a separate integration and certification workstream.

## 6. Parties, users, and time
- Customers and suppliers are separate first-release entities to keep workflows simple. A later shared Party abstraction may be introduced without changing document history.
- Authentication starts with ASP.NET Core Identity; external OIDC/SSO is deferred.
- Persist timestamps in UTC; store the company's time-zone identifier for display and business-date calculations.
- Audit records identify actor, company, device, action, entity, and timestamp.

## 7. Accounting controls
- Posted journal entries must balance by company and currency.
- Posted documents are immutable; corrections use reversal/credit/debit documents rather than editing posted history.
- Posting of invoice, payment, stock movement, and accounting effects occurs in a single database transaction.
- Fiscal periods can be closed; posting into a closed period is rejected unless a separately authorized reopening workflow is implemented.

## 8. Decisions still requiring customer validation
- SQL Server edition and server sizing for each deployment.
- Final VAT rounding/legal requirements and e-invoice integration scope.
- Whether restaurants require recipe-level batch costing in the first release.
- Data retention, backup schedule, recovery-point objective, and recovery-time objective.
- Whether any customer requires FIFO or controlled negative stock.
