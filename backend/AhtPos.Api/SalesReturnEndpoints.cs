using System.Data;
using Microsoft.Data.SqlClient;

public static class SalesReturnEndpoints
{
    public static IEndpointRouteBuilder MapSalesReturnEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/branches/{branchId:guid}/sales-returns");
        group.MapGet("",List);group.MapPost("",Create);group.MapGet("/{returnId:guid}/lines",ListLines);group.MapPost("/{returnId:guid}/lines",AddLine);
        group.MapDelete("/{returnId:guid}/lines/{lineId:guid}",DeleteLine);group.MapPost("/{returnId:guid}/post",PostReturn);group.MapDelete("/{returnId:guid}",Cancel);
        return endpoints;
    }
    private static async Task<IResult> List(Guid companyId,Guid branchId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT r.SalesReturnId,r.DocumentNo,r.SalesInvoiceId,r.CustomerId,COALESCE(c.Name,N'عميل نقدي'),r.WarehouseId,r.BusinessDate,r.Status,r.Subtotal,r.DiscountTotal,r.TaxTotal,r.GrandTotal,r.PostedAtUtc
            FROM pos.SalesReturns r LEFT JOIN pos.Customers c ON c.CompanyId=r.CompanyId AND c.CustomerId=r.CustomerId
            WHERE r.CompanyId=@CompanyId AND r.BranchId=@BranchId ORDER BY r.BusinessDate DESC,r.CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),documentNo=rd.GetString(1),salesInvoiceId=rd.GetGuid(2),customerId=rd.IsDBNull(3)?(Guid?)null:rd.GetGuid(3),customerName=rd.GetString(4),warehouseId=rd.GetGuid(5),businessDate=rd.GetDateTime(6),status=rd.GetByte(7),subtotal=rd.GetDecimal(8),discountTotal=rd.GetDecimal(9),taxTotal=rd.GetDecimal(10),grandTotal=rd.GetDecimal(11),postedAtUtc=rd.IsDBNull(12)?(DateTime?)null:rd.GetDateTime(12)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> Create(Guid companyId,Guid branchId,SalesReturnInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.SalesInvoiceId==Guid.Empty||input.WarehouseId==Guid.Empty||!InventoryData.Valid(input.DocumentNo,50)||input.Notes?.Length>500||input.IdempotencyKey?.Trim().Length>100)
            return Results.BadRequest(new{error="بيانات مرتجع البيع غير صالحة."});
        var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        const string sql="""
            INSERT pos.SalesReturns(CompanyId,BranchId,WarehouseId,SalesInvoiceId,CustomerId,DocumentNo,BusinessDate,Notes,IdempotencyKey)
            OUTPUT INSERTED.SalesReturnId
            SELECT @CompanyId,@BranchId,@WarehouseId,i.SalesInvoiceId,i.CustomerId,@DocumentNo,@BusinessDate,@Notes,@Key
            FROM pos.SalesInvoices i
            WHERE i.CompanyId=@CompanyId AND i.SalesInvoiceId=@InvoiceId AND i.DocumentStatus=1
              AND EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND IsActive=1);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",input.WarehouseId);InventoryData.AddGuid(cmd,"@InvoiceId",input.SalesInvoiceId);
        InventoryData.AddText(cmd,"@DocumentNo",input.DocumentNo,50);cmd.Parameters.Add("@BusinessDate",SqlDbType.Date).Value=input.BusinessDate.ToDateTime(TimeOnly.MinValue);
        cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;InventoryData.AddText(cmd,"@Key",key,100);
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/branches/{branchId}/sales-returns/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="رقم المرتجع أو مفتاح التكرار مستخدم بالفعل."});}
    }
    private static async Task<IResult> ListLines(Guid companyId,Guid branchId,Guid returnId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT l.SalesReturnLineId,l.SalesInvoiceLineId,l.ProductId,p.Sku,p.Name,l.UnitId,u.Name,l.Quantity,l.ConversionToBaseSnapshot,l.BaseQuantity,
                   l.UnitPriceSnapshot,l.DiscountAmount,l.TaxRateSnapshot,l.TaxInclusiveSnapshot,l.TaxAmount,l.LineNet,l.LineTotal,l.COGSUnitCostSnapshot,l.COGSAmount
            FROM pos.SalesReturnLines l INNER JOIN pos.SalesReturns r ON r.CompanyId=l.CompanyId AND r.SalesReturnId=l.SalesReturnId
            INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=l.CompanyId AND u.UnitId=l.UnitId
            WHERE r.CompanyId=@CompanyId AND r.BranchId=@BranchId AND r.SalesReturnId=@ReturnId ORDER BY l.SalesReturnLineId;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),salesInvoiceLineId=rd.GetGuid(1),productId=rd.GetGuid(2),sku=rd.GetString(3),productName=rd.GetString(4),unitId=rd.GetGuid(5),unitName=rd.GetString(6),quantity=rd.GetDecimal(7),conversionToBase=rd.GetDecimal(8),baseQuantity=rd.GetDecimal(9),unitPrice=rd.GetDecimal(10),discountAmount=rd.GetDecimal(11),taxRate=rd.GetDecimal(12),taxInclusive=rd.GetBoolean(13),taxAmount=rd.GetDecimal(14),lineNet=rd.GetDecimal(15),lineTotal=rd.GetDecimal(16),cogsUnitCost=rd.GetDecimal(17),cogsAmount=rd.GetDecimal(18)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> AddLine(Guid companyId,Guid branchId,Guid returnId,SalesReturnLineInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.SalesInvoiceLineId==Guid.Empty||input.Quantity<=0)return Results.BadRequest(new{error="سطر الفاتورة أو كمية المرتجع غير صالحة."});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,returnId,ct);if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل مرتجع غير مسودة."});}
        const string sourceSql="""
            SELECT l.ProductId,l.UnitId,l.Quantity,l.UnitPrice,l.DiscountAmount,l.TaxRateSnapshot,l.TaxInclusiveSnapshot,l.ConversionToBaseSnapshot,
                   l.COGSUnitCostSnapshot,u.DecimalPlaces,p.Name,l.SalesInvoiceId
            FROM pos.SalesInvoiceLines l INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=p.CompanyId AND u.UnitId=p.UnitId
            WHERE l.CompanyId=@CompanyId AND l.SalesInvoiceLineId=@LineId;
            """;
        Guid productId,unitId,invoiceId;decimal originalQty,unitPrice,discount,taxRate,factor,cogs;bool inclusive;byte decimals;string name;
        await using(var source=new SqlCommand(sourceSql,cn,tx))
        {
            InventoryData.AddGuid(source,"@CompanyId",companyId);InventoryData.AddGuid(source,"@LineId",input.SalesInvoiceLineId);
            await using var rd=await source.ExecuteReaderAsync(ct);if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.BadRequest(new{error="سطر فاتورة البيع الأصلية غير موجود."});}
            productId=rd.GetGuid(0);unitId=rd.GetGuid(1);originalQty=rd.GetDecimal(2);unitPrice=rd.GetDecimal(3);discount=rd.GetDecimal(4);taxRate=rd.GetDecimal(5);inclusive=rd.GetBoolean(6);factor=rd.GetDecimal(7);cogs=rd.GetDecimal(8);decimals=rd.GetByte(9);name=rd.GetString(10);invoiceId=rd.GetGuid(11);
        }
        if(header.Value.InvoiceId!=invoiceId){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="سطر البيع لا يتبع الفاتورة المحددة في المرتجع."});}
        if(input.Quantity>originalQty){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="كمية المرتجع أكبر من كمية سطر البيع الأصلي."});}
        var baseQty=InventoryData.RoundQuantity(input.Quantity*factor,decimals);if(baseQty<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="كمية المرتجع بعد التحويل إلى الوحدة الأساسية غير صالحة."});}
        var discountReturn=InventoryData.RoundCost(discount*input.Quantity/originalQty);
        var returnUnitPrice=unitPrice-(discount/originalQty);
        var totals=Calculate(input.Quantity,returnUnitPrice,taxRate,inclusive);
        var cogsAmount=InventoryData.RoundCost(baseQty*cogs);
        const string insert="""
            INSERT pos.SalesReturnLines(CompanyId,SalesReturnId,SalesInvoiceLineId,ProductId,UnitId,Quantity,ConversionToBaseSnapshot,BaseQuantity,UnitPriceSnapshot,DiscountAmount,TaxRateSnapshot,TaxInclusiveSnapshot,TaxAmount,LineNet,LineTotal,COGSUnitCostSnapshot,COGSAmount,DescriptionSnapshot)
            OUTPUT INSERTED.SalesReturnLineId
            VALUES(@CompanyId,@ReturnId,@SourceLine,@ProductId,@UnitId,@Quantity,@Factor,@BaseQty,@UnitPrice,@Discount,@TaxRate,@Inclusive,@TaxAmount,@LineNet,@LineTotal,@Cogs,@CogsAmount,@Description);
            """;
        await using var cmd=new SqlCommand(insert,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);InventoryData.AddGuid(cmd,"@SourceLine",input.SalesInvoiceLineId);InventoryData.AddGuid(cmd,"@ProductId",productId);InventoryData.AddGuid(cmd,"@UnitId",unitId);
        InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);InventoryData.AddDecimal(cmd,"@Factor",factor,19,6);InventoryData.AddDecimal(cmd,"@BaseQty",baseQty);AddMoney(cmd,"@UnitPrice",unitPrice);AddMoney(cmd,"@Discount",discountReturn);AddRate(cmd,"@TaxRate",taxRate);cmd.Parameters.Add("@Inclusive",SqlDbType.Bit).Value=inclusive;
        AddMoney(cmd,"@TaxAmount",totals.TaxAmount);AddMoney(cmd,"@LineNet",totals.LineNet);AddMoney(cmd,"@LineTotal",totals.LineTotal);AddMoney(cmd,"@Cogs",cogs);AddMoney(cmd,"@CogsAmount",cogsAmount);cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=name;
        var id=(Guid)(await cmd.ExecuteScalarAsync(ct))!;await Recalculate(cn,tx,companyId,returnId,ct);await tx.CommitAsync(ct);return Results.Created($"/api/companies/{companyId}/branches/{branchId}/sales-returns/{returnId}/lines/{id}",new{id,baseQuantity=baseQty,totals});
    }
    private static async Task<IResult> DeleteLine(Guid companyId,Guid branchId,Guid returnId,Guid lineId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,returnId,ct);if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن حذف سطور مرتجع غير مسودة."});}
        await using var cmd=new SqlCommand("DELETE pos.SalesReturnLines WHERE CompanyId=@CompanyId AND SalesReturnId=@ReturnId AND SalesReturnLineId=@LineId;",cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}await Recalculate(cn,tx,companyId,returnId,ct);await tx.CommitAsync(ct);return Results.NoContent();
    }
    private static async Task<IResult> PostReturn(Guid companyId,Guid branchId,Guid returnId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        const string headerSql="SELECT WarehouseId,SalesInvoiceId,CustomerId,Status,CONVERT(datetime2(3),BusinessDate) FROM pos.SalesReturns WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND SalesReturnId=@ReturnId;";
        await using var headerCmd=new SqlCommand(headerSql,cn,tx);InventoryData.AddGuid(headerCmd,"@CompanyId",companyId);InventoryData.AddGuid(headerCmd,"@BranchId",branchId);InventoryData.AddGuid(headerCmd,"@ReturnId",returnId);
        Guid warehouseId,invoiceId;Guid? customerId;byte status;DateTime occurred;
        await using(var rd=await headerCmd.ExecuteReaderAsync(ct)){if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.NotFound();}warehouseId=rd.GetGuid(0);invoiceId=rd.GetGuid(1);customerId=rd.IsDBNull(2)?null:rd.GetGuid(2);status=rd.GetByte(3);occurred=DateTime.SpecifyKind(rd.GetDateTime(4),DateTimeKind.Utc);}
        if(status==1){await tx.RollbackAsync(ct);return Results.NoContent();}if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="مرتجع البيع ليس في حالة مسودة."});}
        await using(var invoice=new SqlCommand("SELECT DocumentStatus,CustomerId FROM pos.SalesInvoices WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND SalesInvoiceId=@InvoiceId;",cn,tx))
        {InventoryData.AddGuid(invoice,"@CompanyId",companyId);InventoryData.AddGuid(invoice,"@InvoiceId",invoiceId);await using var rd=await invoice.ExecuteReaderAsync(ct);if(!await rd.ReadAsync(ct)||rd.GetByte(0)!=1||(rd.IsDBNull(1)?(Guid?)null:rd.GetGuid(1))!=customerId){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.Conflict(new{error="فاتورة البيع الأصلية غير مرحلة أو العميل غير مطابق."});}}
        const string activeSql="""
            SELECT CASE WHEN EXISTS(SELECT 1 FROM pos.Companies c INNER JOIN pos.Branches b ON b.CompanyId=c.CompanyId AND b.BranchId=@BranchId
              INNER JOIN pos.Warehouses w ON w.CompanyId=c.CompanyId AND w.BranchId=b.BranchId AND w.WarehouseId=@WarehouseId
              WHERE c.CompanyId=@CompanyId AND c.IsActive=1 AND b.IsActive=1 AND w.IsActive=1
                AND (@CustomerId IS NULL OR EXISTS(SELECT 1 FROM pos.Customers WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND IsActive=1)))
            THEN 1 ELSE 0 END;
            """;
        await using(var active=new SqlCommand(activeSql,cn,tx)){InventoryData.AddGuid(active,"@CompanyId",companyId);InventoryData.AddGuid(active,"@BranchId",branchId);InventoryData.AddGuid(active,"@WarehouseId",warehouseId);active.Parameters.Add("@CustomerId",SqlDbType.UniqueIdentifier).Value=(object?)customerId??DBNull.Value;if(Convert.ToInt32(await active.ExecuteScalarAsync(ct))!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="الشركة أو الفرع أو المخزن أو العميل غير نشط."});}}
        if(await InventoryData.IsWarehouseCountLockedAsync(cn,tx,companyId,warehouseId,ct)){await tx.RollbackAsync(ct);return Results.Conflict(new{error="المخزن مقفل بسبب جرد مقدم."});}
        const string linesSql="SELECT SalesReturnLineId,SalesInvoiceLineId,ProductId,BaseQuantity,Quantity,COGSUnitCostSnapshot FROM pos.SalesReturnLines WHERE CompanyId=@CompanyId AND SalesReturnId=@ReturnId ORDER BY SalesReturnLineId;";
        await using var linesCmd=new SqlCommand(linesSql,cn,tx);InventoryData.AddGuid(linesCmd,"@CompanyId",companyId);InventoryData.AddGuid(linesCmd,"@ReturnId",returnId);
        var lines=new List<SalesReturnPostingLine>();await using(var rd=await linesCmd.ExecuteReaderAsync(ct))while(await rd.ReadAsync(ct))lines.Add(new(rd.GetGuid(0),rd.GetGuid(1),rd.GetGuid(2),rd.GetDecimal(3),rd.GetDecimal(4),rd.GetDecimal(5)));
        if(lines.Count==0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن ترحيل مرتجع بدون سطور."});}
        try
        {
            foreach(var line in lines)
            {
                const string remainingSql="""
                    SELECT original.Quantity-COALESCE((SELECT SUM(rl.Quantity) FROM pos.SalesReturnLines rl INNER JOIN pos.SalesReturns r ON r.CompanyId=rl.CompanyId AND r.SalesReturnId=rl.SalesReturnId
                      WHERE rl.CompanyId=original.CompanyId AND rl.SalesInvoiceLineId=original.SalesInvoiceLineId AND r.Status=1),0)
                    FROM pos.SalesInvoiceLines original WITH (UPDLOCK,HOLDLOCK)
                    WHERE original.CompanyId=@CompanyId AND original.SalesInvoiceLineId=@SourceLine;
                    """;
                await using var remaining=new SqlCommand(remainingSql,cn,tx);InventoryData.AddGuid(remaining,"@CompanyId",companyId);InventoryData.AddGuid(remaining,"@SourceLine",line.InvoiceLineId);
                var value=await remaining.ExecuteScalarAsync(ct);if(value is null||value is DBNull||line.Quantity>Convert.ToDecimal(value))throw new InventoryRuleException("كمية المرتجع تتجاوز الكمية المتبقية من سطر البيع الأصلي.");
                await using(var product=new SqlCommand("SELECT TrackInventory,IsActive FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId;",cn,tx))
                {InventoryData.AddGuid(product,"@CompanyId",companyId);InventoryData.AddGuid(product,"@ProductId",line.ProductId);await using var rd=await product.ExecuteReaderAsync(ct);if(!await rd.ReadAsync(ct)||!rd.GetBoolean(0)||!rd.GetBoolean(1))throw new InventoryRuleException("أحد المنتجات لم يعد نشطًا أو لا يتتبع المخزون.");}
                var balance=await InventoryData.LockBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,ct);
                var newQty=balance.QuantityOnHand+line.BaseQuantity;
                var newAvg=InventoryData.RoundCost(((balance.QuantityOnHand*balance.AverageUnitCost)+(line.BaseQuantity*line.CogsUnitCost))/newQty);
                await InventoryData.SaveBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,newQty,newAvg,ct);
                await InventoryData.InsertMovementAsync(cn,tx,companyId,branchId,warehouseId,line.ProductId,1,line.BaseQuantity,line.CogsUnitCost,returnId,8,occurred,$"{returnId:N}:{line.LineId:N}",ct);
            }
            await using var post=new SqlCommand("UPDATE pos.SalesReturns SET Status=1,PostedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND SalesReturnId=@ReturnId AND Status=0;",cn,tx);InventoryData.AddGuid(post,"@CompanyId",companyId);InventoryData.AddGuid(post,"@ReturnId",returnId);
            if(await post.ExecuteNonQueryAsync(ct)!=1)throw new InventoryRuleException("تعذر ترحيل مرتجع البيع.");await tx.CommitAsync(ct);return Results.NoContent();
        }
        catch(InventoryRuleException ex){await tx.RollbackAsync(ct);return Results.Conflict(new{error=ex.Message});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تم تسجيل حركة مخزون مرتبطة بهذا المرتجع مسبقًا."});}
    }
    private static async Task<IResult> Cancel(Guid companyId,Guid branchId,Guid returnId,IConfiguration config,CancellationToken ct)
    {const string sql="UPDATE pos.SalesReturns SET Status=2 WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND SalesReturnId=@ReturnId AND Status=0;";await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);return await cmd.ExecuteNonQueryAsync(ct)>0?Results.NoContent():Results.Conflict(new{error="لا يمكن إلغاء مرتجع غير مسودة أو غير موجود."});}
    private static async Task<(byte Status,Guid InvoiceId,Guid? CustomerId)?> ReadHeader(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid branchId,Guid returnId,CancellationToken ct)
    {await using var cmd=new SqlCommand("SELECT Status,SalesInvoiceId,CustomerId FROM pos.SalesReturns WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND SalesReturnId=@ReturnId;",cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);await using var rd=await cmd.ExecuteReaderAsync(ct);return await rd.ReadAsync(ct)?(rd.GetByte(0),rd.GetGuid(1),rd.IsDBNull(2)?null:rd.GetGuid(2)):null;}
    private static async Task Recalculate(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid returnId,CancellationToken ct)
    {const string sql="UPDATE r SET Subtotal=COALESCE(x.Subtotal,0),DiscountTotal=COALESCE(x.DiscountTotal,0),TaxTotal=COALESCE(x.TaxTotal,0),GrandTotal=COALESCE(x.GrandTotal,0) FROM pos.SalesReturns r OUTER APPLY(SELECT SUM(Quantity*UnitPriceSnapshot) Subtotal,SUM(DiscountAmount) DiscountTotal,SUM(TaxAmount) TaxTotal,SUM(LineTotal) GrandTotal FROM pos.SalesReturnLines WHERE CompanyId=r.CompanyId AND SalesReturnId=r.SalesReturnId) x WHERE r.CompanyId=@CompanyId AND r.SalesReturnId=@ReturnId AND r.Status=0;";await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);await cmd.ExecuteNonQueryAsync(ct);}
    private static (decimal LineNet,decimal TaxAmount,decimal LineTotal) Calculate(decimal qty,decimal price,decimal rate,bool inclusive)
    {var gross=InventoryData.RoundCost(qty*price);if(inclusive&&rate>0){var net=InventoryData.RoundCost(gross/(1+rate/100m));var tax=InventoryData.RoundCost(gross-net);return(net,tax,gross);}var taxExclusive=InventoryData.RoundCost(gross*rate/100m);return(gross,taxExclusive,InventoryData.RoundCost(gross+taxExclusive));}
    private static void AddMoney(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=19;p.Scale=4;p.Value=value;}
    private static void AddRate(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=9;p.Scale=4;p.Value=value;}
}
public sealed record SalesReturnInput(Guid SalesInvoiceId,Guid WarehouseId,string DocumentNo,DateOnly BusinessDate,string? Notes,string? IdempotencyKey);
public sealed record SalesReturnLineInput(Guid SalesInvoiceLineId,decimal Quantity);
internal sealed record SalesReturnPostingLine(Guid LineId,Guid InvoiceLineId,Guid ProductId,decimal BaseQuantity,decimal Quantity,decimal CogsUnitCost);
