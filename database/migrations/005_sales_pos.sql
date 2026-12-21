/*
 AHT POS - Sales, POS receipts, customer refunds, and sales returns
 Migration: 005
 Requires: 001_initial_core.sql through 004_purchasing.sql
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

ALTER TABLE pos.Customers ADD
    Address nvarchar(500) NULL,
    TaxRegistrationNo nvarchar(80) NULL,
    Notes nvarchar(500) NULL,
    CreditLimit decimal(19,4) NULL;

ALTER TABLE pos.SalesInvoices ADD
    IdempotencyKey nvarchar(100) NULL,
    Notes nvarchar(500) NULL,
    CustomerNameSnapshot nvarchar(200) NULL;

EXEC sys.sp_executesql N'UPDATE pos.SalesInvoices SET IdempotencyKey=CONVERT(nvarchar(36),NEWID()) WHERE IdempotencyKey IS NULL;';

ALTER TABLE pos.SalesInvoices ALTER COLUMN IdempotencyKey nvarchar(100) NOT NULL;
ALTER TABLE pos.SalesInvoices ADD
    CONSTRAINT UQ_SalesInvoices_Idempotency UNIQUE (CompanyId,IdempotencyKey),
    CONSTRAINT UQ_SalesInvoices_Company_Customer_Id UNIQUE (CompanyId,CustomerId,SalesInvoiceId);

EXEC sys.sp_executesql N'ALTER TABLE pos.Customers ADD CONSTRAINT CK_Customers_CreditLimit CHECK (CreditLimit IS NULL OR CreditLimit>=0);';

ALTER TABLE pos.SalesInvoiceLines ADD
    UnitId uniqueidentifier NULL,
    ConversionToBaseSnapshot decimal(19,6) NOT NULL CONSTRAINT DF_SalesInvoiceLines_Conversion DEFAULT 1,
    BaseQuantity decimal(19,4) NOT NULL CONSTRAINT DF_SalesInvoiceLines_BaseQuantity DEFAULT 0,
    TaxProfileId uniqueidentifier NULL,
    TaxRateSnapshot decimal(9,4) NOT NULL CONSTRAINT DF_SalesInvoiceLines_TaxRate DEFAULT 0,
    TaxInclusiveSnapshot bit NOT NULL CONSTRAINT DF_SalesInvoiceLines_TaxInclusive DEFAULT 0,
    LineNet decimal(19,4) NOT NULL CONSTRAINT DF_SalesInvoiceLines_LineNet DEFAULT 0,
    COGSUnitCostSnapshot decimal(19,4) NOT NULL CONSTRAINT DF_SalesInvoiceLines_COGSUnitCost DEFAULT 0,
    COGSAmount decimal(19,4) NOT NULL CONSTRAINT DF_SalesInvoiceLines_COGSAmount DEFAULT 0,
    DescriptionSnapshot nvarchar(200) NULL;

EXEC sys.sp_executesql N'UPDATE l SET UnitId=p.UnitId,BaseQuantity=l.Quantity,LineNet=l.LineTotal-l.TaxAmount,DescriptionSnapshot=p.Name FROM pos.SalesInvoiceLines l INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId WHERE l.UnitId IS NULL;';

ALTER TABLE pos.SalesInvoiceLines ALTER COLUMN UnitId uniqueidentifier NOT NULL;
ALTER TABLE pos.SalesInvoiceLines ADD
    CONSTRAINT UQ_SalesInvoiceLines_Company_Id UNIQUE (CompanyId,SalesInvoiceLineId),
    CONSTRAINT FK_SalesInvoiceLines_ProductUnit FOREIGN KEY (CompanyId,ProductId,UnitId)
        REFERENCES pos.ProductUnits(CompanyId,ProductId,UnitId),
    CONSTRAINT FK_SalesInvoiceLines_TaxProfile FOREIGN KEY (CompanyId,TaxProfileId)
        REFERENCES pos.TaxProfiles(CompanyId,TaxProfileId),
    CONSTRAINT CK_SalesInvoiceLines_Inventory CHECK (ConversionToBaseSnapshot>0 AND BaseQuantity>0 AND TaxRateSnapshot>=0 AND LineNet>=0 AND COGSUnitCostSnapshot>=0 AND COGSAmount>=0);

ALTER TABLE pos.Payments ADD
    CustomerId uniqueidentifier NULL,
    SalesReturnId uniqueidentifier NULL,
    PaymentMethodCodeSnapshot nvarchar(30) NULL,
    PaymentMethodNameSnapshot nvarchar(100) NULL,
    IsCashSnapshot bit NULL,
    Notes nvarchar(500) NULL,
    Status tinyint NOT NULL CONSTRAINT DF_Payments_Status DEFAULT 1,
    PostedAtUtc datetime2(3) NULL;

EXEC sys.sp_executesql N'UPDATE p SET CustomerId=i.CustomerId,PaymentMethodCodeSnapshot=m.Code,PaymentMethodNameSnapshot=m.Name,IsCashSnapshot=m.IsCash,PostedAtUtc=p.ReceivedAtUtc FROM pos.Payments p LEFT JOIN pos.SalesInvoices i ON i.CompanyId=p.CompanyId AND i.SalesInvoiceId=p.SalesInvoiceId INNER JOIN pos.PaymentMethods m ON m.CompanyId=p.CompanyId AND m.PaymentMethodId=p.PaymentMethodId;';

ALTER TABLE pos.Payments ALTER COLUMN PaymentMethodCodeSnapshot nvarchar(30) NOT NULL;
ALTER TABLE pos.Payments ALTER COLUMN PaymentMethodNameSnapshot nvarchar(100) NOT NULL;
ALTER TABLE pos.Payments ALTER COLUMN IsCashSnapshot bit NOT NULL;
ALTER TABLE pos.Payments ADD
    CONSTRAINT FK_Payments_Customer FOREIGN KEY (CompanyId,CustomerId)
        REFERENCES pos.Customers(CompanyId,CustomerId),
    CONSTRAINT CK_Payments_Status CHECK (Status IN (0,1,2)),
    CONSTRAINT CK_Payments_Posted CHECK ((Status=1 AND PostedAtUtc IS NOT NULL) OR (Status<>1 AND PostedAtUtc IS NULL));

CREATE TABLE pos.SalesReturns (
    SalesReturnId uniqueidentifier NOT NULL CONSTRAINT DF_SalesReturns_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    SalesInvoiceId uniqueidentifier NOT NULL,
    CustomerId uniqueidentifier NULL,
    DocumentNo nvarchar(50) NOT NULL,
    BusinessDate date NOT NULL,
    Status tinyint NOT NULL CONSTRAINT DF_SalesReturns_Status DEFAULT 0,
    Subtotal decimal(19,4) NOT NULL CONSTRAINT DF_SalesReturns_Subtotal DEFAULT 0,
    DiscountTotal decimal(19,4) NOT NULL CONSTRAINT DF_SalesReturns_Discount DEFAULT 0,
    TaxTotal decimal(19,4) NOT NULL CONSTRAINT DF_SalesReturns_Tax DEFAULT 0,
    GrandTotal decimal(19,4) NOT NULL CONSTRAINT DF_SalesReturns_Total DEFAULT 0,
    Notes nvarchar(500) NULL,
    IdempotencyKey nvarchar(100) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_SalesReturns_Created DEFAULT SYSUTCDATETIME(),
    PostedAtUtc datetime2(3) NULL,
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_SalesReturns PRIMARY KEY (SalesReturnId),
    CONSTRAINT UQ_SalesReturns_Company_Id UNIQUE (CompanyId,SalesReturnId),
    CONSTRAINT UQ_SalesReturns_Company_Customer_Id UNIQUE (CompanyId,CustomerId,SalesReturnId),
    CONSTRAINT UQ_SalesReturns_Number UNIQUE (CompanyId,BranchId,DocumentNo),
    CONSTRAINT UQ_SalesReturns_Idempotency UNIQUE (CompanyId,IdempotencyKey),
    CONSTRAINT FK_SalesReturns_Branch FOREIGN KEY (CompanyId,BranchId) REFERENCES pos.Branches(CompanyId,BranchId),
    CONSTRAINT FK_SalesReturns_Warehouse FOREIGN KEY (CompanyId,BranchId,WarehouseId) REFERENCES pos.Warehouses(CompanyId,BranchId,WarehouseId),
    CONSTRAINT FK_SalesReturns_Invoice FOREIGN KEY (CompanyId,SalesInvoiceId) REFERENCES pos.SalesInvoices(CompanyId,SalesInvoiceId),
    CONSTRAINT FK_SalesReturns_Customer FOREIGN KEY (CompanyId,CustomerId) REFERENCES pos.Customers(CompanyId,CustomerId),
    CONSTRAINT CK_SalesReturns_Status CHECK (Status IN (0,1,2)),
    CONSTRAINT CK_SalesReturns_Posted CHECK ((Status=1 AND PostedAtUtc IS NOT NULL) OR (Status<>1 AND PostedAtUtc IS NULL)),
    CONSTRAINT CK_SalesReturns_Amounts CHECK (Subtotal>=0 AND DiscountTotal>=0 AND TaxTotal>=0 AND GrandTotal>=0)
);

ALTER TABLE pos.SalesReturns ADD
    CONSTRAINT FK_SalesReturns_InvoiceCustomer FOREIGN KEY (CompanyId,CustomerId,SalesInvoiceId)
        REFERENCES pos.SalesInvoices(CompanyId,CustomerId,SalesInvoiceId);

ALTER TABLE pos.Payments ADD
    CONSTRAINT FK_Payments_SalesReturn FOREIGN KEY (CompanyId,SalesReturnId)
        REFERENCES pos.SalesReturns(CompanyId,SalesReturnId),
    CONSTRAINT FK_Payments_SalesReturnCustomer FOREIGN KEY (CompanyId,CustomerId,SalesReturnId)
        REFERENCES pos.SalesReturns(CompanyId,CustomerId,SalesReturnId);

CREATE TABLE pos.SalesReturnLines (
    SalesReturnLineId uniqueidentifier NOT NULL CONSTRAINT DF_SalesReturnLines_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    SalesReturnId uniqueidentifier NOT NULL,
    SalesInvoiceLineId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    UnitId uniqueidentifier NOT NULL,
    Quantity decimal(19,4) NOT NULL,
    ConversionToBaseSnapshot decimal(19,6) NOT NULL,
    BaseQuantity decimal(19,4) NOT NULL,
    UnitPriceSnapshot decimal(19,4) NOT NULL,
    DiscountAmount decimal(19,4) NOT NULL,
    TaxRateSnapshot decimal(9,4) NOT NULL,
    TaxInclusiveSnapshot bit NOT NULL,
    TaxAmount decimal(19,4) NOT NULL,
    LineNet decimal(19,4) NOT NULL,
    LineTotal decimal(19,4) NOT NULL,
    COGSUnitCostSnapshot decimal(19,4) NOT NULL,
    COGSAmount decimal(19,4) NOT NULL,
    DescriptionSnapshot nvarchar(200) NULL,
    CONSTRAINT PK_SalesReturnLines PRIMARY KEY (SalesReturnLineId),
    CONSTRAINT UQ_SalesReturnLines_Company_Id UNIQUE (CompanyId,SalesReturnLineId),
    CONSTRAINT UQ_SalesReturnLines_InvoiceLine UNIQUE (CompanyId,SalesReturnId,SalesInvoiceLineId),
    CONSTRAINT FK_SalesReturnLines_Return FOREIGN KEY (CompanyId,SalesReturnId) REFERENCES pos.SalesReturns(CompanyId,SalesReturnId),
    CONSTRAINT FK_SalesReturnLines_InvoiceLine FOREIGN KEY (CompanyId,SalesInvoiceLineId) REFERENCES pos.SalesInvoiceLines(CompanyId,SalesInvoiceLineId),
    CONSTRAINT FK_SalesReturnLines_ProductUnit FOREIGN KEY (CompanyId,ProductId,UnitId) REFERENCES pos.ProductUnits(CompanyId,ProductId,UnitId),
    CONSTRAINT CK_SalesReturnLines_Amounts CHECK (Quantity>0 AND ConversionToBaseSnapshot>0 AND BaseQuantity>0 AND UnitPriceSnapshot>=0 AND DiscountAmount>=0 AND TaxRateSnapshot>=0 AND TaxAmount>=0 AND LineNet>=0 AND LineTotal>=0 AND COGSUnitCostSnapshot>=0 AND COGSAmount>=0)
);

CREATE INDEX IX_SalesInvoices_Customer_Date ON pos.SalesInvoices(CompanyId,CustomerId,BusinessDate DESC,DocumentStatus);
CREATE INDEX IX_SalesInvoiceLines_Product ON pos.SalesInvoiceLines(CompanyId,ProductId,SalesInvoiceId);
CREATE INDEX IX_Payments_Customer_Date ON pos.Payments(CompanyId,CustomerId,ReceivedAtUtc DESC,Direction,Status);
CREATE INDEX IX_SalesReturns_Invoice ON pos.SalesReturns(CompanyId,SalesInvoiceId,Status);
CREATE INDEX IX_SalesReturnLines_InvoiceLine ON pos.SalesReturnLines(CompanyId,SalesInvoiceLineId);

COMMIT TRANSACTION;
