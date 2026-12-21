# AHT POS — Purchasing, Suppliers, and Returns Design

**Status:** Implemented and validated by SQL Server/API integration CI run #109; additional supplier/warehouse and invoice-payment/return serialization checks passed in run #113; supplier-wide overpayment prevention and draft master-data protections passed in run #123. Production rollout still requires phase 10 security and real-world UAT. The existing Suppliers and PaymentMethods tables from migration 001 are reused; purchasing documents, payments, and returns are added by migration 004.

## 1. Supplier master
Extend Suppliers with optional Email, Address, TaxRegistrationNo, and Notes. Keep Code unique per company. Deactivation is blocked while the supplier has posted invoices, unapplied/posted payments, or draft documents requiring cleanup.

Supplier balances are derived from posted transactions rather than stored as a mutable balance:
- Payables increase by posted purchase invoices.
- Payables decrease by posted purchase returns and supplier payments.
- The supplier statement is the ordered ledger of these entries.

## 2. Purchase invoices
Header fields: CompanyId, BranchId, WarehouseId, SupplierId, DocumentNo, SupplierInvoiceNo, BusinessDate, DueDate, Status, Subtotal, DiscountTotal, TaxTotal, GrandTotal, Notes, IdempotencyKey, timestamps, and RowVersion.

Line fields: ProductId, UnitId, Quantity, ConversionToBaseSnapshot, BaseQuantity, UnitCost per entered unit, DiscountAmount, TaxProfileId, TaxRateSnapshot, TaxInclusiveSnapshot, TaxAmount, LineNet, and description snapshot.

Rules:
- Only active inventory-tracked products and active product-specific units are accepted.
- Quantities convert to base units using the ProductUnits conversion snapshot and base unit precision.
- Tax rate and inclusive/exclusive behavior are snapshotted on the line so later tax-profile edits do not rewrite history.
- Draft documents are editable; posted invoices are immutable.
- Posting receives stock and updates the warehouse weighted-average cost in the same transaction as invoice status and movement insertion.
- Purchase invoice stock movements use MovementType=1 and SourceDocumentType=5.
- Posting is idempotent; a repeated request cannot create a second stock movement.

## 3. Supplier payments
Supplier payment headers record CompanyId, SupplierId, optional PurchaseInvoiceId, PaymentMethodId, PaymentDate, Amount, Reference, Notes, Status, IdempotencyKey, and timestamps.

- Support partial payments and payments not yet allocated to a specific invoice.
- A payment cannot exceed the supplier's currently outstanding payable when it is linked to an invoice.
- Payment methods are company-scoped and must be active.
- Payment records are immutable after posting; corrections use a reversal/void workflow.
- Cash/bank general-ledger postings are deferred to phase 7; phase 4 maintains the supplier subledger and payment method reference.

## 4. Purchase returns
Return headers identify supplier, source invoice (optional), branch, warehouse, document number, business date, status, and idempotency key. Lines record product, unit, quantity, conversion snapshot, base quantity, supplier credit unit price, and tax snapshots.

- A return linked to a purchase invoice cannot exceed the remaining unreturned quantity on that invoice line.
- Return posting decreases stock using the current warehouse weighted-average cost, not the supplier credit price.
- Supplier payable is reduced by the credit-note value calculated from the return line's supplier price and tax snapshot.
- Return movements use MovementType=2 and SourceDocumentType=6.
- Return posting and stock movement insertion are atomic and idempotent.

## 5. Transaction and integrity rules
- All purchasing rows are tenant-scoped and branch/warehouse relationships use composite company foreign keys.
- Posting uses a serializable SQL transaction, locks supplier/invoice/balance rows, validates remaining quantities and available stock, inserts immutable movements, updates StockBalances, and marks the document posted together.
- Duplicate document numbers and idempotency keys are rejected within their company scope.
- A posted invoice/return/payment is not edited or deleted.
- Supplier balance is calculated as posted invoices minus posted returns and posted payments, with an auditable statement.

## 6. Planned APIs
- `/api/companies/{companyId}/suppliers` — supplier CRUD and activity.
- `/api/companies/{companyId}/branches/{branchId}/purchase-invoices` — draft invoices, lines, post/cancel.
- `/api/companies/{companyId}/supplier-payments` — payments, allocation, supplier statement.
- `/api/companies/{companyId}/branches/{branchId}/purchase-returns` — return drafts, lines, post/cancel.
- `/api/companies/{companyId}/suppliers/{supplierId}/statement` — supplier subledger statement.

All endpoints remain Development-only until authentication and authorization are implemented in phase 10.

## 7. Required integration tests
- Supplier CRUD and tenant isolation.
- Purchase invoice draft lifecycle and duplicate document/idempotency rejection.
- Receipt quantities and weighted-average cost are updated atomically.
- Tax inclusive/exclusive calculations and line snapshots.
- Partial and unallocated supplier payments; outstanding balance cannot be overpaid.
- Return quantity cannot exceed the unreturned invoice quantity.
- Return reduces stock at current average cost and credits supplier at return price.
- Posting rollback, concurrent postings, and retry idempotency.
- Supplier statement agrees with invoice, return, and payment ledger entries.
