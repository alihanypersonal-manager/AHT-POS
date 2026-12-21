# Architecture & Product Decisions

**Document:** DECISIONS  
**Baseline:** 0.2  
**Status:** Approved implementation defaults; customer-specific requirements remain configurable.

## 1. Runtime and deployment
- Backend: ASP.NET Core Web API on .NET 10.
- Database: Microsoft SQL Server; target SQL Server 2022+ initially.
- Client: React + TypeScript PWA, Arabic RTL first.
- Offline-first behavior: IndexedDB local queue; server is authoritative after synchronization.
- SQL migrations are explicit deployment artifacts; the API must never execute schema migrations automatically at startup.

## 2. Delivery order and identity deferral
- Implement business modules in the user-approved sequence: (1) companies/branches/warehouses, (2) products/catalog, (3) inventory, (4) purchasing, (5) sales/POS, (6) restaurant operations, (7) accounting/treasury/tax, (8) reporting, (9) offline/sync, (10) authentication/users/permissions, (11) final testing/release.
- Authentication, user management, roles, and permissions are deliberately postponed until phase 10.
- CompanyId and BranchId ownership keys, composite foreign keys, and tenant-scoped unique constraints must be used from the first business table onward.
- Before phase 10 is complete, any unauthenticated business API/UI is strictly for isolated development and test environments only. Do not expose it to the public internet or use it for real customer data.
- Phase 10 must add server-side authentication and authorization; hiding controls in the frontend is never a security boundary.

## 3. Tenant and branch isolation
- Every tenant-owned business record is scoped by CompanyId; branch-owned records also carry BranchId.
- Composite unique keys and foreign keys include CompanyId wherever practical to prevent cross-company references.
- Active company context must be explicit in every business workflow.
- A user may belong to multiple companies in a later release.

## 4. Inventory and costing
- Initial costing method: moving weighted average per product and warehouse.
- FIFO is deferred unless customer requirements justify it.
- Negative stock is disabled by default.
- Stock changes only through immutable stock movements; balances are updated transactionally.
- Transfers use paired issue/receipt movements and must not create stock.

## 5. Sales, numbering, and offline operations
- Every document has a globally unique GUID identifier.
- Server-issued human-readable numbers are authoritative and unique within company, branch, document type, and fiscal period.
- Offline receipts may show a device-scoped temporary reference reconciled after sync.
- Sync requests carry an idempotency key; replay must not duplicate business documents or payments.
- Local saves are not represented as centrally synchronized until acknowledged by the server.

## 6. Tax and money
- Monetary values use decimal(19,4); never use floating point for money.
- Tax profiles define rate and inclusive/exclusive behavior.
- Tax configuration is data, not hard-coded assumptions.
- E-invoice/e-receipt compliance is a separate integration and certification workstream.

## 7. Parties, users, and time
- Customers and suppliers remain separate first-release entities.
- Authentication implementation is deferred to phase 10; when implemented, use ASP.NET Core Identity unless a validated requirement changes this.
- Persist timestamps in UTC; store company time-zone identifier.
- Audit records identify actor, company, device, action, entity, and timestamp when identity becomes available.

## 8. Accounting controls
- Posted journal entries must balance by company and currency.
- Posted documents are immutable; corrections use reversal/credit/debit documents.
- Document, stock, payment, and accounting effects commit in one database transaction.
- Closed fiscal periods reject posting.

## 9. Decisions requiring customer validation
- SQL Server edition and server sizing.
- VAT rounding/legal requirements and e-invoice integration scope.
- Restaurant recipe/batch costing scope.
- Data retention, backup schedule, RPO, and RTO.
- Whether FIFO or controlled negative stock is required.


## 10. Product catalog rules
- Category codes and unit codes are unique within a company; category parents must belong to the same company and category trees must remain acyclic.
- Categories with active child categories or active products cannot be deactivated until those dependencies are moved or deactivated.
- Unit decimal precision is configurable from 0 to 4 places.
- Every product has one immutable base unit after creation; changing the base unit later is blocked to avoid silently changing the meaning of existing quantities.
- Product-specific alternate units use ConversionToBase (number of base units per one alternate unit), stored as decimal(19,6); conversion factors must be positive.
- Product SKU and barcode values are unique within a company. Each product may have multiple barcodes but at most one primary barcode.
- Product type values: 1 = inventory item, 2 = service, 3 = non-inventory item. TrackInventory remains an explicit flag and must be configured consistently with the product type.
- Product and catalog records are deactivated rather than hard-deleted; a unit used by an active product cannot be deactivated.


## 11. Inventory operation defaults
- Inventory quantities are stored in the product base unit; each document line snapshots the selected ProductUnits conversion factor.
- Stock receipts, issues, transfers, and count adjustments create immutable StockMovements and update StockBalances in one SQL transaction.
- Moving weighted-average cost is maintained per product and warehouse; issues and transfers out use the source warehouse's current average cost.
- Negative stock remains disabled by default; a post operation that would overspend a warehouse balance must fail without partial writes.
- A submitted stock count temporarily locks postings to its warehouse until approval or cancellation, preventing movement drift between the count snapshot and adjustment.
- Count variances are valued at the warehouse's current weighted-average cost; a positive variance in a zero-cost warehouse starts with zero cost.
- Posted stock documents and movements cannot be edited or deleted; use reversal or adjustment documents.


## 12. Inventory movement identifiers
- StockMovement MovementType: 1 = receipt, 2 = issue, 3 = transfer-out, 4 = transfer-in, 5 = count increase, 6 = count decrease.
- StockMovement SourceDocumentType: 1 = stock receipt, 2 = stock issue, 3 = warehouse transfer, 4 = stock count, 5 = purchase invoice, 6 = purchase return, 7 = sales invoice, 8 = sales return.
- StockBalances is a per-company, per-warehouse, per-product projection. Every balance change must be accompanied by one or more immutable StockMovements in the same transaction.
