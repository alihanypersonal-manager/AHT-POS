/*
 AHT POS - Product catalog extensions
 Migration: 002
 Requires: 001_initial_core.sql
 Adds product descriptions, unit lifecycle, per-product unit conversions,
 and a single-primary-barcode constraint.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

ALTER TABLE pos.Units
    ADD IsActive bit NOT NULL CONSTRAINT DF_Units_Active DEFAULT 1;

ALTER TABLE pos.Products
    ADD Description nvarchar(1000) NULL;

ALTER TABLE pos.Categories
    ADD CONSTRAINT CK_Categories_NoSelfParent
    CHECK (ParentCategoryId IS NULL OR ParentCategoryId <> CategoryId);

CREATE TABLE pos.ProductUnits (
    ProductUnitId uniqueidentifier NOT NULL CONSTRAINT DF_ProductUnits_Id DEFAULT NEWSEQUENTIALID(),
    CompanyId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    UnitId uniqueidentifier NOT NULL,
    ConversionToBase decimal(19,6) NOT NULL,
    IsBaseUnit bit NOT NULL CONSTRAINT DF_ProductUnits_IsBase DEFAULT 0,
    IsActive bit NOT NULL CONSTRAINT DF_ProductUnits_Active DEFAULT 1,
    CONSTRAINT PK_ProductUnits PRIMARY KEY (ProductUnitId),
    CONSTRAINT UQ_ProductUnits_Company_Id UNIQUE (CompanyId, ProductUnitId),
    CONSTRAINT UQ_ProductUnits_Product_Unit UNIQUE (CompanyId, ProductId, UnitId),
    CONSTRAINT FK_ProductUnits_Product FOREIGN KEY (CompanyId, ProductId) REFERENCES pos.Products(CompanyId, ProductId),
    CONSTRAINT FK_ProductUnits_Unit FOREIGN KEY (CompanyId, UnitId) REFERENCES pos.Units(CompanyId, UnitId),
    CONSTRAINT CK_ProductUnits_Conversion CHECK (ConversionToBase > 0),
    CONSTRAINT CK_ProductUnits_BaseConversion CHECK (IsBaseUnit = 0 OR ConversionToBase = 1)
);

-- Backfill every existing product's declared unit as its base unit.
INSERT pos.ProductUnits (CompanyId, ProductId, UnitId, ConversionToBase, IsBaseUnit)
SELECT p.CompanyId, p.ProductId, p.UnitId, 1, 1
FROM pos.Products p
WHERE NOT EXISTS (
    SELECT 1 FROM pos.ProductUnits pu
    WHERE pu.CompanyId = p.CompanyId AND pu.ProductId = p.ProductId
);

CREATE UNIQUE INDEX UX_ProductUnits_OneBase
    ON pos.ProductUnits (CompanyId, ProductId)
    WHERE IsBaseUnit = 1;

CREATE UNIQUE INDEX UX_ProductBarcodes_OnePrimary
    ON pos.ProductBarcodes (CompanyId, ProductId)
    WHERE IsPrimary = 1;

CREATE INDEX IX_Categories_Parent
    ON pos.Categories (CompanyId, ParentCategoryId, IsActive);

CREATE INDEX IX_Products_Category_Name
    ON pos.Products (CompanyId, CategoryId, Name)
    INCLUDE (Sku, UnitId, ProductType, TrackInventory, IsActive);

CREATE INDEX IX_ProductBarcodes_Product
    ON pos.ProductBarcodes (CompanyId, ProductId)
    INCLUDE (Barcode, IsPrimary);

COMMIT TRANSACTION;
