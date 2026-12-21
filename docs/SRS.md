# AHT POS — Software Requirements Specification

**Status:** Initial baseline — subject to validation  
**Product:** AHT POS  
**Audience:** Retail shops, supermarkets, restaurants, and cafes  
**Operating mode:** Hybrid offline/online  
**Product scope:** POS foundation designed to expand into ERP

## 1. Product goals

1. Provide fast and reliable checkout for retail and food-service businesses.
2. Continue essential checkout operations during temporary internet outages.
3. Synchronize accepted local operations safely when connectivity returns.
4. Support multiple companies, branches, warehouses, users, and permission sets.
5. Keep retail and restaurant workflows in one configurable product.
6. Establish accounting and inventory foundations that can later support broader ERP modules.

## 2. User roles

Initial role candidates:
- Owner / company administrator
- Branch manager
- Cashier
- Inventory operator
- Purchasing operator
- Accountant
- Restaurant waiter
- Kitchen operator
- Auditor / read-only user

Final permissions must be configurable and enforced by the API, not only hidden in the UI.

## 3. Functional scope

### 3.1 POS and sales
- Product lookup by name, SKU, and barcode.
- Cart editing, quantities, discounts, and configurable taxes.
- Cash, card, and mixed tender support.
- Receipt generation and reprinting subject to permissions.
- Returns, voids, and refunds through controlled reversal workflows.
- Cashier shifts, opening balances, cash movements, and closing reconciliation.

### 3.2 Products and inventory
- Products, categories, units, variants, and multiple barcodes.
- Warehouses and branch-level stock.
- Receipts, issues, transfers, adjustments, and stock counts.
- Inventory movement history and configurable costing policy.
- Low-stock alerts and stock availability checks.

### 3.3 Purchasing and counterparties
- Suppliers and customers.
- Purchase invoices and purchase returns.
- Supplier payments and customer collections.
- Outstanding balances and account statements.

### 3.4 Restaurant workflows
- Tables and table status.
- Dine-in, takeaway, and delivery order types.
- Order routing to kitchen display or kitchen printer.
- Recipe / bill-of-material definition and ingredient consumption.
- Kitchen ticket status and controlled order changes.

### 3.5 Accounting and cash
- Configurable chart of accounts.
- Journal entries and balanced debit/credit validation.
- Posting rules for sales, returns, purchases, payments, and inventory cost.
- Cash registers, shifts, and treasury transactions.
- Closed-period protection and reversal entries.

### 3.6 Administration and reporting
- Companies, branches, warehouses, devices, users, roles, and permissions.
- Sales, returns, inventory, purchasing, cash, and profitability reports.
- Audit trail for sensitive actions.
- Backup and restore procedures.

### 3.7 Subscription and licensing
- Subscription plans and feature entitlements.
- License status and expiry handling.
- Graceful handling of connectivity loss for license validation; exact policy to be specified before implementation.

## 4. Offline and synchronization requirements

- Each client-generated operation must have a globally unique operation ID.
- Operations must be persisted locally before being reported as safely queued.
- A durable outbox must retain pending operations across reloads and restarts.
- Server processing must be idempotent so retries do not create duplicate invoices or payments.
- The client must distinguish pending, synchronized, rejected, and conflict states.
- Local data must not be silently discarded when synchronization fails.
- Conflicts involving stock, payments, shifts, or document numbering must follow explicit server-side rules.
- The system must not promise globally accurate real-time stock availability across disconnected devices. Offline stock policy must be configurable and visible.

## 5. Non-functional requirements

- Tenant isolation by company, with branch and warehouse scope where applicable.
- Authorization enforced on every protected API operation.
- Transactional integrity for posting documents and their financial/inventory effects.
- Auditability for posting, reversal, permissions, and configuration changes.
- Responsive touch-friendly interface and Arabic RTL support.
- Secure authentication, protected secrets, encrypted transport, and controlled backups.
- Automated tests for accounting, inventory, synchronization, permissions, and tenant isolation.
- Performance targets and supported device/browser matrix to be set after baseline measurement.

## 6. Egypt localization

- EGP as a supported currency and configurable currency precision.
- Tax settings configurable by company and document type.
- Receipt printing is not, by itself, proof of compliance with Egyptian e-invoicing/e-receipt requirements. Any tax authority integration must be separately validated against current official requirements before release.

## 7. Acceptance criteria (initial)

- A cashier can find an item by barcode and complete a sale.
- Mixed payments reconcile to the invoice total.
- A sale can be queued offline and synchronized after connectivity returns.
- Retrying the same operation does not duplicate the document or its accounting effects.
- Returns create traceable reversal effects.
- Stock movements reconcile with stock balances.
- Posted accounting entries are balanced.
- Users cannot access another company's data.
- Unauthorized users cannot perform restricted operations through direct API calls.
- Backup and restore are demonstrated in a test environment.
- Retail and restaurant features can be enabled independently.

## 8. Out of scope for the first usable release

- Payroll and full HR.
- Advanced manufacturing.
- Complex project accounting.
- Guaranteed conflict-free multi-device offline stock reservation.
- Tax authority certification or integration before its requirements are verified.
