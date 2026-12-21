using System.Data;
using Microsoft.Data.SqlClient;

public static class StockTransferEndpoints
{
    public static IEndpointRouteBuilder MapStockTransferEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var transfers=endpoints.MapGroup("/api/companies/{companyId:guid}/stock-transfers");
        transfers.MapGet("",ListTransfers);
        transfers.MapPost("",CreateTransfer);
        transfers.MapGet("/{transferId:guid}/lines",ListLines);
        transfers.MapPost("/{transferId:guid}/lines",AddLine);
        transfers.MapPut("/{transferId:guid}/lines/{lineId:guid}",UpdateLine);
        transfers.MapDelete("/{transferId:guid}/lines/{lineId:guid}",DeleteLine);
        transfers.MapPost("/{transferId:guid}/post",PostTransfer);
        transfers.MapDelete("/{transferId:guid}",CancelTransfer);
        return endpoints;
    }

    private static async Task<IResult> ListTransfers(Guid companyId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT t.StockTransferId,t.DocumentNo,t.FromBranchId,t.FromWarehouseId,fw.Name,t.ToBranchId,t.ToWarehouseId,tw.Name,
                   t.Status,t.BusinessDate,t.OccurredAtUtc,t.Notes,t.CreatedAtUtc,t.PostedAtUtc
            FROM pos.StockTransfers t
            INNER JOIN pos.Warehouses fw ON fw.CompanyId=t.CompanyId AND fw.BranchId=t.FromBranchId AND fw.WarehouseId=t.FromWarehouseId
            INNER JOIN pos.Warehouses tw ON tw.CompanyId=t.CompanyId AND tw.BranchId=t.ToBranchId AND tw.WarehouseId=t.ToWarehouseId
            WHERE t.CompanyId=@CompanyId ORDER BY t.CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),documentNo=rd.GetString(1),fromBranchId=rd.GetGuid(2),fromWarehouseId=rd.GetGuid(3),fromWarehouseName=rd.GetString(4),toBranchId=rd.GetGuid(5),toWarehouseId=rd.GetGuid(6),toWarehouseName=rd.GetString(7),status=rd.GetByte(8),businessDate=rd.GetDateTime(9),occurredAtUtc=rd.GetDateTime(10),notes=rd.IsDBNull(11)?null:rd.GetString(11),createdAtUtc=rd.GetDateTime(12),postedAtUtc=rd.IsDBNull(13)?(DateTime?)null:rd.GetDateTime(13)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> CreateTransfer(Guid companyId,StockTransferInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.FromBranchId==Guid.Empty||input.ToBranchId==Guid.Empty||input.FromWarehouseId==Guid.Empty||input.ToWarehouseId==Guid.Empty||
           input.FromWarehouseId==input.ToWarehouseId||!InventoryData.Valid(input.DocumentNo,50)||input.Notes?.Length>500||input.IdempotencyKey?.Trim().Length>100)
            return Results.BadRequest(new{error="بيانات التحويل غير صالحة؛ يجب اختيار مخزنين مختلفين."});
        var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        var occurred=input.OccurredAtUtc==default?DateTime.UtcNow:input.OccurredAtUtc.ToUniversalTime();
        const string sql="""
            INSERT pos.StockTransfers(CompanyId,FromBranchId,FromWarehouseId,ToBranchId,ToWarehouseId,DocumentNo,BusinessDate,OccurredAtUtc,Notes,IdempotencyKey)
            OUTPUT INSERTED.StockTransferId
            SELECT @CompanyId,@FromBranchId,@FromWarehouseId,@ToBranchId,@ToWarehouseId,@DocumentNo,@BusinessDate,@OccurredAtUtc,@Notes,@Key
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@FromBranchId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@ToBranchId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@FromBranchId AND WarehouseId=@FromWarehouseId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@ToBranchId AND WarehouseId=@ToWarehouseId AND IsActive=1);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@FromBranchId",input.FromBranchId);InventoryData.AddGuid(cmd,"@FromWarehouseId",input.FromWarehouseId);
        InventoryData.AddGuid(cmd,"@ToBranchId",input.ToBranchId);InventoryData.AddGuid(cmd,"@ToWarehouseId",input.ToWarehouseId);InventoryData.AddText(cmd,"@DocumentNo",input.DocumentNo,50);
        cmd.Parameters.Add("@BusinessDate",SqlDbType.Date).Value=input.BusinessDate.ToDateTime(TimeOnly.MinValue);
        cmd.Parameters.Add("@OccurredAtUtc",SqlDbType.DateTime2).Value=occurred;
        cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;InventoryData.AddText(cmd,"@Key",key,100);
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/stock-transfers/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="رقم التحويل أو مفتاح التكرار مستخدم بالفعل."});}
    }

    private static async Task<IResult> ListLines(Guid companyId,Guid transferId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT l.StockTransferLineId,l.LineNumber,l.ProductId,p.Sku,p.Name,l.UnitId,u.Name,l.Quantity,l.ConversionToBaseSnapshot,l.BaseQuantity,l.DescriptionSnapshot
            FROM pos.StockTransferLines l
            INNER JOIN pos.StockTransfers t ON t.CompanyId=l.CompanyId AND t.StockTransferId=l.StockTransferId
            INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=l.CompanyId AND u.UnitId=l.UnitId
            WHERE t.CompanyId=@CompanyId AND t.StockTransferId=@TransferId ORDER BY l.LineNumber;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@TransferId",transferId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),lineNumber=rd.GetInt32(1),productId=rd.GetGuid(2),sku=rd.GetString(3),productName=rd.GetString(4),unitId=rd.GetGuid(5),unitName=rd.GetString(6),quantity=rd.GetDecimal(7),conversionToBase=rd.GetDecimal(8),baseQuantity=rd.GetDecimal(9),description=rd.IsDBNull(10)?null:rd.GetString(10)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> AddLine(Guid companyId,Guid transferId,StockTransferLineInput input,IConfiguration config,CancellationToken ct)
    {
        var validation=ValidateLine(input);if(validation is not null)return Results.BadRequest(new{error=validation});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,transferId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل تحويل غير مسودة."});}
        var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId,input.UnitId,ct);
        if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة، أو المنتج لا يتتبع المخزون."});}
        var baseQty=InventoryData.RoundQuantity(input.Quantity*unit.ConversionToBase,unit.BaseDecimalPlaces);
        if(baseQty<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        const string sql="""
            INSERT pos.StockTransferLines(CompanyId,StockTransferId,LineNumber,ProductId,UnitId,Quantity,ConversionToBaseSnapshot,BaseQuantity,DescriptionSnapshot)
            OUTPUT INSERTED.StockTransferLineId
            SELECT @CompanyId,@TransferId,COALESCE(MAX(LineNumber),0)+1,@ProductId,@UnitId,@Quantity,@Factor,@BaseQty,@Description
            FROM pos.StockTransferLines WHERE CompanyId=@CompanyId AND StockTransferId=@TransferId;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@TransferId",transferId);
        InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);InventoryData.AddGuid(cmd,"@UnitId",input.UnitId);InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);
        InventoryData.AddDecimal(cmd,"@Factor",unit.ConversionToBase,19,6);InventoryData.AddDecimal(cmd,"@BaseQty",baseQty);
        cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??unit.ProductName;
        var id=(Guid)(await cmd.ExecuteScalarAsync(ct))!;await tx.CommitAsync(ct);
        return Results.Created($"/api/companies/{companyId}/stock-transfers/{transferId}/lines/{id}",new{id,baseQuantity=baseQty});
    }

    private static async Task<IResult> UpdateLine(Guid companyId,Guid transferId,Guid lineId,StockTransferLineInput input,IConfiguration config,CancellationToken ct)
    {
        var validation=ValidateLine(input);if(validation is not null)return Results.BadRequest(new{error=validation});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,transferId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل تحويل غير مسودة."});}
        var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId,input.UnitId,ct);
        if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة، أو المنتج لا يتتبع المخزون."});}
        var baseQty=InventoryData.RoundQuantity(input.Quantity*unit.ConversionToBase,unit.BaseDecimalPlaces);
        if(baseQty<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        const string sql="UPDATE pos.StockTransferLines SET ProductId=@ProductId,UnitId=@UnitId,Quantity=@Quantity,ConversionToBaseSnapshot=@Factor,BaseQuantity=@BaseQty,DescriptionSnapshot=@Description WHERE CompanyId=@CompanyId AND StockTransferId=@TransferId AND StockTransferLineId=@LineId;";
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@TransferId",transferId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);InventoryData.AddGuid(cmd,"@UnitId",input.UnitId);InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);
        InventoryData.AddDecimal(cmd,"@Factor",unit.ConversionToBase,19,6);InventoryData.AddDecimal(cmd,"@BaseQty",baseQty);
        cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??unit.ProductName;
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> DeleteLine(Guid companyId,Guid transferId,Guid lineId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        var header=await ReadHeader(cn,tx,companyId,transferId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن حذف سطور تحويل غير مسودة."});}
        await using var cmd=new SqlCommand("DELETE pos.StockTransferLines WHERE CompanyId=@CompanyId AND StockTransferId=@TransferId AND StockTransferLineId=@LineId;",cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@TransferId",transferId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> PostTransfer(Guid companyId,Guid transferId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        const string headerSql="SELECT FromBranchId,FromWarehouseId,ToBranchId,ToWarehouseId,Status,OccurredAtUtc FROM pos.StockTransfers WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND StockTransferId=@TransferId;";
        await using var headerCmd=new SqlCommand(headerSql,cn,tx);InventoryData.AddGuid(headerCmd,"@CompanyId",companyId);InventoryData.AddGuid(headerCmd,"@TransferId",transferId);
        Guid fromBranch,fromWarehouse,toBranch,toWarehouse;byte status;DateTime occurred;
        await using(var rd=await headerCmd.ExecuteReaderAsync(ct))
        {
            if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.NotFound();}
            fromBranch=rd.GetGuid(0);fromWarehouse=rd.GetGuid(1);toBranch=rd.GetGuid(2);toWarehouse=rd.GetGuid(3);status=rd.GetByte(4);occurred=DateTime.SpecifyKind(rd.GetDateTime(5),DateTimeKind.Utc);
        }
        if(status==1){await tx.RollbackAsync(ct);return Results.NoContent();}
        if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="التحويل ليس في حالة مسودة."});}
        if(await InventoryData.IsWarehouseCountLockedAsync(cn,tx,companyId,fromWarehouse,ct)||await InventoryData.IsWarehouseCountLockedAsync(cn,tx,companyId,toWarehouse,ct))
        {await tx.RollbackAsync(ct);return Results.Conflict(new{error="أحد المخزنين مقفل بسبب جرد مقدم."});}
        const string activeSql="""
            SELECT CASE WHEN EXISTS(
              SELECT 1 FROM pos.Companies c
              INNER JOIN pos.Branches fb ON fb.CompanyId=c.CompanyId AND fb.BranchId=@FromBranch
              INNER JOIN pos.Warehouses fw ON fw.CompanyId=c.CompanyId AND fw.BranchId=fb.BranchId AND fw.WarehouseId=@FromWarehouse
              INNER JOIN pos.Branches tb ON tb.CompanyId=c.CompanyId AND tb.BranchId=@ToBranch
              INNER JOIN pos.Warehouses tw ON tw.CompanyId=c.CompanyId AND tw.BranchId=tb.BranchId AND tw.WarehouseId=@ToWarehouse
              WHERE c.CompanyId=@CompanyId AND c.IsActive=1 AND fb.IsActive=1 AND fw.IsActive=1 AND tb.IsActive=1 AND tw.IsActive=1
            ) THEN 1 ELSE 0 END;
            """;
        await using(var active=new SqlCommand(activeSql,cn,tx))
        {
            InventoryData.AddGuid(active,"@CompanyId",companyId);InventoryData.AddGuid(active,"@FromBranch",fromBranch);InventoryData.AddGuid(active,"@FromWarehouse",fromWarehouse);InventoryData.AddGuid(active,"@ToBranch",toBranch);InventoryData.AddGuid(active,"@ToWarehouse",toWarehouse);
            if(Convert.ToInt32(await active.ExecuteScalarAsync(ct))!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="أحد المخزنين أو الفروع غير نشط."});}
        }
        const string linesSql="SELECT StockTransferLineId,ProductId,BaseQuantity FROM pos.StockTransferLines WHERE CompanyId=@CompanyId AND StockTransferId=@TransferId ORDER BY LineNumber;";
        await using var linesCmd=new SqlCommand(linesSql,cn,tx);InventoryData.AddGuid(linesCmd,"@CompanyId",companyId);InventoryData.AddGuid(linesCmd,"@TransferId",transferId);
        var lines=new List<TransferPostingLine>();await using(var rd=await linesCmd.ExecuteReaderAsync(ct))while(await rd.ReadAsync(ct))lines.Add(new(rd.GetGuid(0),rd.GetGuid(1),rd.GetDecimal(2)));
        if(lines.Count==0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن ترحيل تحويل بدون سطور."});}
        try
        {
            foreach(var line in lines)
            {
                await using(var product=new SqlCommand("SELECT TrackInventory,IsActive FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId;",cn,tx))
                {
                    InventoryData.AddGuid(product,"@CompanyId",companyId);InventoryData.AddGuid(product,"@ProductId",line.ProductId);
                    await using var rd=await product.ExecuteReaderAsync(ct);
                    if(!await rd.ReadAsync(ct)||!rd.GetBoolean(0)||!rd.GetBoolean(1))throw new InventoryRuleException("أحد المنتجات لم يعد نشطًا أو لا يتتبع المخزون.");
                }
                InventoryBalance sourceBalance,destinationBalance;
                if(fromWarehouse.CompareTo(toWarehouse)<0)
                {
                    sourceBalance=await InventoryData.LockBalanceAsync(cn,tx,companyId,fromWarehouse,line.ProductId,ct);
                    destinationBalance=await InventoryData.LockBalanceAsync(cn,tx,companyId,toWarehouse,line.ProductId,ct);
                }
                else
                {
                    destinationBalance=await InventoryData.LockBalanceAsync(cn,tx,companyId,toWarehouse,line.ProductId,ct);
                    sourceBalance=await InventoryData.LockBalanceAsync(cn,tx,companyId,fromWarehouse,line.ProductId,ct);
                }
                if(sourceBalance.QuantityOnHand<line.BaseQuantity)throw new InventoryRuleException($"الرصيد غير كافٍ في المخزن المصدر للمنتج {line.ProductId}.");
                var cost=sourceBalance.AverageUnitCost;
                var sourceQty=sourceBalance.QuantityOnHand-line.BaseQuantity;
                var destQty=destinationBalance.QuantityOnHand+line.BaseQuantity;
                var destAvg=destQty==0?0:InventoryData.RoundCost(((destinationBalance.QuantityOnHand*destinationBalance.AverageUnitCost)+(line.BaseQuantity*cost))/destQty);
                await InventoryData.SaveBalanceAsync(cn,tx,companyId,fromWarehouse,line.ProductId,sourceQty,sourceQty==0?0:cost,ct);
                await InventoryData.SaveBalanceAsync(cn,tx,companyId,toWarehouse,line.ProductId,destQty,destAvg,ct);
                await InventoryData.InsertMovementAsync(cn,tx,companyId,fromBranch,fromWarehouse,line.ProductId,3,-line.BaseQuantity,cost,transferId,3,occurred,$"{transferId:N}:{line.LineId:N}:O",ct);
                await InventoryData.InsertMovementAsync(cn,tx,companyId,toBranch,toWarehouse,line.ProductId,4,line.BaseQuantity,cost,transferId,3,occurred,$"{transferId:N}:{line.LineId:N}:I",ct);
            }
            await using var post=new SqlCommand("UPDATE pos.StockTransfers SET Status=1,PostedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND StockTransferId=@TransferId AND Status=0;",cn,tx);
            InventoryData.AddGuid(post,"@CompanyId",companyId);InventoryData.AddGuid(post,"@TransferId",transferId);
            if(await post.ExecuteNonQueryAsync(ct)!=1)throw new InventoryRuleException("تعذر ترحيل التحويل بسبب تغير حالته.");
            await tx.CommitAsync(ct);return Results.NoContent();
        }
        catch(InventoryRuleException ex){await tx.RollbackAsync(ct);return Results.Conflict(new{error=ex.Message});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تم تسجيل حركة تحويل مرتبطة بهذا المستند مسبقًا."});}
    }

    private static async Task<IResult> CancelTransfer(Guid companyId,Guid transferId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.StockTransfers SET Status=2 WHERE CompanyId=@CompanyId AND StockTransferId=@TransferId AND Status=0;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@TransferId",transferId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن إلغاء التحويل؛ قد لا يكون مسودة أو أنه غير موجود."});
    }

    private static async Task<(byte Status,Guid FromWarehouse,Guid ToWarehouse)?> ReadHeader(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid transferId,CancellationToken ct)
    {
        const string sql="SELECT Status,FromWarehouseId,ToWarehouseId FROM pos.StockTransfers WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND StockTransferId=@TransferId;";
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@TransferId",transferId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);return await rd.ReadAsync(ct)?(rd.GetByte(0),rd.GetGuid(1),rd.GetGuid(2)):null;
    }
    private static string? ValidateLine(StockTransferLineInput input)=>input.ProductId==Guid.Empty||input.UnitId==Guid.Empty||input.Quantity<=0||input.Quantity>999999999999999m||input.Description?.Length>200?"بيانات سطر التحويل غير صالحة.":null;
}

public sealed record StockTransferInput(Guid FromBranchId,Guid FromWarehouseId,Guid ToBranchId,Guid ToWarehouseId,string DocumentNo,DateOnly BusinessDate,DateTime OccurredAtUtc,string? Notes,string? IdempotencyKey);
public sealed record StockTransferLineInput(Guid ProductId,Guid UnitId,decimal Quantity,string? Description);
internal sealed record TransferPostingLine(Guid LineId,Guid ProductId,decimal BaseQuantity);
