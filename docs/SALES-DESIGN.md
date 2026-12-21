# AHT POS — Sales, POS, Collections, and Returns Design

**Status:** Phase 5 design baseline. Existing Customers, SalesInvoices, SalesInvoiceLines, Payments, and PaymentMethods tables are extended rather than replaced. New return tables and invoice snapshots are added by migration 005.

## 1. Customer master
Extend Customers with Address, TaxRegistrationNo, Notes, and optional CreditLimit. Support walk-in sales with a null CustomerId; customer-linked invoices are tenant-scoped. Customer balances are derived from posted invoices, returns, receipts, and refunds.

## 2. Sales invoices
- SalesInvoices remain branch/warehouse scoped and gain a company-scoped IdempotencyKey, Notes, and customer-name snapshot.
- SalesInvoiceLines gain UnitId, ConversionToBaseSnapshot, BaseQuantity, TaxProfileId, TaxRateSnapshot, TaxInclusiveSnapshot, LineNet, LineTotal, COGSUnitCostSnapshot, and COGSAmount.
- Price, discount, and tax behavior are snapshotted on the line.
- Quantities convert to base units using active product-specific units and base precision.
- Posting is atomic: validate available stock, lock stock balances, snapshot current weighted-average cost as COGS, decrement stock, insert immutable movements, and set invoice status posted.
- Sales invoice movements use MovementType=2 and SourceDocumentType=7.
- Posted invoices are immutable; corrections use sales returns or explicit reversal workflows.

## 3. Payments and collections
- Existing Payments supports Direction=1 customer receipt and Direction=2 refund.
- A payment can be linked to one invoice or left unallocated.
- Partial receipts are supported; linked receipts cannot exceed invoice outstanding, and all receipts/refunds are checked against customer-wide outstanding.
- Payments are immutable and idempotent; duplicate idempotency keys are rejected.
- Customer statement: invoices debit, returns credit, receipts credit, refunds debit.
- Cash/bank general-ledger postings are deferred to phase 7.

## 4. Sales returns
- SalesReturns and SalesReturnLines record the original invoice and optional source invoice line, returned product/unit/quantity, original COGS snapshot, tax snapshot, customer credit, and idempotency.
- Returned quantity cannot exceed the remaining quantity on the original invoice line.
- Posting restores stock using the original invoice line COGS snapshot and updates the warehouse weighted-average balance atomically.
- Sales return movements use MovementType=1 and SourceDocumentType=8.
- A refund is a separate Payment with Direction=2; a return may instead remain as customer credit.

## 5. POS and transaction integrity
- POS screen supports barcode/SKU lookup, quantity, discount, tax, customer (optional), payment, and invoice posting.
- Sale posting and payment posting are separate atomic operations so unpaid/part-paid invoices remain valid receivables.
- No negative stock; concurrent sales cannot oversell a warehouse.
- Idempotency prevents duplicate invoice and payment creation on retry.
- Branch/warehouse/company scope is enforced in every query and composite foreign key.

## 6. Required integration tests
- Customer CRUD, walk-in invoice, and tenant isolation.
- Tax inclusive/exclusive sales totals and line snapshots.
- Barcode lookup and product unit conversions.
- Sale posting decreases stock and snapshots COGS.
- Insufficient stock rollback and concurrent oversell prevention.
- Partial receipts, unallocated receipts, over-receipt rejection, refunds.
- Return quantity limits, stock restoration at original COGS, and customer credit.
- Customer statement running balance.
