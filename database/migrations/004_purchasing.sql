/*
 AHT POS - Purchasing, supplier payments, and purchase returns
 Migration: 004
 Requires: 001_initial_core.sql, 002_product_catalog.sql, 003_inventory_operations.sql
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

ALTER TABLE pos.Suppliers ADD
    Email nvarchar(254) NULL,
    Address nvarchar(500) NULL,
    TaxRegistrationNo nvarchar(80) NULL,
    Notes nvarchar(500) NULL;

CREATE TABLE pos.PurchaseInvoices (
    PurchaseInvoiceId uniqueidentifier NOT NULL CONSTRAINT DF_PurchaseInvoices_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    SupplierId uniqueidentifier NOT NULL,
    DocumentNo nvarchar(50) NOT NULL,
    SupplierInvoiceNo nvarchar(80) NULL,
    BusinessDate date NOT NULL,
    DueDate date NULL,
    Status tinyint NOT NULL CONSTRAINT DF_PurchaseInvoices_Status DEFAULT 0,
    CurrencyCode char(3) NOT NULL CONSTRAINT DF_PurchaseInvoices_Currency DEFAULT 'EGP',
    ExchangeRate decimal(19,6) NOT NULL CONSTRAINT DF_PurchaseInvoices_Exchange DEFAULT 1,
    Subtotal decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseInvoices_Subtotal DEFAULT 0,
    DiscountTotal decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseInvoices_Discount DEFAULT 0,
    TaxTotal decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseInvoices_Tax DEFAULT 0,
    GrandTotal decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseInvoices_Total DEFAULT 0,
    Notes nvarchar(500) NULL,
    IdempotencyKey nvarchar(100) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_PurchaseInvoices_Created DEFAULT SYSUTCDATETIME(),
    PostedAtUtc datetime2(3) NULL,
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_PurchaseInvoices PRIMARY KEY (PurchaseInvoiceId),
    CONSTRAINT UQ_PurchaseInvoices_Company_Id UNIQUE (CompanyId, PurchaseInvoiceId),
    CONSTRAINT UQ_PurchaseInvoices_Company_Supplier_Id UNIQUE (CompanyId, SupplierId, PurchaseInvoiceId),
    CONSTRAINT UQ_PurchaseInvoices_Number UNIQUE (CompanyId, BranchId, DocumentNo),
    CONSTRAINT UQ_PurchaseInvoices_Idempotency UNIQUE (CompanyId, IdempotencyKey),
    CONSTRAINT FK_PurchaseInvoices_Warehouse FOREIGN KEY (CompanyId, BranchId, WarehouseId)
        REFERENCES pos.Warehouses(CompanyId, BranchId, WarehouseId),
    CONSTRAINT FK_PurchaseInvoices_Supplier FOREIGN KEY (CompanyId, SupplierId)
        REFERENCES pos.Suppliers(CompanyId, SupplierId),
    CONSTRAINT CK_PurchaseInvoices_Status CHECK (Status IN (0,1,2)),
    CONSTRAINT CK_PurchaseInvoices_Posted CHECK ((Status=1 AND PostedAtUtc IS NOT NULL) OR (Status<>1 AND PostedAtUtc IS NULL)),
    CONSTRAINT CK_PurchaseInvoices_Amounts CHECK (ExchangeRate>0 AND Subtotal>=0 AND DiscountTotal>=0 AND TaxTotal>=0 AND GrandTotal>=0)
);

CREATE TABLE pos.PurchaseInvoiceLines (
    PurchaseInvoiceLineId uniqueidentifier NOT NULL CONSTRAINT DF_PurchaseInvoiceLines_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    PurchaseInvoiceId uniqueidentifier NOT NULL,
    LineNumber int NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    UnitId uniqueidentifier NOT NULL,
    Quantity decimal(19,4) NOT NULL,
    ConversionToBaseSnapshot decimal(19,6) NOT NULL,
    BaseQuantity decimal(19,4) NOT NULL,
    UnitCost decimal(19,4) NOT NULL,
    DiscountAmount decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseInvoiceLines_Discount DEFAULT 0,
    TaxProfileId uniqueidentifier NULL,
    TaxRateSnapshot decimal(9,4) NOT NULL CONSTRAINT DF_PurchaseInvoiceLines_TaxRate DEFAULT 0,
    TaxInclusiveSnapshot bit NOT NULL CONSTRAINT DF_PurchaseInvoiceLines_TaxInclusive DEFAULT 0,
    TaxAmount decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseInvoiceLines_TaxAmount DEFAULT 0,
    LineNet decimal(19,4) NOT NULL,
    LineTotal decimal(19,4) NOT NULL,
    DescriptionSnapshot nvarchar(200) NULL,
    CONSTRAINT PK_PurchaseInvoiceLines PRIMARY KEY (PurchaseInvoiceLineId),
    CONSTRAINT UQ_PurchaseInvoiceLines_Company_Id UNIQUE (CompanyId, PurchaseInvoiceLineId),
    CONSTRAINT UQ_PurchaseInvoiceLines_Number UNIQUE (CompanyId, PurchaseInvoiceId, LineNumber),
    CONSTRAINT FK_PurchaseInvoiceLines_Invoice FOREIGN KEY (CompanyId, PurchaseInvoiceId)
        REFERENCES pos.PurchaseInvoices(CompanyId, PurchaseInvoiceId),
    CONSTRAINT FK_PurchaseInvoiceLines_ProductUnit FOREIGN KEY (CompanyId, ProductId, UnitId)
        REFERENCES pos.ProductUnits(CompanyId, ProductId, UnitId),
    CONSTRAINT FK_PurchaseInvoiceLines_TaxProfile FOREIGN KEY (CompanyId, TaxProfileId)
        REFERENCES pos.TaxProfiles(CompanyId, TaxProfileId),
    CONSTRAINT CK_PurchaseInvoiceLines_Amounts CHECK (Quantity>0 AND ConversionToBaseSnapshot>0 AND BaseQuantity>0 AND UnitCost>=0 AND DiscountAmount>=0 AND TaxRateSnapshot>=0 AND TaxAmount>=0 AND LineNet>=0 AND LineTotal>=0 AND DiscountAmount<=Quantity*UnitCost)
);

CREATE TABLE pos.SupplierPayments (
    SupplierPaymentId uniqueidentifier NOT NULL CONSTRAINT DF_SupplierPayments_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    SupplierId uniqueidentifier NOT NULL,
    PurchaseInvoiceId uniqueidentifier NULL,
    PaymentMethodId uniqueidentifier NOT NULL,
    PaymentMethodCodeSnapshot nvarchar(30) NOT NULL,
    PaymentMethodNameSnapshot nvarchar(100) NOT NULL,
    IsCashSnapshot bit NOT NULL,
    PaymentDate date NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Reference nvarchar(100) NULL,
    Notes nvarchar(500) NULL,
    Status tinyint NOT NULL CONSTRAINT DF_SupplierPayments_Status DEFAULT 0,
    IdempotencyKey nvarchar(100) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_SupplierPayments_Created DEFAULT SYSUTCDATETIME(),
    PostedAtUtc datetime2(3) NULL,
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_SupplierPayments PRIMARY KEY (SupplierPaymentId),
    CONSTRAINT UQ_SupplierPayments_Company_Id UNIQUE (CompanyId, SupplierPaymentId),
    CONSTRAINT UQ_SupplierPayments_Idempotency UNIQUE (CompanyId, IdempotencyKey),
    CONSTRAINT FK_SupplierPayments_Supplier FOREIGN KEY (CompanyId, SupplierId)
        REFERENCES pos.Suppliers(CompanyId, SupplierId),
    CONSTRAINT FK_SupplierPayments_InvoiceSupplier FOREIGN KEY (CompanyId, SupplierId, PurchaseInvoiceId)
        REFERENCES pos.PurchaseInvoices(CompanyId, SupplierId, PurchaseInvoiceId),
    CONSTRAINT FK_SupplierPayments_Method FOREIGN KEY (CompanyId, PaymentMethodId)
        REFERENCES pos.PaymentMethods(CompanyId, PaymentMethodId),
    CONSTRAINT CK_SupplierPayments_Amount CHECK (Amount>0),
    CONSTRAINT CK_SupplierPayments_Status CHECK (Status IN (0,1,2)),
    CONSTRAINT CK_SupplierPayments_Posted CHECK ((Status=1 AND PostedAtUtc IS NOT NULL) OR (Status<>1 AND PostedAtUtc IS NULL))
);

CREATE TABLE pos.PurchaseReturns (
    PurchaseReturnId uniqueidentifier NOT NULL CONSTRAINT DF_PurchaseReturns_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    SupplierId uniqueidentifier NOT NULL,
    PurchaseInvoiceId uniqueidentifier NULL,
    DocumentNo nvarchar(50) NOT NULL,
    BusinessDate date NOT NULL,
    Status tinyint NOT NULL CONSTRAINT DF_PurchaseReturns_Status DEFAULT 0,
    Subtotal decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseReturns_Subtotal DEFAULT 0,
    DiscountTotal decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseReturns_Discount DEFAULT 0,
    TaxTotal decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseReturns_Tax DEFAULT 0,
    GrandTotal decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseReturns_Total DEFAULT 0,
    Notes nvarchar(500) NULL,
    IdempotencyKey nvarchar(100) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_PurchaseReturns_Created DEFAULT SYSUTCDATETIME(),
    PostedAtUtc datetime2(3) NULL,
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_PurchaseReturns PRIMARY KEY (PurchaseReturnId),
    CONSTRAINT UQ_PurchaseReturns_Company_Id UNIQUE (CompanyId, PurchaseReturnId),
    CONSTRAINT UQ_PurchaseReturns_Number UNIQUE (CompanyId, BranchId, DocumentNo),
    CONSTRAINT UQ_PurchaseReturns_Idempotency UNIQUE (CompanyId, IdempotencyKey),
    CONSTRAINT FK_PurchaseReturns_Warehouse FOREIGN KEY (CompanyId, BranchId, WarehouseId)
        REFERENCES pos.Warehouses(CompanyId, BranchId, WarehouseId),
    CONSTRAINT FK_PurchaseReturns_Supplier FOREIGN KEY (CompanyId, SupplierId)
        REFERENCES pos.Suppliers(CompanyId, SupplierId),
    CONSTRAINT FK_PurchaseReturns_InvoiceSupplier FOREIGN KEY (CompanyId, SupplierId, PurchaseInvoiceId)
        REFERENCES pos.PurchaseInvoices(CompanyId, SupplierId, PurchaseInvoiceId),
    CONSTRAINT CK_PurchaseReturns_Status CHECK (Status IN (0,1,2)),
    CONSTRAINT CK_PurchaseReturns_Posted CHECK ((Status=1 AND PostedAtUtc IS NOT NULL) OR (Status<>1 AND PostedAtUtc IS NULL)),
    CONSTRAINT CK_PurchaseReturns_Amounts CHECK (Subtotal>=0 AND DiscountTotal>=0 AND TaxTotal>=0 AND GrandTotal>=0)
);

CREATE TABLE pos.PurchaseReturnLines (
    PurchaseReturnLineId uniqueidentifier NOT NULL CONSTRAINT DF_PurchaseReturnLines_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    PurchaseReturnId uniqueidentifier NOT NULL,
    LineNumber int NOT NULL,
    PurchaseInvoiceLineId uniqueidentifier NULL,
    ProductId uniqueidentifier NOT NULL,
    UnitId uniqueidentifier NOT NULL,
    Quantity decimal(19,4) NOT NULL,
    ConversionToBaseSnapshot decimal(19,6) NOT NULL,
    BaseQuantity decimal(19,4) NOT NULL,
    ReturnUnitPrice decimal(19,4) NOT NULL,
    TaxRateSnapshot decimal(9,4) NOT NULL CONSTRAINT DF_PurchaseReturnLines_TaxRate DEFAULT 0,
    TaxInclusiveSnapshot bit NOT NULL CONSTRAINT DF_PurchaseReturnLines_TaxInclusive DEFAULT 0,
    TaxAmount decimal(19,4) NOT NULL CONSTRAINT DF_PurchaseReturnLines_TaxAmount DEFAULT 0,
    LineNet decimal(19,4) NOT NULL,
    LineTotal decimal(19,4) NOT NULL,
    DescriptionSnapshot nvarchar(200) NULL,
    CONSTRAINT PK_PurchaseReturnLines PRIMARY KEY (PurchaseReturnLineId),
    CONSTRAINT UQ_PurchaseReturnLines_Number UNIQUE (CompanyId, PurchaseReturnId, LineNumber),
    CONSTRAINT FK_PurchaseReturnLines_Return FOREIGN KEY (CompanyId, PurchaseReturnId)
        REFERENCES pos.PurchaseReturns(CompanyId, PurchaseReturnId),
    CONSTRAINT FK_PurchaseReturnLines_InvoiceLine FOREIGN KEY (CompanyId, PurchaseInvoiceLineId)
        REFERENCES pos.PurchaseInvoiceLines(CompanyId, PurchaseInvoiceLineId),
    CONSTRAINT FK_PurchaseReturnLines_ProductUnit FOREIGN KEY (CompanyId, ProductId, UnitId)
        REFERENCES pos.ProductUnits(CompanyId, ProductId, UnitId),
    CONSTRAINT CK_PurchaseReturnLines_Amounts CHECK (Quantity>0 AND ConversionToBaseSnapshot>0 AND BaseQuantity>0 AND ReturnUnitPrice>=0 AND TaxRateSnapshot>=0 AND TaxAmount>=0 AND LineNet>=0 AND LineTotal>=0)
);

CREATE INDEX IX_PurchaseInvoices_Supplier_Date
    ON pos.PurchaseInvoices (CompanyId, SupplierId, BusinessDate DESC, Status);

CREATE INDEX IX_PurchaseInvoiceLines_Product
    ON pos.PurchaseInvoiceLines (CompanyId, ProductId, PurchaseInvoiceId);

CREATE INDEX IX_SupplierPayments_Supplier_Date
    ON pos.SupplierPayments (CompanyId, SupplierId, PaymentDate DESC, Status);

CREATE INDEX IX_PurchaseReturns_Supplier_Date
    ON pos.PurchaseReturns (CompanyId, SupplierId, BusinessDate DESC, Status);

CREATE INDEX IX_PurchaseReturnLines_InvoiceLine
    ON pos.PurchaseReturnLines (CompanyId, PurchaseInvoiceLineId)
    WHERE PurchaseInvoiceLineId IS NOT NULL;

COMMIT TRANSACTION;
