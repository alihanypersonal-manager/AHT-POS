# AHT POS — Inventory Operations Design

**Status:** Implemented and validated in SQL Server/API integration CI run #85. Production rollout still requires security, operational, and real-world UAT review.

## 1. Scope

- Stock receipts and issues.
- Warehouse-to-warehouse transfers within one company, including cross-branch transfers.
- Physical stock counts, variance review, and approval.
- Moving weighted-average valuation per product and warehouse.
- Negative stock disabled by default.
- Immutable stock movement history and transactional balance projection.

## 2. Existing core tables

Migration 001 already defines:
- `pos.StockMovements`: signed quantity delta, movement type, unit cost, source document, occurrence time, and company-scoped idempotency key.
- `pos.StockBalances`: quantity on hand and average unit cost keyed by company, warehouse, and product.
- Composite foreign keys that ensure warehouse/branch/company ownership.
Migration 002 defines product-specific unit conversions used to translate transaction quantities into the product base unit.

Phase 3 should extend these structures; it must not bypass them or write balances without a corresponding movement.

## 3. Document model

### Stock receipts and issues
Use a common stock document header with:
- CompanyId, BranchId, WarehouseId, DocumentNo, DocumentType, Status.
- BusinessDate, OccurredAtUtc, Notes, IdempotencyKey, CreatedAtUtc, PostedAtUtc.
- Draft documents may be edited; posted documents are immutable.

Document lines contain:
- ProductId, transaction UnitId, entered Quantity.
- ConversionToBaseSnapshot and BaseQuantity.
- UnitCostPerTransactionUnit for receipts; issue cost is derived from current warehouse average cost.
- LineNumber and optional description snapshot.

Document types: 1 = receipt, 2 = issue. Status: 0 = draft, 1 = posted, 2 = void/cancelled before posting.

### Warehouse transfers
Transfer header records source and destination branch/warehouse, document number, status, idempotency key, and timestamps. Each line records product, unit, quantity, conversion snapshot, and base quantity.

Posting creates two immutable stock movements per line:
- Transfer-out from the source warehouse at source weighted-average cost.
- Transfer-in to the destination warehouse at the same transferred unit cost.
The transfer cannot create or destroy stock and source/destination must be different active warehouses owned by the same company.

### Stock counts
A count header identifies company, branch, warehouse, number, status, snapshot/submission/approval timestamps, and idempotency key. Lines record product, system quantity snapshot, counted quantity, variance, and average-cost snapshot.

To keep the first release deterministic, submitting a count temporarily blocks new stock postings to that warehouse until the count is approved or cancelled. Draft counts do not block operations. Approval creates adjustment movements for non-zero variances and releases the warehouse lock.

Count adjustment valuation uses the warehouse's current weighted-average unit cost; positive variances in a warehouse with no existing cost start at zero until a valued receipt establishes cost.

## 4. Costing and transaction rules

- All quantities use decimal(19,4); unit conversion factors use decimal(19,6); monetary costs use decimal(19,4).
- Convert entered quantity to base quantity using the active ProductUnits conversion snapshot and the base unit's configured decimal precision.
- Moving weighted average on receipt:
  `new average = (old quantity × old average + received base quantity × receipt cost per base unit) / new quantity`.
- Issue uses current average cost and must reject a quantity greater than available stock.
- Transfer-out uses source average cost; transfer-in updates destination weighted average using that same cost.
- When balance reaches zero, reset its average unit cost to zero.
- Every post operation runs in one SQL transaction. Lock balance rows with update/serializable semantics, validate available stock, insert immutable movements, update balances, and mark the source document posted together.
- A unique idempotency key must prevent duplicate document posting or duplicate movement creation.
- Posted documents and movements are never edited or deleted; corrections use reversal/adjustment documents.
- Products with TrackInventory = false cannot be used in stock documents.

## 5. Planned development API

- `/api/companies/{companyId}/branches/{branchId}/warehouses/{warehouseId}/stock-documents`
  - Create/list drafts, add/update lines, post, and cancel drafts.
- `/api/companies/{companyId}/stock-transfers`
  - Create/list drafts, add/update lines, post, and cancel drafts.
- `/api/companies/{companyId}/branches/{branchId}/warehouses/{warehouseId}/stock-counts`
  - Create count, add products, submit, approve, or cancel.
- `/api/companies/{companyId}/branches/{branchId}/warehouses/{warehouseId}/stock-balances`
  - Read balances with product/SKU filters.
- `/api/companies/{companyId}/branches/{branchId}/warehouses/{warehouseId}/stock-movements`
  - Read immutable movement history.

All routes remain Development-only until authentication and authorization are implemented in phase 10.

## 6. Required integration tests

- Receipt creates a movement and updates quantity and weighted average.
- Partial issue uses weighted average; issue above available quantity is rejected without partial writes.
- Transfer creates paired equal-and-opposite movements and preserves total company stock.
- Cross-company warehouse/product references are rejected.
- Duplicate idempotency key cannot double-post.
- A submitted stock count blocks postings to that warehouse; approval posts variance once and unlocks it.
- Draft/posted lifecycle and rollback behavior are verified.
- Concurrent issues cannot overspend stock.
- Unit conversion and base-unit precision are applied consistently.
