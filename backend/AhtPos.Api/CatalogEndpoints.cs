using System.Data;
using Microsoft.Data.SqlClient;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var catalog = endpoints.MapGroup("/api/companies/{companyId:guid}/catalog");
        var categories = catalog.MapGroup("/categories");
        categories.MapGet("", ListCategories);
        categories.MapPost("", CreateCategory);
        categories.MapPut("/{categoryId:guid}", UpdateCategory);
        categories.MapDelete("/{categoryId:guid}", DeactivateCategory);

        var units = catalog.MapGroup("/units");
        units.MapGet("", ListUnits);
        units.MapPost("", CreateUnit);
        units.MapPut("/{unitId:guid}", UpdateUnit);
        units.MapDelete("/{unitId:guid}", DeactivateUnit);

        var products = catalog.MapGroup("/products");
        products.MapGet("", ListProducts);
        products.MapPost("", CreateProduct);
        products.MapPut("/{productId:guid}", UpdateProduct);
        products.MapDelete("/{productId:guid}", DeactivateProduct);

        var barcodes = products.MapGroup("/{productId:guid}/barcodes");
        barcodes.MapGet("", ListBarcodes);
        barcodes.MapPost("", AddBarcode);
        barcodes.MapDelete("/{barcodeId:guid}", DeleteBarcode);

        var productUnits = products.MapGroup("/{productId:guid}/units");
        productUnits.MapGet("", ListProductUnits);
        productUnits.MapPost("", AddProductUnit);
        productUnits.MapPut("/{productUnitId:guid}", UpdateProductUnit);
        productUnits.MapDelete("/{productUnitId:guid}", DeleteProductUnit);
        return endpoints;
    }

    private static string Cs(IConfiguration c) => c.GetConnectionString("AhtPos")
        ?? throw new InvalidOperationException("ConnectionStrings:AhtPos is not configured.");
    private static bool Valid(string? s, int max) => !string.IsNullOrWhiteSpace(s) && s.Trim().Length <= max;
    private static void N(SqlCommand c, string name, string value, int size) => c.Parameters.Add(name, SqlDbType.NVarChar, size).Value = value.Trim();
    private static void G(SqlCommand c, string name, Guid value) => c.Parameters.Add(name, SqlDbType.UniqueIdentifier).Value = value;
    private static IResult Conflict(string message) => Results.Conflict(new { error = message });

    private static async Task<IResult> ListCategories(Guid companyId, IConfiguration config, CancellationToken ct)
    {
        const string sql = """
            SELECT c.CategoryId,c.ParentCategoryId,c.Code,c.Name,c.IsActive,
                   (SELECT COUNT(*) FROM pos.Categories child WHERE child.CompanyId=c.CompanyId AND child.ParentCategoryId=c.CategoryId) ChildCount,
                   (SELECT COUNT(*) FROM pos.Products p WHERE p.CompanyId=c.CompanyId AND p.CategoryId=c.CategoryId) ProductCount
            FROM pos.Categories c WHERE c.CompanyId=@CompanyId ORDER BY c.Name;
            """;
        await using var cn=new SqlConnection(Cs(config)); await cn.OpenAsync(ct);
        await using var cmd=new SqlCommand(sql,cn); G(cmd,"@CompanyId",companyId);
        await using var rd=await cmd.ExecuteReaderAsync(ct); var rows=new List<object>();
        while(await rd.ReadAsync(ct)) rows.Add(new { id=rd.GetGuid(0), parentCategoryId=rd.IsDBNull(1)?(Guid?)null:rd.GetGuid(1),
            code=rd.GetString(2), name=rd.GetString(3), isActive=rd.GetBoolean(4), childCount=rd.GetInt32(5), productCount=rd.GetInt32(6) });
        return Results.Ok(rows);
    }

    private static async Task<IResult> CreateCategory(Guid companyId, CategoryInput input, IConfiguration config, CancellationToken ct)
    {
        if(!Valid(input.Code,40)||!Valid(input.Name,150)) return Results.BadRequest(new{error="كود واسم التصنيف مطلوبان."});
        if(input.ParentCategoryId == Guid.Empty) return Results.BadRequest(new{error="التصنيف الأب غير صالح."});
        await using var cn=new SqlConnection(Cs(config)); await cn.OpenAsync(ct);
        const string sql="""
            INSERT pos.Categories(CompanyId,ParentCategoryId,Code,Name)
            OUTPUT INSERTED.CategoryId
            SELECT @CompanyId,@ParentId,@Code,@Name
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND (@ParentId IS NULL OR EXISTS(SELECT 1 FROM pos.Categories WHERE CompanyId=@CompanyId AND CategoryId=@ParentId AND IsActive=1));
            """;
        await using var cmd=new SqlCommand(sql,cn); G(cmd,"@CompanyId",companyId);
        cmd.Parameters.Add("@ParentId",SqlDbType.UniqueIdentifier).Value=(object?)input.ParentCategoryId??DBNull.Value;
        N(cmd,"@Code",input.Code,40); N(cmd,"@Name",input.Name,150);
        try { var value=await cmd.ExecuteScalarAsync(ct); return value is Guid id?Results.Created($"/api/companies/{companyId}/catalog/categories/{id}",new{id}):Results.NotFound(); }
        catch(SqlException ex) when(ex.Number is 2601 or 2627){return Conflict("كود التصنيف مستخدم داخل الشركة.");}
    }

    private static async Task<IResult> UpdateCategory(Guid companyId, Guid categoryId, CategoryInput input, IConfiguration config, CancellationToken ct)
    {
        if(!Valid(input.Code,40)||!Valid(input.Name,150)||input.ParentCategoryId==categoryId) return Results.BadRequest(new{error="بيانات التصنيف أو التصنيف الأب غير صالحة."});
        await using var cn=new SqlConnection(Cs(config)); await cn.OpenAsync(ct);
        const string cycle="""
            ;WITH Descendants AS (
                SELECT CategoryId FROM pos.Categories WHERE CompanyId=@CompanyId AND ParentCategoryId=@CategoryId
                UNION ALL
                SELECT c.CategoryId FROM pos.Categories c INNER JOIN Descendants d ON c.ParentCategoryId=d.CategoryId WHERE c.CompanyId=@CompanyId
            )
            SELECT CASE WHEN EXISTS(SELECT 1 FROM Descendants WHERE CategoryId=@ParentId) THEN 1 ELSE 0 END
            OPTION(MAXRECURSION 100);
            """;
        if(input.ParentCategoryId is Guid parent)
        {
            await using var check=new SqlCommand(cycle,cn); G(check,"@CompanyId",companyId); G(check,"@CategoryId",categoryId); G(check,"@ParentId",parent);
            if(Convert.ToInt32(await check.ExecuteScalarAsync(ct))==1) return Results.BadRequest(new{error="لا يمكن جعل أحد التصنيفات الفرعية أبًا للتصنيف الحالي."});
        }
        const string sql="""
            UPDATE c SET ParentCategoryId=@ParentId,Code=@Code,Name=@Name
            FROM pos.Categories c
            WHERE c.CompanyId=@CompanyId AND c.CategoryId=@CategoryId
              AND (@ParentId IS NULL OR EXISTS(SELECT 1 FROM pos.Categories p WHERE p.CompanyId=@CompanyId AND p.CategoryId=@ParentId AND p.IsActive=1));
            """;
        await using var cmd=new SqlCommand(sql,cn); G(cmd,"@CompanyId",companyId); G(cmd,"@CategoryId",categoryId);
        cmd.Parameters.Add("@ParentId",SqlDbType.UniqueIdentifier).Value=(object?)input.ParentCategoryId??DBNull.Value;
        N(cmd,"@Code",input.Code,40); N(cmd,"@Name",input.Name,150);
        try{return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.NoContent();}
        catch(SqlException ex) when(ex.Number is 2601 or 2627){return Conflict("كود التصنيف مستخدم داخل الشركة.");}
    }

    private static async Task<IResult> DeactivateCategory(Guid companyId, Guid categoryId, IConfiguration config, CancellationToken ct)
    {
        const string sql="""
            UPDATE pos.Categories SET IsActive=0 WHERE CompanyId=@CompanyId AND CategoryId=@CategoryId
            AND NOT EXISTS(SELECT 1 FROM pos.Categories WHERE CompanyId=@CompanyId AND ParentCategoryId=@CategoryId AND IsActive=1)
            AND NOT EXISTS(SELECT 1 FROM pos.Products WHERE CompanyId=@CompanyId AND CategoryId=@CategoryId AND IsActive=1);
            """;
        await using var cn=new SqlConnection(Cs(config)); await cn.OpenAsync(ct); await using var cmd=new SqlCommand(sql,cn);
        G(cmd,"@CompanyId",companyId); G(cmd,"@CategoryId",categoryId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        await using var exists=new SqlCommand("SELECT COUNT(*) FROM pos.Categories WHERE CompanyId=@CompanyId AND CategoryId=@CategoryId;",cn);
        G(exists,"@CompanyId",companyId); G(exists,"@CategoryId",categoryId);
        return Convert.ToInt32(await exists.ExecuteScalarAsync(ct))==0?Results.NotFound():Conflict("انقل التصنيفات الفرعية أو المنتجات النشطة أولًا.");
    }

    private static async Task<IResult> ListUnits(Guid companyId, IConfiguration config, CancellationToken ct)
    {
        const string sql="SELECT UnitId,Code,Name,DecimalPlaces,IsActive FROM pos.Units WHERE CompanyId=@CompanyId ORDER BY Name;";
        await using var cn=new SqlConnection(Cs(config)); await cn.OpenAsync(ct); await using var cmd=new SqlCommand(sql,cn); G(cmd,"@CompanyId",companyId);
        await using var rd=await cmd.ExecuteReaderAsync(ct); var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),code=rd.GetString(1),name=rd.GetString(2),decimalPlaces=rd.GetByte(3),isActive=rd.GetBoolean(4)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> CreateUnit(Guid companyId, UnitInput input, IConfiguration config, CancellationToken ct)
    {
        if(!Valid(input.Code,20)||!Valid(input.Name,80)||input.DecimalPlaces is <0 or >4)return Results.BadRequest(new{error="بيانات الوحدة غير صالحة؛ دقة الكمية من 0 إلى 4."});
        const string sql="INSERT pos.Units(CompanyId,Code,Name,DecimalPlaces) OUTPUT INSERTED.UnitId SELECT @CompanyId,@Code,@Name,@Places WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1);";
        await using var cn=new SqlConnection(Cs(config)); await cn.OpenAsync(ct); await using var cmd=new SqlCommand(sql,cn); G(cmd,"@CompanyId",companyId); N(cmd,"@Code",input.Code.ToUpperInvariant(),20); N(cmd,"@Name",input.Name,80); cmd.Parameters.Add("@Places",SqlDbType.TinyInt).Value=input.DecimalPlaces;
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/catalog/units/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex) when(ex.Number is 2601 or 2627){return Conflict("كود الوحدة مستخدم داخل الشركة.");}
    }
    private static async Task<IResult> UpdateUnit(Guid companyId,Guid unitId,UnitInput input,IConfiguration config,CancellationToken ct)
    {
        if(!Valid(input.Code,20)||!Valid(input.Name,80)||input.DecimalPlaces is <0 or >4)return Results.BadRequest(new{error="بيانات الوحدة غير صالحة."});
        const string sql="UPDATE pos.Units SET Code=@Code,Name=@Name,DecimalPlaces=@Places WHERE CompanyId=@CompanyId AND UnitId=@UnitId;";
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@UnitId",unitId);N(cmd,"@Code",input.Code.ToUpperInvariant(),20);N(cmd,"@Name",input.Name,80);cmd.Parameters.Add("@Places",SqlDbType.TinyInt).Value=input.DecimalPlaces;
        try{return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.NoContent();}catch(SqlException ex)when(ex.Number is 2601 or 2627){return Conflict("كود الوحدة مستخدم داخل الشركة.");}
    }
    private static async Task<IResult> DeactivateUnit(Guid companyId,Guid unitId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.Units SET IsActive=0 WHERE CompanyId=@CompanyId AND UnitId=@UnitId AND NOT EXISTS(SELECT 1 FROM pos.Products WHERE CompanyId=@CompanyId AND UnitId=@UnitId AND IsActive=1) AND NOT EXISTS(SELECT 1 FROM pos.ProductUnits WHERE CompanyId=@CompanyId AND UnitId=@UnitId AND IsActive=1);";
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@UnitId",unitId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        await using var check=new SqlCommand("SELECT COUNT(*) FROM pos.Units WHERE CompanyId=@CompanyId AND UnitId=@UnitId;",cn);G(check,"@CompanyId",companyId);G(check,"@UnitId",unitId);
        return Convert.ToInt32(await check.ExecuteScalarAsync(ct))==0?Results.NotFound():Conflict("لا يمكن إيقاف وحدة مستخدمة في منتجات نشطة.");
    }

    private static async Task<IResult> ListProducts(Guid companyId,string? search,Guid? categoryId,bool? active,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT p.ProductId,p.CategoryId,p.UnitId,p.TaxProfileId,p.Sku,p.Name,p.Description,p.ProductType,p.TrackInventory,p.IsActive,
                   u.Name,u.Code,
                   (SELECT TOP(1) b.Barcode FROM pos.ProductBarcodes b WHERE b.CompanyId=p.CompanyId AND b.ProductId=p.ProductId AND b.IsPrimary=1) PrimaryBarcode
            FROM pos.Products p INNER JOIN pos.Units u ON u.CompanyId=p.CompanyId AND u.UnitId=p.UnitId
            WHERE p.CompanyId=@CompanyId AND (@CategoryId IS NULL OR p.CategoryId=@CategoryId)
              AND (@Active IS NULL OR p.IsActive=@Active)
              AND (@Search IS NULL OR p.Sku LIKE @Like OR p.Name LIKE @Like OR EXISTS(SELECT 1 FROM pos.ProductBarcodes b WHERE b.CompanyId=p.CompanyId AND b.ProductId=p.ProductId AND b.Barcode LIKE @Like))
            ORDER BY p.Name;
            """;
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);
        cmd.Parameters.Add("@CategoryId",SqlDbType.UniqueIdentifier).Value=(object?)categoryId??DBNull.Value;
        cmd.Parameters.Add("@Active",SqlDbType.Bit).Value=(object?)active??DBNull.Value;
        cmd.Parameters.Add("@Search",SqlDbType.NVarChar,100).Value=string.IsNullOrWhiteSpace(search)?DBNull.Value:search.Trim();
        cmd.Parameters.Add("@Like",SqlDbType.NVarChar,202).Value=string.IsNullOrWhiteSpace(search)?DBNull.Value:"%"+search.Trim()+"%";
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),categoryId=rd.IsDBNull(1)?(Guid?)null:rd.GetGuid(1),unitId=rd.GetGuid(2),taxProfileId=rd.IsDBNull(3)?(Guid?)null:rd.GetGuid(3),sku=rd.GetString(4),name=rd.GetString(5),description=rd.IsDBNull(6)?null:rd.GetString(6),productType=rd.GetByte(7),trackInventory=rd.GetBoolean(8),isActive=rd.GetBoolean(9),unitName=rd.GetString(10),unitCode=rd.GetString(11),primaryBarcode=rd.IsDBNull(12)?null:rd.GetString(12)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> CreateProduct(Guid companyId,ProductInput input,IConfiguration config,CancellationToken ct)
    {
        var invalid=ValidateProduct(input);if(invalid is not null)return Results.BadRequest(new{error=invalid});
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        const string sql="""
            INSERT pos.Products(CompanyId,CategoryId,UnitId,TaxProfileId,Sku,Name,Description,ProductType,TrackInventory)
            OUTPUT INSERTED.ProductId
            SELECT @CompanyId,@CategoryId,@UnitId,@TaxProfileId,@Sku,@Name,@Description,@Type,@Track
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Units WHERE CompanyId=@CompanyId AND UnitId=@UnitId AND IsActive=1)
              AND (@CategoryId IS NULL OR EXISTS(SELECT 1 FROM pos.Categories WHERE CompanyId=@CompanyId AND CategoryId=@CategoryId AND IsActive=1))
              AND (@TaxProfileId IS NULL OR EXISTS(SELECT 1 FROM pos.TaxProfiles WHERE CompanyId=@CompanyId AND TaxProfileId=@TaxProfileId AND IsActive=1));
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);BindProduct(cmd,companyId,input);
        try{
            var value=await cmd.ExecuteScalarAsync(ct);if(value is not Guid id){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الشركة أو الوحدة أو التصنيف أو الضريبة غير موجودة أو غير نشطة."});}
            await using var baseUnit=new SqlCommand("INSERT pos.ProductUnits(CompanyId,ProductId,UnitId,ConversionToBase,IsBaseUnit) VALUES(@CompanyId,@ProductId,@UnitId,1,1);",cn,tx);
            G(baseUnit,"@CompanyId",companyId);G(baseUnit,"@ProductId",id);G(baseUnit,"@UnitId",input.UnitId);await baseUnit.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);return Results.Created($"/api/companies/{companyId}/catalog/products/{id}",new{id});
        }catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Conflict("كود SKU مستخدم داخل الشركة.");}
    }

    private static async Task<IResult> UpdateProduct(Guid companyId,Guid productId,ProductInput input,IConfiguration config,CancellationToken ct)
    {
        var invalid=ValidateProduct(input);if(invalid is not null)return Results.BadRequest(new{error=invalid});
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        const string currentUnitSql="SELECT UnitId FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId;";
        await using var currentUnit=new SqlCommand(currentUnitSql,cn,tx);G(currentUnit,"@CompanyId",companyId);G(currentUnit,"@ProductId",productId);
        var currentUnitValue=await currentUnit.ExecuteScalarAsync(ct);
        if(currentUnitValue is not Guid currentUnitId){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(currentUnitId!=input.UnitId){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تغيير الوحدة الأساسية بعد إنشاء المنتج؛ استخدم تحويلات الوحدات البديلة لتجنب تغيير معنى الأرصدة."});}
        const string sql="""
            UPDATE p SET CategoryId=@CategoryId,TaxProfileId=@TaxProfileId,Sku=@Sku,Name=@Name,Description=@Description,ProductType=@Type,TrackInventory=@Track
            FROM pos.Products p
            WHERE p.CompanyId=@CompanyId AND p.ProductId=@ProductId
              AND (@CategoryId IS NULL OR EXISTS(SELECT 1 FROM pos.Categories WHERE CompanyId=@CompanyId AND CategoryId=@CategoryId AND IsActive=1))
              AND (@TaxProfileId IS NULL OR EXISTS(SELECT 1 FROM pos.TaxProfiles WHERE CompanyId=@CompanyId AND TaxProfileId=@TaxProfileId AND IsActive=1));
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);BindProductFields(cmd,input);
        try{
            if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
            await tx.CommitAsync(ct);return Results.NoContent();
        }catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Conflict("كود SKU مستخدم داخل الشركة.");}
    }

    private static string? ValidateProduct(ProductInput p)
    {
        if(!Valid(p.Sku,60)||!Valid(p.Name,200)||p.Description?.Length>1000||p.ProductType is <1 or >3)return "بيانات المنتج غير صالحة.";
        if(p.UnitId==Guid.Empty)return "الوحدة الأساسية مطلوبة.";
        if(p.ProductType==1&&!p.TrackInventory)return "الصنف المخزني يجب أن يتتبع المخزون.";
        if(p.ProductType is 2 or 3 && p.TrackInventory)return "الخدمات والأصناف غير المخزنية لا تتتبع المخزون.";
        return null;
    }
    private static void BindProduct(SqlCommand c,Guid companyId,ProductInput p){G(c,"@CompanyId",companyId);BindProductFields(c,p);}
    private static void BindProductFields(SqlCommand c,ProductInput p)
    {
        c.Parameters.Add("@CategoryId",SqlDbType.UniqueIdentifier).Value=(object?)p.CategoryId??DBNull.Value;
        G(c,"@UnitId",p.UnitId);c.Parameters.Add("@TaxProfileId",SqlDbType.UniqueIdentifier).Value=(object?)p.TaxProfileId??DBNull.Value;
        N(c,"@Sku",p.Sku.ToUpperInvariant(),60);N(c,"@Name",p.Name,200);
        c.Parameters.Add("@Description",SqlDbType.NVarChar,1000).Value=(object?)p.Description??DBNull.Value;
        c.Parameters.Add("@Type",SqlDbType.TinyInt).Value=p.ProductType;c.Parameters.Add("@Track",SqlDbType.Bit).Value=p.TrackInventory;
    }
    private static async Task<IResult> DeactivateProduct(Guid companyId,Guid productId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            UPDATE p SET IsActive=0
            FROM pos.Products p
            WHERE p.CompanyId=@CompanyId AND p.ProductId=@ProductId
              AND NOT EXISTS(SELECT 1 FROM pos.StockBalances b WHERE b.CompanyId=p.CompanyId AND b.ProductId=p.ProductId AND b.QuantityOnHand<>0)
              AND NOT EXISTS(SELECT 1 FROM pos.StockDocumentLines l INNER JOIN pos.StockDocuments d ON d.CompanyId=l.CompanyId AND d.StockDocumentId=l.StockDocumentId WHERE l.CompanyId=p.CompanyId AND l.ProductId=p.ProductId AND d.Status=0)
              AND NOT EXISTS(SELECT 1 FROM pos.StockTransferLines l INNER JOIN pos.StockTransfers t ON t.CompanyId=l.CompanyId AND t.StockTransferId=l.StockTransferId WHERE l.CompanyId=p.CompanyId AND l.ProductId=p.ProductId AND t.Status=0)
              AND NOT EXISTS(SELECT 1 FROM pos.StockCountLines l INNER JOIN pos.StockCounts c ON c.CompanyId=l.CompanyId AND c.StockCountId=l.StockCountId WHERE l.CompanyId=p.CompanyId AND l.ProductId=p.ProductId AND c.Status IN (0,1))
              AND NOT EXISTS(SELECT 1 FROM pos.PurchaseInvoiceLines l INNER JOIN pos.PurchaseInvoices i ON i.CompanyId=l.CompanyId AND i.PurchaseInvoiceId=l.PurchaseInvoiceId WHERE l.CompanyId=p.CompanyId AND l.ProductId=p.ProductId AND i.Status=0)
              AND NOT EXISTS(SELECT 1 FROM pos.PurchaseReturnLines l INNER JOIN pos.PurchaseReturns r ON r.CompanyId=l.CompanyId AND r.PurchaseReturnId=l.PurchaseReturnId WHERE l.CompanyId=p.CompanyId AND l.ProductId=p.ProductId AND r.Status=0)
              AND NOT EXISTS(SELECT 1 FROM pos.SalesInvoiceLines l INNER JOIN pos.SalesInvoices i ON i.CompanyId=l.CompanyId AND i.SalesInvoiceId=l.SalesInvoiceId WHERE l.CompanyId=p.CompanyId AND l.ProductId=p.ProductId AND i.DocumentStatus=0)
              AND NOT EXISTS(SELECT 1 FROM pos.SalesReturnLines l INNER JOIN pos.SalesReturns r ON r.CompanyId=l.CompanyId AND r.SalesReturnId=l.SalesReturnId WHERE l.CompanyId=p.CompanyId AND l.ProductId=p.ProductId AND r.Status=0);
            """;
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        await using var exists=new SqlCommand("SELECT COUNT(*) FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId;",cn);G(exists,"@CompanyId",companyId);G(exists,"@ProductId",productId);
        return Convert.ToInt32(await exists.ExecuteScalarAsync(ct))==0?Results.NotFound():Conflict("لا يمكن إيقاف منتج له رصيد مخزني أو مستند/جرد مسودة أو مقدم.");
    }

    private static async Task<IResult> ListBarcodes(Guid companyId,Guid productId,IConfiguration config,CancellationToken ct)
    {
        const string sql="SELECT ProductBarcodeId,Barcode,IsPrimary FROM pos.ProductBarcodes WHERE CompanyId=@CompanyId AND ProductId=@ProductId ORDER BY IsPrimary DESC,Barcode;";
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),barcode=rd.GetString(1),isPrimary=rd.GetBoolean(2)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> AddBarcode(Guid companyId,Guid productId,BarcodeInput input,IConfiguration config,CancellationToken ct)
    {
        if(!Valid(input.Barcode,80))return Results.BadRequest(new{error="الباركود مطلوب وبحد أقصى 80 حرفًا."});
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        try{
            if(input.IsPrimary){await using var clear=new SqlCommand("UPDATE pos.ProductBarcodes SET IsPrimary=0 WHERE CompanyId=@CompanyId AND ProductId=@ProductId;",cn,tx);G(clear,"@CompanyId",companyId);G(clear,"@ProductId",productId);await clear.ExecuteNonQueryAsync(ct);}
            const string sql="INSERT pos.ProductBarcodes(CompanyId,ProductId,Barcode,IsPrimary) SELECT @CompanyId,@ProductId,@Barcode,@Primary WHERE EXISTS(SELECT 1 FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId AND IsActive=1); SELECT CAST(SCOPE_IDENTITY() AS bigint);";
            await using var cmd=new SqlCommand(sql,cn,tx);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);N(cmd,"@Barcode",input.Barcode,80);cmd.Parameters.Add("@Primary",SqlDbType.Bit).Value=input.IsPrimary;
            // ProductBarcodeId is a GUID; retrieve it with OUTPUT rather than identity.
            cmd.CommandText="INSERT pos.ProductBarcodes(CompanyId,ProductId,Barcode,IsPrimary) OUTPUT INSERTED.ProductBarcodeId SELECT @CompanyId,@ProductId,@Barcode,@Primary WHERE EXISTS(SELECT 1 FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId AND IsActive=1);";
            var value=await cmd.ExecuteScalarAsync(ct);if(value is not Guid id){await tx.RollbackAsync(ct);return Results.NotFound();}
            await tx.CommitAsync(ct);return Results.Created($"/api/companies/{companyId}/catalog/products/{productId}/barcodes/{id}",new{id});
        }catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Conflict("هذا الباركود مسجل بالفعل داخل الشركة.");}
    }
    private static async Task<IResult> DeleteBarcode(Guid companyId,Guid productId,Guid barcodeId,IConfiguration config,CancellationToken ct)
    {
        const string sql="DELETE pos.ProductBarcodes WHERE CompanyId=@CompanyId AND ProductId=@ProductId AND ProductBarcodeId=@BarcodeId AND IsPrimary=0;";
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);G(cmd,"@BarcodeId",barcodeId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن حذف الباركود الأساسي؛ عيّن باركودًا أساسيًا آخر أولًا."});
    }

    private static async Task<IResult> ListProductUnits(Guid companyId,Guid productId,IConfiguration config,CancellationToken ct)
    {
        const string sql="SELECT pu.ProductUnitId,pu.UnitId,u.Code,u.Name,pu.ConversionToBase,pu.IsBaseUnit,pu.IsActive FROM pos.ProductUnits pu INNER JOIN pos.Units u ON u.CompanyId=pu.CompanyId AND u.UnitId=pu.UnitId WHERE pu.CompanyId=@CompanyId AND pu.ProductId=@ProductId ORDER BY pu.IsBaseUnit DESC,u.Name;";
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),unitId=rd.GetGuid(1),code=rd.GetString(2),name=rd.GetString(3),conversionToBase=rd.GetDecimal(4),isBaseUnit=rd.GetBoolean(5),isActive=rd.GetBoolean(6)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> AddProductUnit(Guid companyId,Guid productId,ProductUnitInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.ConversionToBase<=0||input.ConversionToBase>1000000000m)return Results.BadRequest(new{error="معامل التحويل يجب أن يكون أكبر من صفر."});
        const string sql="INSERT pos.ProductUnits(CompanyId,ProductId,UnitId,ConversionToBase) SELECT @CompanyId,@ProductId,@UnitId,@Factor WHERE EXISTS(SELECT 1 FROM pos.Products p INNER JOIN pos.Units u ON u.CompanyId=p.CompanyId WHERE p.CompanyId=@CompanyId AND p.ProductId=@ProductId AND p.IsActive=1 AND u.UnitId=@UnitId AND u.IsActive=1);";
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);G(cmd,"@UnitId",input.UnitId);cmd.Parameters.Add("@Factor",SqlDbType.Decimal).Value=input.ConversionToBase;cmd.Parameters["@Factor"].Precision=19;cmd.Parameters["@Factor"].Scale=6;
        try{return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.Created($"/api/companies/{companyId}/catalog/products/{productId}/units",new{input.UnitId});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Conflict("هذه الوحدة مسجلة بالفعل لهذا المنتج.");}
    }
    private static async Task<IResult> UpdateProductUnit(Guid companyId,Guid productId,Guid productUnitId,ProductUnitInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.ConversionToBase<=0||input.ConversionToBase>1000000000m)return Results.BadRequest(new{error="معامل التحويل يجب أن يكون أكبر من صفر."});
        const string sql="UPDATE pos.ProductUnits SET ConversionToBase=@Factor WHERE CompanyId=@CompanyId AND ProductId=@ProductId AND ProductUnitId=@ProductUnitId AND IsBaseUnit=0 AND IsActive=1 AND EXISTS(SELECT 1 FROM pos.Units WHERE CompanyId=@CompanyId AND UnitId=pos.ProductUnits.UnitId AND IsActive=1);";
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);G(cmd,"@ProductUnitId",productUnitId);cmd.Parameters.Add("@Factor",SqlDbType.Decimal).Value=input.ConversionToBase;cmd.Parameters["@Factor"].Precision=19;cmd.Parameters["@Factor"].Scale=6;
        return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.NoContent();
    }
    private static async Task<IResult> DeleteProductUnit(Guid companyId,Guid productId,Guid productUnitId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.ProductUnits SET IsActive=0 WHERE CompanyId=@CompanyId AND ProductId=@ProductId AND ProductUnitId=@ProductUnitId AND IsBaseUnit=0;";
        await using var cn=new SqlConnection(Cs(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);G(cmd,"@CompanyId",companyId);G(cmd,"@ProductId",productId);G(cmd,"@ProductUnitId",productUnitId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن إيقاف الوحدة الأساسية."});
    }
}

public sealed record CategoryInput(string Code,string Name,Guid? ParentCategoryId);
public sealed record UnitInput(string Code,string Name,byte DecimalPlaces);
public sealed record ProductInput(Guid? CategoryId,Guid UnitId,Guid? TaxProfileId,string Sku,string Name,string? Description,byte ProductType,bool TrackInventory);
public sealed record BarcodeInput(string Barcode,bool IsPrimary);
public sealed record ProductUnitInput(Guid UnitId,decimal ConversionToBase);
