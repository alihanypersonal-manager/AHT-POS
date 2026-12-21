using System.Data;
using Microsoft.Data.SqlClient;

public static class StockCountEndpoints
{
    public static IEndpointRouteBuilder MapStockCountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var counts=endpoints.MapGroup("/api/companies/{companyId:guid}/branches/{branchId:guid}/warehouses/{warehouseId:guid}/stock-counts");
        counts.MapGet("",ListCounts);
        counts.MapPost("",CreateCount);
        counts.MapGet("/{countId:guid}/lines",ListLines);
        counts.MapPost("/{countId:guid}/lines",AddLine);
        counts.MapPut("/{countId:guid}/lines/{lineId:guid}",SetCountedQuantity);
        counts.MapDelete("/{countId:guid}/lines/{lineId:guid}",DeleteLine);
        counts.MapPost("/{countId:guid}/submit",SubmitCount);
        counts.MapPost("/{countId:guid}/approve",ApproveCount);
        counts.MapDelete("/{countId:guid}",CancelCount);
        return endpoints;
    }

    private static async Task<IResult> ListCounts(Guid companyId,Guid branchId,Guid warehouseId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT StockCountId,DocumentNo,Status,BusinessDate,SnapshotAtUtc,SubmittedAtUtc,ApprovedAtUtc,Notes,CreatedAtUtc
            FROM pos.StockCounts WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId
            ORDER BY CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),documentNo=rd.GetString(1),status=rd.GetByte(2),businessDate=rd.GetDateTime(3),snapshotAtUtc=rd.IsDBNull(4)?(DateTime?)null:rd.GetDateTime(4),submittedAtUtc=rd.IsDBNull(5)?(DateTime?)null:rd.GetDateTime(5),approvedAtUtc=rd.IsDBNull(6)?(DateTime?)null:rd.GetDateTime(6),notes=rd.IsDBNull(7)?null:rd.GetString(7),createdAtUtc=rd.GetDateTime(8)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> CreateCount(Guid companyId,Guid branchId,Guid warehouseId,StockCountInput input,IConfiguration config,CancellationToken ct)
    {
        if(!InventoryData.Valid(input.DocumentNo,50)||input.Notes?.Length>500||input.IdempotencyKey?.Trim().Length>100)return Results.BadRequest(new{error="بيانات الجرد غير صالحة."});
        var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        const string sql="""
            INSERT pos.StockCounts(CompanyId,BranchId,WarehouseId,DocumentNo,BusinessDate,Notes,IdempotencyKey)
            OUTPUT INSERTED.StockCountId
            SELECT @CompanyId,@BranchId,@WarehouseId,@DocumentNo,@BusinessDate,@Notes,@Key
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND IsActive=1);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);InventoryData.AddText(cmd,"@DocumentNo",input.DocumentNo,50);
        cmd.Parameters.Add("@BusinessDate",SqlDbType.Date).Value=input.BusinessDate.ToDateTime(TimeOnly.MinValue);cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;InventoryData.AddText(cmd,"@Key",key,100);
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/branches/{branchId}/warehouses/{warehouseId}/stock-counts/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="رقم الجرد أو مفتاح التكرار مستخدم بالفعل."});}
    }

    private static async Task<IResult> ListLines(Guid companyId,Guid branchId,Guid warehouseId,Guid countId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT l.StockCountLineId,l.ProductId,p.Sku,p.Name,u.Name,l.SystemQuantity,l.CountedQuantity,
                   l.AverageUnitCostSnapshot,l.IsCounted
            FROM pos.StockCountLines l
            INNER JOIN pos.StockCounts c ON c.CompanyId=l.CompanyId AND c.StockCountId=l.StockCountId
            INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=p.CompanyId AND u.UnitId=p.UnitId
            WHERE c.CompanyId=@CompanyId AND c.BranchId=@BranchId AND c.WarehouseId=@WarehouseId AND c.StockCountId=@CountId
            ORDER BY p.Name;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);InventoryData.AddGuid(cmd,"@CountId",countId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))
        {
            var counted=rd.IsDBNull(6)?(decimal?)null:rd.GetDecimal(6);var system=rd.GetDecimal(5);
            rows.Add(new{id=rd.GetGuid(0),productId=rd.GetGuid(1),sku=rd.GetString(2),productName=rd.GetString(3),baseUnit=rd.GetString(4),systemQuantity=system,countedQuantity=counted,variance=counted is decimal q?(decimal?)(q-system):null,averageUnitCostSnapshot=rd.GetDecimal(7),isCounted=rd.GetBoolean(8)});
        }
        return Results.Ok(rows);
    }

    private static async Task<IResult> AddLine(Guid companyId,Guid branchId,Guid warehouseId,Guid countId,StockCountLineInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.ProductId==Guid.Empty)return Results.BadRequest(new{error="المنتج مطلوب."});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,warehouseId,countId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن إضافة أصناف لجرد غير مسودة."});}
        await using var product=new SqlCommand("SELECT TrackInventory,IsActive FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId;",cn,tx);
        InventoryData.AddGuid(product,"@CompanyId",companyId);InventoryData.AddGuid(product,"@ProductId",input.ProductId);
        await using(var rd=await product.ExecuteReaderAsync(ct))
        {
            if(!await rd.ReadAsync(ct)||!rd.GetBoolean(0)||!rd.GetBoolean(1)){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج غير نشط أو لا يتتبع المخزون."});}
        }
        await using var cmd=new SqlCommand("INSERT pos.StockCountLines(CompanyId,StockCountId,ProductId) VALUES(@CompanyId,@CountId,@ProductId);",cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@CountId",countId);InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);
        try{await cmd.ExecuteNonQueryAsync(ct);await tx.CommitAsync(ct);return Results.Created($"/api/companies/{companyId}/branches/{branchId}/warehouses/{warehouseId}/stock-counts/{countId}/lines",new{input.ProductId});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Results.Conflict(new{error="المنتج مضاف بالفعل إلى هذا الجرد."});}
    }

    private static async Task<IResult> DeleteLine(Guid companyId,Guid branchId,Guid warehouseId,Guid countId,Guid lineId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,warehouseId,countId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن حذف سطور جرد غير مسودة."});}
        await using var cmd=new SqlCommand("DELETE pos.StockCountLines WHERE CompanyId=@CompanyId AND StockCountId=@CountId AND StockCountLineId=@LineId;",cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@CountId",countId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> SubmitCount(Guid companyId,Guid branchId,Guid warehouseId,Guid countId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,warehouseId,countId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status==1){await tx.RollbackAsync(ct);return Results.NoContent();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="الجرد ليس في حالة مسودة."});}
        const string lockSql="SELECT COUNT(*) FROM pos.StockCounts WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND WarehouseId=@WarehouseId AND Status=1;";
        await using(var lockCmd=new SqlCommand(lockSql,cn,tx)){InventoryData.AddGuid(lockCmd,"@CompanyId",companyId);InventoryData.AddGuid(lockCmd,"@WarehouseId",warehouseId);if(Convert.ToInt32(await lockCmd.ExecuteScalarAsync(ct))>0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="يوجد جرد مقدم آخر يقفل هذا المخزن."});}}
        const string activeSql="""
            SELECT CASE WHEN EXISTS(SELECT 1 FROM pos.Companies c INNER JOIN pos.Branches b ON b.CompanyId=c.CompanyId
              INNER JOIN pos.Warehouses w ON w.CompanyId=b.CompanyId AND w.BranchId=b.BranchId
              WHERE c.CompanyId=@CompanyId AND c.IsActive=1 AND b.BranchId=@BranchId AND b.IsActive=1 AND w.WarehouseId=@WarehouseId AND w.IsActive=1)
            THEN 1 ELSE 0 END;
            """;
        await using(var active=new SqlCommand(activeSql,cn,tx)){InventoryData.AddGuid(active,"@CompanyId",companyId);InventoryData.AddGuid(active,"@BranchId",branchId);InventoryData.AddGuid(active,"@WarehouseId",warehouseId);if(Convert.ToInt32(await active.ExecuteScalarAsync(ct))!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="الشركة أو الفرع أو المخزن غير نشط."});}}
        const string linesSql="SELECT StockCountLineId,ProductId FROM pos.StockCountLines WHERE CompanyId=@CompanyId AND StockCountId=@CountId;";
        await using var linesCmd=new SqlCommand(linesSql,cn,tx);InventoryData.AddGuid(linesCmd,"@CompanyId",companyId);InventoryData.AddGuid(linesCmd,"@CountId",countId);
        var lines=new List<(Guid LineId,Guid ProductId)>();await using(var rd=await linesCmd.ExecuteReaderAsync(ct))while(await rd.ReadAsync(ct))lines.Add((rd.GetGuid(0),rd.GetGuid(1)));
        if(lines.Count==0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="أضف منتجًا واحدًا على الأقل قبل تقديم الجرد."});}
        foreach(var line in lines)
        {
            var balance=await InventoryData.LockBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,ct);
            await using var update=new SqlCommand("UPDATE pos.StockCountLines SET SystemQuantity=@SystemQty,AverageUnitCostSnapshot=@AverageCost WHERE CompanyId=@CompanyId AND StockCountId=@CountId AND StockCountLineId=@LineId;",cn,tx);
            InventoryData.AddGuid(update,"@CompanyId",companyId);InventoryData.AddGuid(update,"@CountId",countId);InventoryData.AddGuid(update,"@LineId",line.LineId);
            InventoryData.AddDecimal(update,"@SystemQty",balance.QuantityOnHand);InventoryData.AddDecimal(update,"@AverageCost",balance.AverageUnitCost);
            await update.ExecuteNonQueryAsync(ct);
        }
        await using var submit=new SqlCommand("UPDATE pos.StockCounts SET Status=1,SnapshotAtUtc=SYSUTCDATETIME(),SubmittedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND StockCountId=@CountId AND Status=0;",cn,tx);
        InventoryData.AddGuid(submit,"@CompanyId",companyId);InventoryData.AddGuid(submit,"@CountId",countId);
        if(await submit.ExecuteNonQueryAsync(ct)!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تعذر تقديم الجرد."});}
        await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> SetCountedQuantity(Guid companyId,Guid branchId,Guid warehouseId,Guid countId,Guid lineId,CountedQuantityInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.CountedQuantity<0||input.CountedQuantity>999999999999999m)return Results.BadRequest(new{error="الكمية المعدودة يجب أن تكون صفرًا أو أكثر."});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,warehouseId,countId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="إدخال الكميات متاح بعد تقديم الجرد فقط."});}
        const string precisionSql="""
            SELECT u.DecimalPlaces
            FROM pos.StockCountLines l
            INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=p.CompanyId AND u.UnitId=p.UnitId
            WHERE l.CompanyId=@CompanyId AND l.StockCountId=@CountId AND l.StockCountLineId=@LineId;
            """;
        await using(var precisionCmd=new SqlCommand(precisionSql,cn,tx))
        {
            InventoryData.AddGuid(precisionCmd,"@CompanyId",companyId);InventoryData.AddGuid(precisionCmd,"@CountId",countId);InventoryData.AddGuid(precisionCmd,"@LineId",lineId);
            var precision=await precisionCmd.ExecuteScalarAsync(ct);
            if(precision is not byte decimalPlaces){await tx.RollbackAsync(ct);return Results.NotFound();}
            if(input.CountedQuantity!=InventoryData.RoundQuantity(input.CountedQuantity,decimalPlaces)){await tx.RollbackAsync(ct);return Results.BadRequest(new{error=$"هذه الوحدة تسمح بحد أقصى {decimalPlaces} منازل عشرية."});}
        }
        await using var cmd=new SqlCommand("UPDATE pos.StockCountLines SET CountedQuantity=@CountedQuantity,IsCounted=1 WHERE CompanyId=@CompanyId AND StockCountId=@CountId AND StockCountLineId=@LineId;",cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@CountId",countId);InventoryData.AddGuid(cmd,"@LineId",lineId);InventoryData.AddDecimal(cmd,"@CountedQuantity",input.CountedQuantity);
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> ApproveCount(Guid companyId,Guid branchId,Guid warehouseId,Guid countId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,warehouseId,countId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status==2){await tx.RollbackAsync(ct);return Results.NoContent();}
        if(header.Value.Status!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="يجب تقديم الجرد قبل اعتماده."});}
        const string incompleteSql="SELECT COUNT(*) FROM pos.StockCountLines WHERE CompanyId=@CompanyId AND StockCountId=@CountId AND IsCounted=0;";
        await using(var incomplete=new SqlCommand(incompleteSql,cn,tx)){InventoryData.AddGuid(incomplete,"@CompanyId",companyId);InventoryData.AddGuid(incomplete,"@CountId",countId);if(Convert.ToInt32(await incomplete.ExecuteScalarAsync(ct))>0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="يجب إدخال الكمية الفعلية لكل المنتجات قبل الاعتماد."});}}
        const string linesSql="SELECT StockCountLineId,ProductId,SystemQuantity,CountedQuantity,AverageUnitCostSnapshot FROM pos.StockCountLines WHERE CompanyId=@CompanyId AND StockCountId=@CountId ORDER BY ProductId;";
        await using var linesCmd=new SqlCommand(linesSql,cn,tx);InventoryData.AddGuid(linesCmd,"@CompanyId",companyId);InventoryData.AddGuid(linesCmd,"@CountId",countId);
        var lines=new List<CountPostingLine>();await using(var rd=await linesCmd.ExecuteReaderAsync(ct))while(await rd.ReadAsync(ct))lines.Add(new(rd.GetGuid(0),rd.GetGuid(1),rd.GetDecimal(2),rd.GetDecimal(3),rd.GetDecimal(4)));
        try
        {
            foreach(var line in lines)
            {
                var balance=await InventoryData.LockBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,ct);
                if(balance.QuantityOnHand!=line.SystemQuantity)throw new InventoryRuleException("تغير رصيد أحد المنتجات بعد تقديم الجرد؛ ألغِ الجرد وأعده لتحديث اللقطة.");
                var delta=line.CountedQuantity-line.SystemQuantity;
                if(delta==0)continue;
                var newAverage=line.CountedQuantity==0?0:balance.AverageUnitCost;
                await InventoryData.SaveBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,line.CountedQuantity,newAverage,ct);
                await InventoryData.InsertMovementAsync(cn,tx,companyId,branchId,warehouseId,line.ProductId,delta>0?(byte)5:(byte)6,delta,balance.AverageUnitCost,countId,4,DateTime.UtcNow,$"{countId:N}:{line.LineId:N}",ct);
            }
            await using var approve=new SqlCommand("UPDATE pos.StockCounts SET Status=2,ApprovedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND StockCountId=@CountId AND Status=1;",cn,tx);
            InventoryData.AddGuid(approve,"@CompanyId",companyId);InventoryData.AddGuid(approve,"@CountId",countId);
            if(await approve.ExecuteNonQueryAsync(ct)!=1)throw new InventoryRuleException("تعذر اعتماد الجرد.");
            await tx.CommitAsync(ct);return Results.NoContent();
        }
        catch(InventoryRuleException ex){await tx.RollbackAsync(ct);return Results.Conflict(new{error=ex.Message});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تم تسجيل تسوية هذا الجرد مسبقًا."});}
    }

    private static async Task<IResult> CancelCount(Guid companyId,Guid branchId,Guid warehouseId,Guid countId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.StockCounts SET Status=3 WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND StockCountId=@CountId AND Status IN (0,1);";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);InventoryData.AddGuid(cmd,"@CountId",countId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن إلغاء الجرد؛ ربما تم اعتماده بالفعل."});
    }

    private static async Task<(byte Status,Guid WarehouseId)?> ReadHeader(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid branchId,Guid warehouseId,Guid countId,CancellationToken ct)
    {
        const string sql="SELECT Status,WarehouseId FROM pos.StockCounts WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND StockCountId=@CountId;";
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",warehouseId);InventoryData.AddGuid(cmd,"@CountId",countId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);return await rd.ReadAsync(ct)?(rd.GetByte(0),rd.GetGuid(1)):null;
    }
}

public sealed record StockCountInput(string DocumentNo,DateOnly BusinessDate,string? Notes,string? IdempotencyKey);
public sealed record StockCountLineInput(Guid ProductId);
public sealed record CountedQuantityInput(decimal CountedQuantity);
internal sealed record CountPostingLine(Guid LineId,Guid ProductId,decimal SystemQuantity,decimal CountedQuantity,decimal AverageUnitCostSnapshot);
