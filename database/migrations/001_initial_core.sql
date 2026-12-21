/*
 AHT POS - Initial Core Schema
 Baseline: 001
 Target: Microsoft SQL Server 2022+
 Notes:
 - Migration 001 was executed and smoke-tested against SQL Server 2022 in GitHub Actions CI.
 - Review on a disposable database before applying to any customer environment; production execution remains a controlled deployment task.
 - All operational tables are company-scoped. Branch-scoped tables include BranchId.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF SCHEMA_ID(N'pos') IS NULL EXEC(N'CREATE SCHEMA pos');

CREATE TABLE pos.Companies (
    CompanyId uniqueidentifier NOT NULL CONSTRAINT DF_Companies_Id DEFAULT NEWSEQUENTIALID(),
    Code nvarchar(30) NOT NULL,
    Name nvarchar(200) NOT NULL,
    CurrencyCode char(3) NOT NULL CONSTRAINT DF_Companies_Currency DEFAULT 'EGP',
    TimeZoneId nvarchar(100) NOT NULL CONSTRAINT DF_Companies_TimeZone DEFAULT 'Egypt Standard Time',
    IsActive bit NOT NULL CONSTRAINT DF_Companies_Active DEFAULT 1,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Companies_Created DEFAULT SYSUTCDATETIME(),
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_Companies PRIMARY KEY (CompanyId),
    CONSTRAINT UQ_Companies_Code UNIQUE (Code)
);

CREATE TABLE pos.Branches (
    BranchId uniqueidentifier NOT NULL CONSTRAINT DF_Branches_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    Code nvarchar(30) NOT NULL,
    Name nvarchar(200) NOT NULL,
    IsActive bit NOT NULL CONSTRAINT DF_Branches_Active DEFAULT 1,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Branches_Created DEFAULT SYSUTCDATETIME(),
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_Branches PRIMARY KEY (BranchId),
    CONSTRAINT UQ_Branches_Company_Branch UNIQUE (CompanyId, BranchId),
    CONSTRAINT UQ_Branches_Code UNIQUE (CompanyId, Code),
    CONSTRAINT FK_Branches_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId)
);

CREATE TABLE pos.Warehouses (
    WarehouseId uniqueidentifier NOT NULL CONSTRAINT DF_Warehouses_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    Code nvarchar(30) NOT NULL,
    Name nvarchar(150) NOT NULL,
    IsActive bit NOT NULL CONSTRAINT DF_Warehouses_Active DEFAULT 1,
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_Warehouses PRIMARY KEY (WarehouseId),
    CONSTRAINT UQ_Warehouses_Company_Warehouse UNIQUE (CompanyId, WarehouseId),
    CONSTRAINT UQ_Warehouses_Company_Branch_Warehouse UNIQUE (CompanyId, BranchId, WarehouseId),
    CONSTRAINT UQ_Warehouses_Code UNIQUE (CompanyId, BranchId, Code),
    CONSTRAINT FK_Warehouses_Branch FOREIGN KEY (CompanyId, BranchId) REFERENCES pos.Branches(CompanyId, BranchId)
);

CREATE TABLE pos.TaxProfiles (
    TaxProfileId uniqueidentifier NOT NULL CONSTRAINT DF_TaxProfiles_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    Code nvarchar(30) NOT NULL,
    Name nvarchar(100) NOT NULL,
    Rate decimal(9,4) NOT NULL,
    IsInclusive bit NOT NULL CONSTRAINT DF_TaxProfiles_Inclusive DEFAULT 0,
    IsActive bit NOT NULL CONSTRAINT DF_TaxProfiles_Active DEFAULT 1,
    CONSTRAINT PK_TaxProfiles PRIMARY KEY (TaxProfileId),
    CONSTRAINT UQ_TaxProfiles_Company_Id UNIQUE (CompanyId, TaxProfileId),
    CONSTRAINT UQ_TaxProfiles_Code UNIQUE (CompanyId, Code),
    CONSTRAINT CK_TaxProfiles_Rate CHECK (Rate >= 0 AND Rate <= 100),
    CONSTRAINT FK_TaxProfiles_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId)
);

CREATE TABLE pos.Categories (
    CategoryId uniqueidentifier NOT NULL CONSTRAINT DF_Categories_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    ParentCategoryId uniqueidentifier NULL,
    Code nvarchar(40) NOT NULL,
    Name nvarchar(150) NOT NULL,
    IsActive bit NOT NULL CONSTRAINT DF_Categories_Active DEFAULT 1,
    CONSTRAINT PK_Categories PRIMARY KEY (CategoryId),
    CONSTRAINT UQ_Categories_Company_Id UNIQUE (CompanyId, CategoryId),
    CONSTRAINT UQ_Categories_Code UNIQUE (CompanyId, Code),
    CONSTRAINT FK_Categories_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId),
    CONSTRAINT FK_Categories_Parent FOREIGN KEY (CompanyId, ParentCategoryId) REFERENCES pos.Categories(CompanyId, CategoryId)
);

CREATE TABLE pos.Units (
    UnitId uniqueidentifier NOT NULL CONSTRAINT DF_Units_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    Code nvarchar(20) NOT NULL,
    Name nvarchar(80) NOT NULL,
    DecimalPlaces tinyint NOT NULL CONSTRAINT DF_Units_Decimals DEFAULT 3,
    CONSTRAINT PK_Units PRIMARY KEY (UnitId),
    CONSTRAINT UQ_Units_Company_Id UNIQUE (CompanyId, UnitId),
    CONSTRAINT UQ_Units_Code UNIQUE (CompanyId, Code),
    CONSTRAINT CK_Units_Decimals CHECK (DecimalPlaces BETWEEN 0 AND 4),
    CONSTRAINT FK_Units_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId)
);

CREATE TABLE pos.Products (
    ProductId uniqueidentifier NOT NULL CONSTRAINT DF_Products_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    CategoryId uniqueidentifier NULL,
    UnitId uniqueidentifier NOT NULL,
    TaxProfileId uniqueidentifier NULL,
    Sku nvarchar(60) NOT NULL,
    Name nvarchar(200) NOT NULL,
    ProductType tinyint NOT NULL CONSTRAINT DF_Products_Type DEFAULT 1,
    TrackInventory bit NOT NULL CONSTRAINT DF_Products_Track DEFAULT 1,
    IsActive bit NOT NULL CONSTRAINT DF_Products_Active DEFAULT 1,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Products_Created DEFAULT SYSUTCDATETIME(),
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_Products PRIMARY KEY (ProductId),
    CONSTRAINT UQ_Products_Company_Id UNIQUE (CompanyId, ProductId),
    CONSTRAINT UQ_Products_Sku UNIQUE (CompanyId, Sku),
    CONSTRAINT CK_Products_Type CHECK (ProductType IN (1,2,3)),
    CONSTRAINT FK_Products_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId),
    CONSTRAINT FK_Products_Category FOREIGN KEY (CompanyId, CategoryId) REFERENCES pos.Categories(CompanyId, CategoryId),
    CONSTRAINT FK_Products_Unit FOREIGN KEY (CompanyId, UnitId) REFERENCES pos.Units(CompanyId, UnitId),
    CONSTRAINT FK_Products_Tax FOREIGN KEY (CompanyId, TaxProfileId) REFERENCES pos.TaxProfiles(CompanyId, TaxProfileId)
);

CREATE TABLE pos.ProductBarcodes (
    ProductBarcodeId uniqueidentifier NOT NULL CONSTRAINT DF_ProductBarcodes_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    Barcode nvarchar(80) NOT NULL,
    IsPrimary bit NOT NULL CONSTRAINT DF_ProductBarcodes_Primary DEFAULT 0,
    CONSTRAINT PK_ProductBarcodes PRIMARY KEY (ProductBarcodeId),
    CONSTRAINT UQ_ProductBarcodes_Company_Id UNIQUE (CompanyId, ProductBarcodeId),
    CONSTRAINT UQ_ProductBarcodes_Barcode UNIQUE (CompanyId, Barcode),
    CONSTRAINT FK_ProductBarcodes_Product FOREIGN KEY (CompanyId, ProductId) REFERENCES pos.Products(CompanyId, ProductId)
);

CREATE TABLE pos.ProductPrices (
    ProductPriceId uniqueidentifier NOT NULL CONSTRAINT DF_ProductPrices_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    PriceType tinyint NOT NULL,
    Price decimal(19,4) NOT NULL,
    EffectiveFromUtc datetime2(3) NOT NULL CONSTRAINT DF_ProductPrices_From DEFAULT SYSUTCDATETIME(),
    EffectiveToUtc datetime2(3) NULL,
    CONSTRAINT PK_ProductPrices PRIMARY KEY (ProductPriceId),
    CONSTRAINT FK_ProductPrices_Product FOREIGN KEY (CompanyId, ProductId) REFERENCES pos.Products(CompanyId, ProductId),
    CONSTRAINT CK_ProductPrices_Price CHECK (Price >= 0),
    CONSTRAINT CK_ProductPrices_Dates CHECK (EffectiveToUtc IS NULL OR EffectiveToUtc > EffectiveFromUtc)
);

CREATE TABLE pos.Customers (
    CustomerId uniqueidentifier NOT NULL CONSTRAINT DF_Customers_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    Code nvarchar(40) NOT NULL,
    Name nvarchar(200) NOT NULL,
    Phone nvarchar(40) NULL,
    Email nvarchar(254) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_Customers_Active DEFAULT 1,
    CONSTRAINT PK_Customers PRIMARY KEY (CustomerId),
    CONSTRAINT UQ_Customers_Company_Id UNIQUE (CompanyId, CustomerId),
    CONSTRAINT UQ_Customers_Code UNIQUE (CompanyId, Code),
    CONSTRAINT FK_Customers_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId)
);

CREATE TABLE pos.Suppliers (
    SupplierId uniqueidentifier NOT NULL CONSTRAINT DF_Suppliers_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    Code nvarchar(40) NOT NULL,
    Name nvarchar(200) NOT NULL,
    Phone nvarchar(40) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_Suppliers_Active DEFAULT 1,
    CONSTRAINT PK_Suppliers PRIMARY KEY (SupplierId),
    CONSTRAINT UQ_Suppliers_Company_Id UNIQUE (CompanyId, SupplierId),
    CONSTRAINT UQ_Suppliers_Code UNIQUE (CompanyId, Code),
    CONSTRAINT FK_Suppliers_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId)
);

CREATE TABLE pos.PaymentMethods (
    PaymentMethodId uniqueidentifier NOT NULL CONSTRAINT DF_PaymentMethods_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    Code nvarchar(30) NOT NULL,
    Name nvarchar(100) NOT NULL,
    IsCash bit NOT NULL CONSTRAINT DF_PaymentMethods_Cash DEFAULT 0,
    IsActive bit NOT NULL CONSTRAINT DF_PaymentMethods_Active DEFAULT 1,
    CONSTRAINT PK_PaymentMethods PRIMARY KEY (PaymentMethodId),
    CONSTRAINT UQ_PaymentMethods_Company_Id UNIQUE (CompanyId, PaymentMethodId),
    CONSTRAINT UQ_PaymentMethods_Code UNIQUE (CompanyId, Code),
    CONSTRAINT FK_PaymentMethods_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId)
);

CREATE TABLE pos.SalesInvoices (
    SalesInvoiceId uniqueidentifier NOT NULL,
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    CustomerId uniqueidentifier NULL,
    DocumentNo nvarchar(50) NOT NULL,
    DeviceId uniqueidentifier NULL,
    DocumentStatus tinyint NOT NULL CONSTRAINT DF_SalesInvoices_Status DEFAULT 0,
    BusinessDate date NOT NULL,
    CurrencyCode char(3) NOT NULL,
    Subtotal decimal(19,4) NOT NULL,
    DiscountTotal decimal(19,4) NOT NULL CONSTRAINT DF_SalesInvoices_Discount DEFAULT 0,
    TaxTotal decimal(19,4) NOT NULL CONSTRAINT DF_SalesInvoices_Tax DEFAULT 0,
    GrandTotal decimal(19,4) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_SalesInvoices_Created DEFAULT SYSUTCDATETIME(),
    PostedAtUtc datetime2(3) NULL,
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_SalesInvoices PRIMARY KEY (SalesInvoiceId),
    CONSTRAINT UQ_SalesInvoices_Company_Id UNIQUE (CompanyId, SalesInvoiceId),
    CONSTRAINT UQ_SalesInvoices_DocumentNo UNIQUE (CompanyId, BranchId, DocumentNo),
    CONSTRAINT FK_SalesInvoices_Branch FOREIGN KEY (CompanyId, BranchId) REFERENCES pos.Branches(CompanyId, BranchId),
    CONSTRAINT FK_SalesInvoices_Warehouse FOREIGN KEY (CompanyId, BranchId, WarehouseId) REFERENCES pos.Warehouses(CompanyId, BranchId, WarehouseId),
    CONSTRAINT FK_SalesInvoices_Customer FOREIGN KEY (CompanyId, CustomerId) REFERENCES pos.Customers(CompanyId, CustomerId),
    CONSTRAINT CK_SalesInvoices_Status CHECK (DocumentStatus IN (0,1,2,3)),
    CONSTRAINT CK_SalesInvoices_Totals CHECK (Subtotal >= 0 AND DiscountTotal >= 0 AND TaxTotal >= 0 AND GrandTotal >= 0)
);

CREATE TABLE pos.SalesInvoiceLines (
    SalesInvoiceLineId uniqueidentifier NOT NULL CONSTRAINT DF_SalesInvoiceLines_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    SalesInvoiceId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    LineNumber int NOT NULL,
    Quantity decimal(19,4) NOT NULL,
    UnitPrice decimal(19,4) NOT NULL,
    DiscountAmount decimal(19,4) NOT NULL CONSTRAINT DF_SalesInvoiceLines_Discount DEFAULT 0,
    TaxAmount decimal(19,4) NOT NULL CONSTRAINT DF_SalesInvoiceLines_Tax DEFAULT 0,
    LineTotal decimal(19,4) NOT NULL,
    CONSTRAINT PK_SalesInvoiceLines PRIMARY KEY (SalesInvoiceLineId),
    CONSTRAINT UQ_SalesInvoiceLines_Line UNIQUE (CompanyId, SalesInvoiceId, LineNumber),
    CONSTRAINT FK_SalesInvoiceLines_Invoice FOREIGN KEY (CompanyId, SalesInvoiceId) REFERENCES pos.SalesInvoices(CompanyId, SalesInvoiceId),
    CONSTRAINT FK_SalesInvoiceLines_Product FOREIGN KEY (CompanyId, ProductId) REFERENCES pos.Products(CompanyId, ProductId),
    CONSTRAINT CK_SalesInvoiceLines_Values CHECK (Quantity > 0 AND UnitPrice >= 0 AND DiscountAmount >= 0 AND TaxAmount >= 0)
);

CREATE TABLE pos.Payments (
    PaymentId uniqueidentifier NOT NULL,
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    SalesInvoiceId uniqueidentifier NULL,
    PaymentMethodId uniqueidentifier NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Direction tinyint NOT NULL,
    ReferenceNo nvarchar(100) NULL,
    ReceivedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Payments_Date DEFAULT SYSUTCDATETIME(),
    IdempotencyKey nvarchar(100) NOT NULL,
    CONSTRAINT PK_Payments PRIMARY KEY (PaymentId),
    CONSTRAINT UQ_Payments_Idempotency UNIQUE (CompanyId, IdempotencyKey),
    CONSTRAINT FK_Payments_Branch FOREIGN KEY (CompanyId, BranchId) REFERENCES pos.Branches(CompanyId, BranchId),
    CONSTRAINT FK_Payments_Invoice FOREIGN KEY (CompanyId, SalesInvoiceId) REFERENCES pos.SalesInvoices(CompanyId, SalesInvoiceId),
    CONSTRAINT FK_Payments_Method FOREIGN KEY (CompanyId, PaymentMethodId) REFERENCES pos.PaymentMethods(CompanyId, PaymentMethodId),
    CONSTRAINT CK_Payments_Amount CHECK (Amount > 0),
    CONSTRAINT CK_Payments_Direction CHECK (Direction IN (1,2))
);

CREATE TABLE pos.StockMovements (
    StockMovementId uniqueidentifier NOT NULL,
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    MovementType tinyint NOT NULL,
    QuantityDelta decimal(19,4) NOT NULL,
    UnitCost decimal(19,4) NULL,
    SourceDocumentId uniqueidentifier NULL,
    SourceDocumentType tinyint NULL,
    OccurredAtUtc datetime2(3) NOT NULL,
    IdempotencyKey nvarchar(100) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_StockMovements_Created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_StockMovements PRIMARY KEY (StockMovementId),
    CONSTRAINT UQ_StockMovements_Idempotency UNIQUE (CompanyId, IdempotencyKey),
    CONSTRAINT FK_StockMovements_Branch FOREIGN KEY (CompanyId, BranchId) REFERENCES pos.Branches(CompanyId, BranchId),
    CONSTRAINT FK_StockMovements_Warehouse FOREIGN KEY (CompanyId, BranchId, WarehouseId) REFERENCES pos.Warehouses(CompanyId, BranchId, WarehouseId),
    CONSTRAINT FK_StockMovements_Product FOREIGN KEY (CompanyId, ProductId) REFERENCES pos.Products(CompanyId, ProductId),
    CONSTRAINT CK_StockMovements_Delta CHECK (QuantityDelta <> 0),
    CONSTRAINT CK_StockMovements_Cost CHECK (UnitCost IS NULL OR UnitCost >= 0)
);

CREATE TABLE pos.StockBalances (
    CompanyId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    QuantityOnHand decimal(19,4) NOT NULL CONSTRAINT DF_StockBalances_Qty DEFAULT 0,
    AverageUnitCost decimal(19,4) NOT NULL CONSTRAINT DF_StockBalances_Cost DEFAULT 0,
    UpdatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_StockBalances_Updated DEFAULT SYSUTCDATETIME(),
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_StockBalances PRIMARY KEY (CompanyId, WarehouseId, ProductId),
    CONSTRAINT FK_StockBalances_Warehouse FOREIGN KEY (CompanyId, WarehouseId) REFERENCES pos.Warehouses(CompanyId, WarehouseId),
    CONSTRAINT FK_StockBalances_Product FOREIGN KEY (CompanyId, ProductId) REFERENCES pos.Products(CompanyId, ProductId),
    CONSTRAINT CK_StockBalances_Cost CHECK (AverageUnitCost >= 0)
);

CREATE TABLE pos.FiscalPeriods (
    FiscalPeriodId uniqueidentifier NOT NULL CONSTRAINT DF_FiscalPeriods_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    Code nvarchar(30) NOT NULL,
    StartsOn date NOT NULL,
    EndsOn date NOT NULL,
    IsClosed bit NOT NULL CONSTRAINT DF_FiscalPeriods_Closed DEFAULT 0,
    CONSTRAINT PK_FiscalPeriods PRIMARY KEY (FiscalPeriodId),
    CONSTRAINT UQ_FiscalPeriods_Company_Id UNIQUE (CompanyId, FiscalPeriodId),
    CONSTRAINT UQ_FiscalPeriods_Code UNIQUE (CompanyId, Code),
    CONSTRAINT FK_FiscalPeriods_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId),
    CONSTRAINT CK_FiscalPeriods_Dates CHECK (EndsOn >= StartsOn)
);

CREATE TABLE pos.Accounts (
    AccountId uniqueidentifier NOT NULL CONSTRAINT DF_Accounts_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    ParentAccountId uniqueidentifier NULL,
    Code nvarchar(40) NOT NULL,
    Name nvarchar(150) NOT NULL,
    AccountType tinyint NOT NULL,
    IsPosting bit NOT NULL CONSTRAINT DF_Accounts_Posting DEFAULT 1,
    IsActive bit NOT NULL CONSTRAINT DF_Accounts_Active DEFAULT 1,
    CONSTRAINT PK_Accounts PRIMARY KEY (AccountId),
    CONSTRAINT UQ_Accounts_Company_Id UNIQUE (CompanyId, AccountId),
    CONSTRAINT UQ_Accounts_Code UNIQUE (CompanyId, Code),
    CONSTRAINT FK_Accounts_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId),
    CONSTRAINT FK_Accounts_Parent FOREIGN KEY (CompanyId, ParentAccountId) REFERENCES pos.Accounts(CompanyId, AccountId),
    CONSTRAINT CK_Accounts_Type CHECK (AccountType IN (1,2,3,4,5))
);

CREATE TABLE pos.JournalEntries (
    JournalEntryId uniqueidentifier NOT NULL,
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    FiscalPeriodId uniqueidentifier NOT NULL,
    EntryNo nvarchar(50) NOT NULL,
    EntryDate date NOT NULL,
    Description nvarchar(500) NULL,
    Status tinyint NOT NULL CONSTRAINT DF_JournalEntries_Status DEFAULT 0,
    SourceDocumentId uniqueidentifier NULL,
    SourceDocumentType tinyint NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_JournalEntries_Created DEFAULT SYSUTCDATETIME(),
    PostedAtUtc datetime2(3) NULL,
    CONSTRAINT PK_JournalEntries PRIMARY KEY (JournalEntryId),
    CONSTRAINT UQ_JournalEntries_Company_Id UNIQUE (CompanyId, JournalEntryId),
    CONSTRAINT UQ_JournalEntries_Number UNIQUE (CompanyId, BranchId, EntryNo),
    CONSTRAINT FK_JournalEntries_Branch FOREIGN KEY (CompanyId, BranchId) REFERENCES pos.Branches(CompanyId, BranchId),
    CONSTRAINT FK_JournalEntries_Period FOREIGN KEY (CompanyId, FiscalPeriodId) REFERENCES pos.FiscalPeriods(CompanyId, FiscalPeriodId),
    CONSTRAINT CK_JournalEntries_Status CHECK (Status IN (0,1,2))
);

CREATE TABLE pos.JournalEntryLines (
    JournalEntryLineId uniqueidentifier NOT NULL CONSTRAINT DF_JournalEntryLines_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    JournalEntryId uniqueidentifier NOT NULL,
    AccountId uniqueidentifier NOT NULL,
    LineNumber int NOT NULL,
    Debit decimal(19,4) NOT NULL CONSTRAINT DF_JournalEntryLines_Debit DEFAULT 0,
    Credit decimal(19,4) NOT NULL CONSTRAINT DF_JournalEntryLines_Credit DEFAULT 0,
    Description nvarchar(300) NULL,
    CONSTRAINT PK_JournalEntryLines PRIMARY KEY (JournalEntryLineId),
    CONSTRAINT UQ_JournalEntryLines_Line UNIQUE (CompanyId, JournalEntryId, LineNumber),
    CONSTRAINT FK_JournalEntryLines_Entry FOREIGN KEY (CompanyId, JournalEntryId) REFERENCES pos.JournalEntries(CompanyId, JournalEntryId),
    CONSTRAINT FK_JournalEntryLines_Account FOREIGN KEY (CompanyId, AccountId) REFERENCES pos.Accounts(CompanyId, AccountId),
    CONSTRAINT CK_JournalEntryLines_Amounts CHECK (Debit >= 0 AND Credit >= 0 AND ((Debit > 0 AND Credit = 0) OR (Credit > 0 AND Debit = 0)))
);

CREATE TABLE pos.Devices (
    DeviceId uniqueidentifier NOT NULL,
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    DeviceCode nvarchar(60) NOT NULL,
    DeviceName nvarchar(120) NOT NULL,
    LastSeenAtUtc datetime2(3) NULL,
    IsActive bit NOT NULL CONSTRAINT DF_Devices_Active DEFAULT 1,
    CONSTRAINT PK_Devices PRIMARY KEY (DeviceId),
    CONSTRAINT UQ_Devices_Company_Id UNIQUE (CompanyId, DeviceId),
    CONSTRAINT UQ_Devices_Code UNIQUE (CompanyId, DeviceCode),
    CONSTRAINT FK_Devices_Branch FOREIGN KEY (CompanyId, BranchId) REFERENCES pos.Branches(CompanyId, BranchId)
);

CREATE TABLE pos.SyncOperations (
    SyncOperationId uniqueidentifier NOT NULL,
    CompanyId uniqueidentifier NOT NULL,
    DeviceId uniqueidentifier NOT NULL,
    IdempotencyKey nvarchar(100) NOT NULL,
    OperationType nvarchar(80) NOT NULL,
    PayloadHash varbinary(32) NOT NULL,
    Status tinyint NOT NULL CONSTRAINT DF_SyncOperations_Status DEFAULT 0,
    ReceivedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_SyncOperations_Received DEFAULT SYSUTCDATETIME(),
    ProcessedAtUtc datetime2(3) NULL,
    ResultReferenceId uniqueidentifier NULL,
    ErrorCode nvarchar(80) NULL,
    CONSTRAINT PK_SyncOperations PRIMARY KEY (SyncOperationId),
    CONSTRAINT UQ_SyncOperations_Idempotency UNIQUE (CompanyId, DeviceId, IdempotencyKey),
    CONSTRAINT FK_SyncOperations_Device FOREIGN KEY (CompanyId, DeviceId) REFERENCES pos.Devices(CompanyId, DeviceId),
    CONSTRAINT CK_SyncOperations_Status CHECK (Status IN (0,1,2,3))
);

CREATE TABLE pos.AuditLogs (
    AuditLogId bigint IDENTITY(1,1) NOT NULL,
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NULL,
    DeviceId uniqueidentifier NULL,
    ActorUserId nvarchar(450) NULL,
    Action nvarchar(100) NOT NULL,
    EntityName nvarchar(128) NOT NULL,
    EntityId uniqueidentifier NULL,
    OccurredAtUtc datetime2(3) NOT NULL CONSTRAINT DF_AuditLogs_Date DEFAULT SYSUTCDATETIME(),
    DetailsJson nvarchar(max) NULL,
    CONSTRAINT PK_AuditLogs PRIMARY KEY (AuditLogId),
    CONSTRAINT FK_AuditLogs_Company FOREIGN KEY (CompanyId) REFERENCES pos.Companies(CompanyId),
    CONSTRAINT FK_AuditLogs_Branch FOREIGN KEY (CompanyId, BranchId) REFERENCES pos.Branches(CompanyId, BranchId),
    CONSTRAINT FK_AuditLogs_Device FOREIGN KEY (CompanyId, DeviceId) REFERENCES pos.Devices(CompanyId, DeviceId),
    CONSTRAINT CK_AuditLogs_Json CHECK (DetailsJson IS NULL OR ISJSON(DetailsJson) = 1)
);

CREATE INDEX IX_Products_Company_Name ON pos.Products(CompanyId, Name);
CREATE INDEX IX_SalesInvoices_Company_Date ON pos.SalesInvoices(CompanyId, BusinessDate DESC);
CREATE INDEX IX_SalesInvoiceLines_Company_Product ON pos.SalesInvoiceLines(CompanyId, ProductId);
CREATE INDEX IX_StockMovements_Company_Product_Date ON pos.StockMovements(CompanyId, ProductId, OccurredAtUtc);
CREATE INDEX IX_JournalEntries_Company_Date ON pos.JournalEntries(CompanyId, EntryDate DESC);
CREATE INDEX IX_AuditLogs_Company_Date ON pos.AuditLogs(CompanyId, OccurredAtUtc DESC);

COMMIT TRANSACTION;
