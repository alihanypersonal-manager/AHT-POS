/*
 AHT POS - Inventory documents, transfers, and stock counts
 Migration: 003
 Requires: 001_initial_core.sql and 002_product_catalog.sql
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

CREATE TABLE pos.StockDocuments (
    StockDocumentId uniqueidentifier NOT NULL CONSTRAINT DF_StockDocuments_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    DocumentType tinyint NOT NULL,
    DocumentNo nvarchar(50) NOT NULL,
    Status tinyint NOT NULL CONSTRAINT DF_StockDocuments_Status DEFAULT 0,
    BusinessDate date NOT NULL,
    OccurredAtUtc datetime2(3) NOT NULL,
    Notes nvarchar(500) NULL,
    IdempotencyKey nvarchar(100) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_StockDocuments_Created DEFAULT SYSUTCDATETIME(),
    PostedAtUtc datetime2(3) NULL,
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_StockDocuments PRIMARY KEY (StockDocumentId),
    CONSTRAINT UQ_StockDocuments_Company_Id UNIQUE (CompanyId, StockDocumentId),
    CONSTRAINT UQ_StockDocuments_Number UNIQUE (CompanyId, BranchId, DocumentType, DocumentNo),
    CONSTRAINT UQ_StockDocuments_Idempotency UNIQUE (CompanyId, IdempotencyKey),
    CONSTRAINT FK_StockDocuments_Warehouse FOREIGN KEY (CompanyId, BranchId, WarehouseId)
        REFERENCES pos.Warehouses(CompanyId, BranchId, WarehouseId),
    CONSTRAINT CK_StockDocuments_Type CHECK (DocumentType IN (1,2)),
    CONSTRAINT CK_StockDocuments_Status CHECK (Status IN (0,1,2)),
    CONSTRAINT CK_StockDocuments_Posted CHECK ((Status = 1 AND PostedAtUtc IS NOT NULL) OR (Status <> 1 AND PostedAtUtc IS NULL))
);

CREATE TABLE pos.StockDocumentLines (
    StockDocumentLineId uniqueidentifier NOT NULL CONSTRAINT DF_StockDocumentLines_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    StockDocumentId uniqueidentifier NOT NULL,
    LineNumber int NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    UnitId uniqueidentifier NOT NULL,
    Quantity decimal(19,4) NOT NULL,
    ConversionToBaseSnapshot decimal(19,6) NOT NULL,
    BaseQuantity decimal(19,4) NOT NULL,
    UnitCost decimal(19,4) NULL,
    LineCost decimal(19,4) NULL,
    DescriptionSnapshot nvarchar(200) NULL,
    CONSTRAINT PK_StockDocumentLines PRIMARY KEY (StockDocumentLineId),
    CONSTRAINT UQ_StockDocumentLines_Line UNIQUE (CompanyId, StockDocumentId, LineNumber),
    CONSTRAINT FK_StockDocumentLines_Document FOREIGN KEY (CompanyId, StockDocumentId)
        REFERENCES pos.StockDocuments(CompanyId, StockDocumentId),
    CONSTRAINT FK_StockDocumentLines_ProductUnit FOREIGN KEY (CompanyId, ProductId, UnitId)
        REFERENCES pos.ProductUnits(CompanyId, ProductId, UnitId),
    CONSTRAINT CK_StockDocumentLines_Quantity CHECK (Quantity > 0 AND BaseQuantity > 0 AND ConversionToBaseSnapshot > 0),
    CONSTRAINT CK_StockDocumentLines_Cost CHECK ((UnitCost IS NULL OR UnitCost >= 0) AND (LineCost IS NULL OR LineCost >= 0))
);

CREATE TABLE pos.StockTransfers (
    StockTransferId uniqueidentifier NOT NULL CONSTRAINT DF_StockTransfers_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    FromBranchId uniqueidentifier NOT NULL,
    FromWarehouseId uniqueidentifier NOT NULL,
    ToBranchId uniqueidentifier NOT NULL,
    ToWarehouseId uniqueidentifier NOT NULL,
    DocumentNo nvarchar(50) NOT NULL,
    Status tinyint NOT NULL CONSTRAINT DF_StockTransfers_Status DEFAULT 0,
    BusinessDate date NOT NULL,
    OccurredAtUtc datetime2(3) NOT NULL,
    Notes nvarchar(500) NULL,
    IdempotencyKey nvarchar(100) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_StockTransfers_Created DEFAULT SYSUTCDATETIME(),
    PostedAtUtc datetime2(3) NULL,
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_StockTransfers PRIMARY KEY (StockTransferId),
    CONSTRAINT UQ_StockTransfers_Company_Id UNIQUE (CompanyId, StockTransferId),
    CONSTRAINT UQ_StockTransfers_Number UNIQUE (CompanyId, DocumentNo),
    CONSTRAINT UQ_StockTransfers_Idempotency UNIQUE (CompanyId, IdempotencyKey),
    CONSTRAINT FK_StockTransfers_FromWarehouse FOREIGN KEY (CompanyId, FromBranchId, FromWarehouseId)
        REFERENCES pos.Warehouses(CompanyId, BranchId, WarehouseId),
    CONSTRAINT FK_StockTransfers_ToWarehouse FOREIGN KEY (CompanyId, ToBranchId, ToWarehouseId)
        REFERENCES pos.Warehouses(CompanyId, BranchId, WarehouseId),
    CONSTRAINT CK_StockTransfers_DifferentWarehouses CHECK (FromWarehouseId <> ToWarehouseId),
    CONSTRAINT CK_StockTransfers_Status CHECK (Status IN (0,1,2)),
    CONSTRAINT CK_StockTransfers_Posted CHECK ((Status = 1 AND PostedAtUtc IS NOT NULL) OR (Status <> 1 AND PostedAtUtc IS NULL))
);

CREATE TABLE pos.StockTransferLines (
    StockTransferLineId uniqueidentifier NOT NULL CONSTRAINT DF_StockTransferLines_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    StockTransferId uniqueidentifier NOT NULL,
    LineNumber int NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    UnitId uniqueidentifier NOT NULL,
    Quantity decimal(19,4) NOT NULL,
    ConversionToBaseSnapshot decimal(19,6) NOT NULL,
    BaseQuantity decimal(19,4) NOT NULL,
    DescriptionSnapshot nvarchar(200) NULL,
    CONSTRAINT PK_StockTransferLines PRIMARY KEY (StockTransferLineId),
    CONSTRAINT UQ_StockTransferLines_Line UNIQUE (CompanyId, StockTransferId, LineNumber),
    CONSTRAINT FK_StockTransferLines_Transfer FOREIGN KEY (CompanyId, StockTransferId)
        REFERENCES pos.StockTransfers(CompanyId, StockTransferId),
    CONSTRAINT FK_StockTransferLines_ProductUnit FOREIGN KEY (CompanyId, ProductId, UnitId)
        REFERENCES pos.ProductUnits(CompanyId, ProductId, UnitId),
    CONSTRAINT CK_StockTransferLines_Quantity CHECK (Quantity > 0 AND BaseQuantity > 0 AND ConversionToBaseSnapshot > 0)
);

CREATE TABLE pos.StockCounts (
    StockCountId uniqueidentifier NOT NULL CONSTRAINT DF_StockCounts_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    BranchId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    DocumentNo nvarchar(50) NOT NULL,
    Status tinyint NOT NULL CONSTRAINT DF_StockCounts_Status DEFAULT 0,
    BusinessDate date NOT NULL,
    SnapshotAtUtc datetime2(3) NULL,
    SubmittedAtUtc datetime2(3) NULL,
    ApprovedAtUtc datetime2(3) NULL,
    Notes nvarchar(500) NULL,
    IdempotencyKey nvarchar(100) NOT NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_StockCounts_Created DEFAULT SYSUTCDATETIME(),
    RowVersion rowversion NOT NULL,
    CONSTRAINT PK_StockCounts PRIMARY KEY (StockCountId),
    CONSTRAINT UQ_StockCounts_Company_Id UNIQUE (CompanyId, StockCountId),
    CONSTRAINT UQ_StockCounts_Number UNIQUE (CompanyId, BranchId, DocumentNo),
    CONSTRAINT UQ_StockCounts_Idempotency UNIQUE (CompanyId, IdempotencyKey),
    CONSTRAINT FK_StockCounts_Warehouse FOREIGN KEY (CompanyId, BranchId, WarehouseId)
        REFERENCES pos.Warehouses(CompanyId, BranchId, WarehouseId),
    CONSTRAINT CK_StockCounts_Status CHECK (Status IN (0,1,2,3)),
    CONSTRAINT CK_StockCounts_Timestamps CHECK (
        (Status = 0 AND SnapshotAtUtc IS NULL AND SubmittedAtUtc IS NULL AND ApprovedAtUtc IS NULL) OR
        (Status = 1 AND SnapshotAtUtc IS NOT NULL AND SubmittedAtUtc IS NOT NULL AND ApprovedAtUtc IS NULL) OR
        (Status = 2 AND SnapshotAtUtc IS NOT NULL AND SubmittedAtUtc IS NOT NULL AND ApprovedAtUtc IS NOT NULL) OR
        (Status = 3 AND ApprovedAtUtc IS NULL)
    )
);

CREATE TABLE pos.StockCountLines (
    StockCountLineId uniqueidentifier NOT NULL CONSTRAINT DF_StockCountLines_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    StockCountId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    SystemQuantity decimal(19,4) NOT NULL CONSTRAINT DF_StockCountLines_SystemQty DEFAULT 0,
    CountedQuantity decimal(19,4) NULL,
    AverageUnitCostSnapshot decimal(19,4) NOT NULL CONSTRAINT DF_StockCountLines_AvgCost DEFAULT 0,
    IsCounted bit NOT NULL CONSTRAINT DF_StockCountLines_IsCounted DEFAULT 0,
    CONSTRAINT PK_StockCountLines PRIMARY KEY (StockCountLineId),
    CONSTRAINT UQ_StockCountLines_Product UNIQUE (CompanyId, StockCountId, ProductId),
    CONSTRAINT FK_StockCountLines_Count FOREIGN KEY (CompanyId, StockCountId)
        REFERENCES pos.StockCounts(CompanyId, StockCountId),
    CONSTRAINT FK_StockCountLines_Product FOREIGN KEY (CompanyId, ProductId)
        REFERENCES pos.Products(CompanyId, ProductId),
    CONSTRAINT CK_StockCountLines_Quantity CHECK (SystemQuantity >= 0 AND (CountedQuantity IS NULL OR CountedQuantity >= 0) AND AverageUnitCostSnapshot >= 0),
    CONSTRAINT CK_StockCountLines_CountState CHECK ((IsCounted = 0 AND CountedQuantity IS NULL) OR (IsCounted = 1 AND CountedQuantity IS NOT NULL))
);

CREATE INDEX IX_StockDocuments_Warehouse_Date
    ON pos.StockDocuments (CompanyId, WarehouseId, BusinessDate DESC, Status);

CREATE INDEX IX_StockMovements_Source
    ON pos.StockMovements (CompanyId, SourceDocumentType, SourceDocumentId, OccurredAtUtc);

CREATE INDEX IX_StockCounts_Warehouse_Status
    ON pos.StockCounts (CompanyId, WarehouseId, Status)
    INCLUDE (StockCountId, DocumentNo);

COMMIT TRANSACTION;
