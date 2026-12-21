using System.Data;
using Microsoft.Data.SqlClient;

public static class StockDocumentEndpoints
{
    public static IEndpointRouteBuilder MapStockDocumentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var documents = endpoints.MapGroup("/api/companies/{companyId:guid}/branches/{branchId:guid}/warehouses/{warehouseId:guid}/stock-documents");
        documents.MapGet("", ListDocuments);
        documents.MapPost("", CreateDocument);
        documents.MapGet("/{documentId:guid}/lines", ListLines);
        documents.MapPost("/{documentId:guid}/lines", AddLine);
        documents.MapPut("/{documentId:guid}/lines/{lineId:guid}", UpdateLine);
        documents.MapDelete("/{documentId:guid}/lines/{lineId:guid}", DeleteLine);
        documents.MapPost("/{documentId:guid}/post", PostDocument);
        documents.MapDelete("/{documentId:guid}", CancelDocument);

        endpoints.MapGet("/api/companies/{companyId:guid}/branches/{branchId:guid}/warehouses/{warehouseId:guid}/stock-balances", ListBalances);
        endpoints.MapGet("/api/companies/{companyId:guid}/branches/{branchId:guid}/warehouses/{warehouseId:guid}/stock-movements", ListMovements);
        return endpoints;
    }

    private static async Task<IResult> ListDocuments(Guid companyId,Guid branchId,Guid warehouseId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT StockDocumentId,DocumentNo,DocumentType,Status,BusinessDate,OccurredAtUtc,Notes,CreatedAtUtc,PostedAtUtc
            FROM pos.StockDocuments WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId
            ORDER BY CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),documentNo=rd.GetString(1),documentType=rd.GetByte(2),status=rd.GetByte(3),businessDate=rd.GetDateTime(4),occurredAtUtc=rd.GetDateTime(5),notes=rd.IsDBNull(6)?null:rd.GetString(6),createdAtUtc=rd.GetDateTime(7),postedAtUtc=rd.IsDBNull(8)?(DateTime?)null:rd.GetDateTime(8)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> CreateDocument(Guid companyId,Guid branchId,Guid warehouseId,StockDocumentInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.DocumentType is <1 or >2||!InventoryData.Valid(input.DocumentNo,50)||input.IdempotencyKey?.Trim().Length>100||input.Notes?.Length>500)
            return Results.BadRequest(new{error="بيانات مستند المخزون غير صالحة."});
        var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        var occurred=input.OccurredAtUtc==default?DateTime.UtcNow:input.OccurredAtUtc.ToUniversalTime();
        const string sql="""
            INSERT pos.StockDocuments(CompanyId,BranchId,WarehouseId,DocumentType,DocumentNo,BusinessDate,OccurredAtUtc,Notes,IdempotencyKey)
            OUTPUT INSERTED.StockDocumentId
            SELECT @CompanyId,@BranchId,@WarehouseId,@Type,@DocumentNo,@BusinessDate,@OccurredAtUtc,@Notes,@Key
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND IsActive=1);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);
        cmd.Parameters.Add("@Type",SqlDbType.TinyInt).Value=input.DocumentType;
        InventoryData.AddText(cmd,"@DocumentNo",input.DocumentNo,50);
        cmd.Parameters.Add("@BusinessDate",SqlDbType.Date).Value=input.BusinessDate.ToDateTime(TimeOnly.MinValue);
        cmd.Parameters.Add("@OccurredAtUtc",SqlDbType.DateTime2).Value=occurred;
        cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;
        InventoryData.AddText(cmd,"@Key",key,100);
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/branches/{branchId}/warehouses/{warehouseId}/stock-documents/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="رقم المستند أو مفتاح التكرار مستخدم بالفعل داخل الشركة."});}
    }

    private static async Task<IResult> ListLines(Guid companyId,Guid branchId,Guid warehouseId,Guid documentId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT l.StockDocumentLineId,l.LineNumber,l.ProductId,p.Sku,p.Name,l.UnitId,u.Name,l.Quantity,
                   l.ConversionToBaseSnapshot,l.BaseQuantity,l.UnitCost,l.LineCost,l.DescriptionSnapshot
            FROM pos.StockDocumentLines l
            INNER JOIN pos.StockDocuments d ON d.CompanyId=l.CompanyId AND d.StockDocumentId=l.StockDocumentId
            INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=l.CompanyId AND u.UnitId=l.UnitId
            WHERE d.CompanyId=@CompanyId AND d.BranchId=@BranchId AND d.WarehouseId=@WarehouseId AND d.StockDocumentId=@DocumentId
            ORDER BY l.LineNumber;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);InventoryData.AddGuid(cmd,"@DocumentId",documentId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),lineNumber=rd.GetInt32(1),productId=rd.GetGuid(2),sku=rd.GetString(3),productName=rd.GetString(4),unitId=rd.GetGuid(5),unitName=rd.GetString(6),quantity=rd.GetDecimal(7),conversionToBase=rd.GetDecimal(8),baseQuantity=rd.GetDecimal(9),unitCost=rd.IsDBNull(10)?(decimal?)null:rd.GetDecimal(10),lineCost=rd.IsDBNull(11)?(decimal?)null:rd.GetDecimal(11),description=rd.IsDBNull(12)?null:rd.GetString(12)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> AddLine(Guid companyId,Guid branchId,Guid warehouseId,Guid documentId,StockDocumentLineInput input,IConfiguration config,CancellationToken ct)
    {
        var validation=ValidateLine(input);if(validation is not null)return Results.BadRequest(new{error=validation});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);
        await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadDraftHeader(cn,tx,companyId,branchId,warehouseId,documentId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل سطور مستند غير مسودة."});}
        if((header.Value.Type==1&&input.UnitCost is null)||(header.Value.Type==2&&input.UnitCost is not null)){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="تكلفة الوحدة مطلوبة للإضافة فقط، ولا تُدخل في مستند الصرف."});}
        var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId,input.UnitId,ct);
        if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة، أو المنتج لا يتتبع المخزون."});}
        var baseQuantity=InventoryData.RoundQuantity(input.Quantity*unit.ConversionToBase,unit.BaseDecimalPlaces);
        if(baseQuantity<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        const string sql="""
            INSERT pos.StockDocumentLines(CompanyId,StockDocumentId,LineNumber,ProductId,UnitId,Quantity,ConversionToBaseSnapshot,BaseQuantity,UnitCost,LineCost,DescriptionSnapshot)
            OUTPUT INSERTED.StockDocumentLineId
            SELECT @CompanyId,@DocumentId,COALESCE(MAX(LineNumber),0)+1,@ProductId,@UnitId,@Quantity,@Factor,@BaseQuantity,@UnitCost,@LineCost,@Description
            FROM pos.StockDocumentLines WHERE CompanyId=@CompanyId AND StockDocumentId=@DocumentId;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@DocumentId",documentId);InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);InventoryData.AddGuid(cmd,"@UnitId",input.UnitId);
        InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);InventoryData.AddDecimal(cmd,"@Factor",unit.ConversionToBase,19,6);InventoryData.AddDecimal(cmd,"@BaseQuantity",baseQuantity);
        var unitCostParameter=cmd.Parameters.Add("@UnitCost",SqlDbType.Decimal);
        unitCostParameter.Precision=19;unitCostParameter.Scale=4;unitCostParameter.Value=(object?)input.UnitCost??DBNull.Value;
        cmd.Parameters.Add("@LineCost",SqlDbType.Decimal).Value=input.UnitCost is decimal unitCost?InventoryData.RoundCost(input.Quantity*unitCost):DBNull.Value;
        cmd.Parameters["@LineCost"].Precision=19;cmd.Parameters["@LineCost"].Scale=4;
        cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??unit.ProductName;
        var id=(Guid)(await cmd.ExecuteScalarAsync(ct))!;await tx.CommitAsync(ct);
        return Results.Created($"/api/companies/{companyId}/branches/{branchId}/warehouses/{warehouseId}/stock-documents/{documentId}/lines/{id}",new{id,baseQuantity,conversionToBase=unit.ConversionToBase});
    }

    private static async Task<IResult> UpdateLine(Guid companyId,Guid branchId,Guid warehouseId,Guid documentId,Guid lineId,StockDocumentLineInput input,IConfiguration config,CancellationToken ct)
    {
        var validation=ValidateLine(input);if(validation is not null)return Results.BadRequest(new{error=validation});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadDraftHeader(cn,tx,companyId,branchId,warehouseId,documentId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل سطور مستند غير مسودة."});}
        if((header.Value.Type==1&&input.UnitCost is null)||(header.Value.Type==2&&input.UnitCost is not null)){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="تكلفة الوحدة مطلوبة للإضافة فقط، ولا تُدخل في مستند الصرف."});}
        var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId,input.UnitId,ct);
        if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة، أو المنتج لا يتتبع المخزون."});}
        var baseQuantity=InventoryData.RoundQuantity(input.Quantity*unit.ConversionToBase,unit.BaseDecimalPlaces);
        if(baseQuantity<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        const string sql="""
            UPDATE pos.StockDocumentLines SET ProductId=@ProductId,UnitId=@UnitId,Quantity=@Quantity,
                ConversionToBaseSnapshot=@Factor,BaseQuantity=@BaseQuantity,UnitCost=@UnitCost,LineCost=@LineCost,DescriptionSnapshot=@Description
            WHERE CompanyId=@CompanyId AND StockDocumentId=@DocumentId AND StockDocumentLineId=@LineId;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@DocumentId",documentId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);InventoryData.AddGuid(cmd,"@UnitId",input.UnitId);InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);
        InventoryData.AddDecimal(cmd,"@Factor",unit.ConversionToBase,19,6);InventoryData.AddDecimal(cmd,"@BaseQuantity",baseQuantity);
        var cost=cmd.Parameters.Add("@UnitCost",SqlDbType.Decimal);cost.Precision=19;cost.Scale=4;cost.Value=(object?)input.UnitCost??DBNull.Value;
        var lineCost=cmd.Parameters.Add("@LineCost",SqlDbType.Decimal);lineCost.Precision=19;lineCost.Scale=4;lineCost.Value=input.UnitCost is decimal uc?InventoryData.RoundCost(input.Quantity*uc):DBNull.Value;
        cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??unit.ProductName;
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> DeleteLine(Guid companyId,Guid branchId,Guid warehouseId,Guid documentId,Guid lineId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        var header=await ReadDraftHeader(cn,tx,companyId,branchId,warehouseId,documentId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن حذف سطور مستند غير مسودة."});}
        await using var cmd=new SqlCommand("DELETE pos.StockDocumentLines WHERE CompanyId=@CompanyId AND StockDocumentId=@DocumentId AND StockDocumentLineId=@LineId;",cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@DocumentId",documentId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> PostDocument(Guid companyId,Guid branchId,Guid warehouseId,Guid documentId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);
        await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        const string headerSql="""
            SELECT DocumentType,Status,OccurredAtUtc
            FROM pos.StockDocuments WITH (UPDLOCK,HOLDLOCK)
            WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND StockDocumentId=@DocumentId;
            """;
        await using var headerCmd=new SqlCommand(headerSql,cn,tx);InventoryData.AddGuid(headerCmd,"@CompanyId",companyId);InventoryData.AddGuid(headerCmd,"@BranchId",branchId);InventoryData.AddGuid(headerCmd,"@WarehouseId",warehouseId);InventoryData.AddGuid(headerCmd,"@DocumentId",documentId);
        byte type;byte status;DateTime occurred;
        await using(var rd=await headerCmd.ExecuteReaderAsync(ct))
        {
            if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.NotFound();}
            type=rd.GetByte(0);status=rd.GetByte(1);occurred=DateTime.SpecifyKind(rd.GetDateTime(2),DateTimeKind.Utc);
        }
        if(status==1){await tx.RollbackAsync(ct);return Results.NoContent();}
        if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="المستند ليس في حالة مسودة."});}
        await using(var activeWarehouse=new SqlCommand("""
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM pos.Companies c
                INNER JOIN pos.Branches b ON b.CompanyId=c.CompanyId
                INNER JOIN pos.Warehouses w ON w.CompanyId=b.CompanyId AND w.BranchId=b.BranchId
                WHERE c.CompanyId=@CompanyId AND c.IsActive=1 AND b.BranchId=@BranchId AND b.IsActive=1
                  AND w.WarehouseId=@WarehouseId AND w.IsActive=1
            ) THEN 1 ELSE 0 END;
            """,cn,tx))
        {
            InventoryData.AddGuid(activeWarehouse,"@CompanyId",companyId);InventoryData.AddGuid(activeWarehouse,"@BranchId",branchId);InventoryData.AddGuid(activeWarehouse,"@WarehouseId",warehouseId);
            if(Convert.ToInt32(await activeWarehouse.ExecuteScalarAsync(ct))!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="الشركة أو الفرع أو المخزن غير نشط."});}
        }
        if(await InventoryData.IsWarehouseCountLockedAsync(cn,tx,companyId,warehouseId,ct)){await tx.RollbackAsync(ct);return Results.Conflict(new{error="المخزن مقفل بسبب جرد مقدم؛ اعتمد الجرد أو ألغِه أولًا."});}
        const string linesSql="SELECT StockDocumentLineId,ProductId,BaseQuantity,ConversionToBaseSnapshot,UnitCost FROM pos.StockDocumentLines WHERE CompanyId=@CompanyId AND StockDocumentId=@DocumentId ORDER BY LineNumber;";
        await using var linesCmd=new SqlCommand(linesSql,cn,tx);InventoryData.AddGuid(linesCmd,"@CompanyId",companyId);InventoryData.AddGuid(linesCmd,"@DocumentId",documentId);
        var lines=new List<StockPostingLine>();
        await using(var rd=await linesCmd.ExecuteReaderAsync(ct))
            while(await rd.ReadAsync(ct))lines.Add(new StockPostingLine(rd.GetGuid(0),rd.GetGuid(1),rd.GetDecimal(2),rd.GetDecimal(3),rd.IsDBNull(4)?null:rd.GetDecimal(4)));
        if(lines.Count==0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن ترحيل مستند بدون سطور."});}
        try
        {
            foreach(var line in lines)
            {
                const string productSql="SELECT TrackInventory,IsActive FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId;";
                await using var productCmd=new SqlCommand(productSql,cn,tx);InventoryData.AddGuid(productCmd,"@CompanyId",companyId);InventoryData.AddGuid(productCmd,"@ProductId",line.ProductId);
                await using var productReader=await productCmd.ExecuteReaderAsync(ct);
                if(!await productReader.ReadAsync(ct)||!productReader.GetBoolean(0)||!productReader.GetBoolean(1))
                    throw new InventoryRuleException("أحد المنتجات لم يعد نشطًا أو لا يتتبع المخزون.");
                await productReader.DisposeAsync();

                var balance=await InventoryData.LockBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,ct);
                decimal newQuantity;decimal newAverage;decimal movementCost;decimal delta;byte movementType;
                if(type==1)
                {
                    if(line.UnitCost is null)throw new InventoryRuleException("تكلفة سطر الإضافة غير موجودة.");
                    movementCost=InventoryData.RoundCost(line.UnitCost.Value/line.ConversionToBase);
                    newQuantity=balance.QuantityOnHand+line.BaseQuantity;
                    var totalCost=(balance.QuantityOnHand*balance.AverageUnitCost)+(line.BaseQuantity*movementCost);
                    newAverage=newQuantity==0?0:InventoryData.RoundCost(totalCost/newQuantity);
                    delta=line.BaseQuantity;movementType=1;
                }
                else
                {
                    if(balance.QuantityOnHand<line.BaseQuantity)throw new InventoryRuleException($"الرصيد غير كافٍ للمنتج {line.ProductId}. المتاح {balance.QuantityOnHand} والمطلوب {line.BaseQuantity}.");
                    movementCost=balance.AverageUnitCost;
                    newQuantity=balance.QuantityOnHand-line.BaseQuantity;
                    newAverage=newQuantity==0?0:balance.AverageUnitCost;
                    delta=-line.BaseQuantity;movementType=2;
                }
                await InventoryData.SaveBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,newQuantity,newAverage,ct);
                await InventoryData.InsertMovementAsync(cn,tx,companyId,branchId,warehouseId,line.ProductId,movementType,delta,movementCost,documentId,type,occurred,$"{documentId:N}:{line.LineId:N}",ct);
            }
            await using var post=new SqlCommand("UPDATE pos.StockDocuments SET Status=1,PostedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND StockDocumentId=@DocumentId AND Status=0;",cn,tx);
            InventoryData.AddGuid(post,"@CompanyId",companyId);InventoryData.AddGuid(post,"@DocumentId",documentId);
            if(await post.ExecuteNonQueryAsync(ct)!=1)throw new InventoryRuleException("تعذر تغيير حالة المستند؛ ربما تم ترحيله في طلب آخر.");
            await tx.CommitAsync(ct);return Results.NoContent();
        }
        catch(InventoryRuleException ex){await tx.RollbackAsync(ct);return Results.Conflict(new{error=ex.Message});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تم تسجيل حركة مرتبطة بهذا المستند مسبقًا؛ راجع حالة المستند."});}
    }

    private static async Task<IResult> CancelDocument(Guid companyId,Guid branchId,Guid warehouseId,Guid documentId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.StockDocuments SET Status=2 WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND StockDocumentId=@DocumentId AND Status=0;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);InventoryData.AddGuid(cmd,"@DocumentId",documentId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن إلغاء المستند؛ قد لا يكون مسودة أو أنه غير موجود."});
    }

    private static async Task<IResult> ListBalances(Guid companyId,Guid branchId,Guid warehouseId,string? search,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT b.ProductId,p.Sku,p.Name,u.Name,b.QuantityOnHand,b.AverageUnitCost,b.UpdatedAtUtc
            FROM pos.StockBalances b
            INNER JOIN pos.Warehouses w ON w.CompanyId=b.CompanyId AND w.WarehouseId=b.WarehouseId AND w.BranchId=@BranchId
            INNER JOIN pos.Products p ON p.CompanyId=b.CompanyId AND p.ProductId=b.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=p.CompanyId AND u.UnitId=p.UnitId
            WHERE b.CompanyId=@CompanyId AND b.WarehouseId=@WarehouseId
              AND (@Search IS NULL OR p.Sku LIKE @Like OR p.Name LIKE @Like)
            ORDER BY p.Name;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);
        cmd.Parameters.Add("@Search",SqlDbType.NVarChar,100).Value=string.IsNullOrWhiteSpace(search)?DBNull.Value:search.Trim();
        cmd.Parameters.Add("@Like",SqlDbType.NVarChar,202).Value=string.IsNullOrWhiteSpace(search)?DBNull.Value:"%"+search.Trim()+"%";
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{productId=rd.GetGuid(0),sku=rd.GetString(1),productName=rd.GetString(2),baseUnit=rd.GetString(3),quantityOnHand=rd.GetDecimal(4),averageUnitCost=rd.GetDecimal(5),inventoryValue=InventoryData.RoundCost(rd.GetDecimal(4)*rd.GetDecimal(5)),updatedAtUtc=rd.GetDateTime(6)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> ListMovements(Guid companyId,Guid branchId,Guid warehouseId,Guid? productId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT m.StockMovementId,m.ProductId,p.Sku,p.Name,m.MovementType,m.QuantityDelta,m.UnitCost,m.SourceDocumentType,m.SourceDocumentId,m.OccurredAtUtc,m.CreatedAtUtc
            FROM pos.StockMovements m
            INNER JOIN pos.Warehouses w ON w.CompanyId=m.CompanyId AND w.WarehouseId=m.WarehouseId AND w.BranchId=@BranchId
            INNER JOIN pos.Products p ON p.CompanyId=m.CompanyId AND p.ProductId=m.ProductId
            WHERE m.CompanyId=@CompanyId AND m.WarehouseId=@WarehouseId AND (@ProductId IS NULL OR m.ProductId=@ProductId)
            ORDER BY m.OccurredAtUtc DESC,m.CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);
        cmd.Parameters.Add("@ProductId",SqlDbType.UniqueIdentifier).Value=(object?)productId??DBNull.Value;
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),productId=rd.GetGuid(1),sku=rd.GetString(2),productName=rd.GetString(3),movementType=rd.GetByte(4),quantityDelta=rd.GetDecimal(5),unitCost=rd.IsDBNull(6)?(decimal?)null:rd.GetDecimal(6),sourceDocumentType=rd.IsDBNull(7)?(byte?)null:rd.GetByte(7),sourceDocumentId=rd.IsDBNull(8)?(Guid?)null:rd.GetGuid(8),occurredAtUtc=rd.GetDateTime(9),createdAtUtc=rd.GetDateTime(10)});
        return Results.Ok(rows);
    }

    private static async Task<(byte Type,byte Status)?> ReadDraftHeader(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid branchId,Guid warehouseId,Guid documentId,CancellationToken ct)
    {
        const string sql="SELECT DocumentType,Status FROM pos.StockDocuments WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND StockDocumentId=@DocumentId;";
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);InventoryData.AddGuid(cmd,"@DocumentId",documentId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);return await rd.ReadAsync(ct)?(rd.GetByte(0),rd.GetByte(1)):null;
    }
    private static string? ValidateLine(StockDocumentLineInput input)
    {
        if(input.ProductId==Guid.Empty||input.UnitId==Guid.Empty||input.Quantity<=0||input.Quantity>999999999999999m)return "المنتج والوحدة والكمية يجب أن تكون صالحة وأكبر من صفر.";
        if(input.UnitCost is decimal cost&&cost<0)return "تكلفة الوحدة لا يمكن أن تكون سالبة.";
        if(input.Description?.Length>200)return "وصف السطر أطول من المسموح.";
        return null;
    }
}

public sealed record StockDocumentInput(byte DocumentType,string DocumentNo,DateOnly BusinessDate,DateTime OccurredAtUtc,string? Notes,string? IdempotencyKey);
public sealed record StockDocumentLineInput(Guid ProductId,Guid UnitId,decimal Quantity,decimal? UnitCost,string? Description);
internal sealed record StockPostingLine(Guid LineId,Guid ProductId,decimal BaseQuantity,decimal ConversionToBase,decimal? UnitCost);
public sealed class InventoryRuleException(string message):Exception(message);
