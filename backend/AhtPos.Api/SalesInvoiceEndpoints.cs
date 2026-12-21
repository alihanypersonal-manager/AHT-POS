using System.Data;
using Microsoft.Data.SqlClient;

public static class SalesInvoiceEndpoints
{
    public static IEndpointRouteBuilder MapSalesInvoiceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/branches/{branchId:guid}/sales-invoices");
        group.MapGet("",List);group.MapPost("",Create);group.MapGet("/{invoiceId:guid}/lines",ListLines);group.MapPost("/{invoiceId:guid}/lines",AddLine);
        group.MapPut("/{invoiceId:guid}/lines/{lineId:guid}",UpdateLine);group.MapDelete("/{invoiceId:guid}/lines/{lineId:guid}",DeleteLine);
        group.MapPost("/{invoiceId:guid}/post",PostInvoice);group.MapDelete("/{invoiceId:guid}",Cancel);
        return endpoints;
    }
    private static async Task<IResult> List(Guid companyId,Guid branchId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT i.SalesInvoiceId,i.DocumentNo,i.CustomerId,COALESCE(i.CustomerNameSnapshot,c.Name,N'عميل نقدي'),
                   i.WarehouseId,i.DocumentStatus,i.BusinessDate,i.Subtotal,i.DiscountTotal,i.TaxTotal,i.GrandTotal,i.CurrencyCode,i.CreatedAtUtc,i.PostedAtUtc
            FROM pos.SalesInvoices i LEFT JOIN pos.Customers c ON c.CompanyId=i.CompanyId AND c.CustomerId=i.CustomerId
            WHERE i.CompanyId=@CompanyId AND i.BranchId=@BranchId ORDER BY i.BusinessDate DESC,i.CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),documentNo=rd.GetString(1),customerId=rd.IsDBNull(2)?(Guid?)null:rd.GetGuid(2),customerName=rd.GetString(3),warehouseId=rd.GetGuid(4),status=rd.GetByte(5),businessDate=rd.GetDateTime(6),subtotal=rd.GetDecimal(7),discountTotal=rd.GetDecimal(8),taxTotal=rd.GetDecimal(9),grandTotal=rd.GetDecimal(10),currencyCode=rd.GetString(11),createdAtUtc=rd.GetDateTime(12),postedAtUtc=rd.IsDBNull(13)?(DateTime?)null:rd.GetDateTime(13)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> Create(Guid companyId,Guid branchId,SalesInvoiceInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.WarehouseId==Guid.Empty||!InventoryData.Valid(input.DocumentNo,50)||input.CurrencyCode?.Length!=3||input.Notes?.Length>500||input.CustomerNameSnapshot?.Length>200||input.IdempotencyKey?.Trim().Length>100)
            return Results.BadRequest(new{error="بيانات فاتورة البيع غير صالحة."});
        var id=Guid.NewGuid();var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        const string sql="""
            INSERT pos.SalesInvoices(SalesInvoiceId,CompanyId,BranchId,WarehouseId,CustomerId,DocumentNo,DocumentStatus,BusinessDate,CurrencyCode,Subtotal,DiscountTotal,TaxTotal,GrandTotal,IdempotencyKey,Notes,CustomerNameSnapshot)
            OUTPUT INSERTED.SalesInvoiceId
            SELECT @Id,@CompanyId,@BranchId,@WarehouseId,@CustomerId,@DocumentNo,0,@BusinessDate,@Currency,0,0,0,0,@Key,@Notes,
                   CASE WHEN @CustomerId IS NULL THEN @CustomerName ELSE (SELECT Name FROM pos.Customers WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND IsActive=1) END
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND IsActive=1)
              AND (@CustomerId IS NULL OR EXISTS(SELECT 1 FROM pos.Customers WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND IsActive=1));
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@Id",id);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",input.WarehouseId);
        cmd.Parameters.Add("@CustomerId",SqlDbType.UniqueIdentifier).Value=(object?)input.CustomerId??DBNull.Value;InventoryData.AddText(cmd,"@DocumentNo",input.DocumentNo,50);
        cmd.Parameters.Add("@BusinessDate",SqlDbType.Date).Value=input.BusinessDate.ToDateTime(TimeOnly.MinValue);cmd.Parameters.Add("@Currency",SqlDbType.Char,3).Value=input.CurrencyCode;
        InventoryData.AddText(cmd,"@Key",key,100);cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;cmd.Parameters.Add("@CustomerName",SqlDbType.NVarChar,200).Value=(object?)input.CustomerNameSnapshot??DBNull.Value;
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid created?Results.Created($"/api/companies/{companyId}/branches/{branchId}/sales-invoices/{created}",new{id=created}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="رقم الفاتورة أو مفتاح التكرار مستخدم بالفعل."});}
    }
    private static async Task<IResult> ListLines(Guid companyId,Guid branchId,Guid invoiceId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT l.SalesInvoiceLineId,l.LineNumber,l.ProductId,p.Sku,p.Name,l.UnitId,u.Name,l.Quantity,l.ConversionToBaseSnapshot,l.BaseQuantity,
                   l.UnitPrice,l.DiscountAmount,l.TaxProfileId,l.TaxRateSnapshot,l.TaxInclusiveSnapshot,l.TaxAmount,l.LineNet,l.LineTotal,l.COGSUnitCostSnapshot,l.COGSAmount,l.DescriptionSnapshot
            FROM pos.SalesInvoiceLines l INNER JOIN pos.SalesInvoices i ON i.CompanyId=l.CompanyId AND i.SalesInvoiceId=l.SalesInvoiceId
            INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=l.CompanyId AND u.UnitId=l.UnitId
            WHERE i.CompanyId=@CompanyId AND i.BranchId=@BranchId AND i.SalesInvoiceId=@InvoiceId ORDER BY l.LineNumber;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),lineNumber=rd.GetInt32(1),productId=rd.GetGuid(2),sku=rd.GetString(3),productName=rd.GetString(4),unitId=rd.GetGuid(5),unitName=rd.GetString(6),quantity=rd.GetDecimal(7),conversionToBase=rd.GetDecimal(8),baseQuantity=rd.GetDecimal(9),unitPrice=rd.GetDecimal(10),discountAmount=rd.GetDecimal(11),taxProfileId=rd.IsDBNull(12)?(Guid?)null:rd.GetGuid(12),taxRate=rd.GetDecimal(13),taxInclusive=rd.GetBoolean(14),taxAmount=rd.GetDecimal(15),lineNet=rd.GetDecimal(16),lineTotal=rd.GetDecimal(17),cogsUnitCost=rd.GetDecimal(18),cogsAmount=rd.GetDecimal(19),description=rd.IsDBNull(20)?null:rd.GetString(20)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> AddLine(Guid companyId,Guid branchId,Guid invoiceId,SalesInvoiceLineInput input,IConfiguration config,CancellationToken ct)
    {
        var validation=ValidateLine(input);if(validation is not null)return Results.BadRequest(new{error=validation});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var status=await ReadStatus(cn,tx,companyId,branchId,invoiceId,ct);if(status is null){await tx.RollbackAsync(ct);return Results.NotFound();}if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل فاتورة بيع غير مسودة."});}
        var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId,input.UnitId,ct);if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة أو المنتج لا يتتبع المخزون."});}
        var baseQty=InventoryData.RoundQuantity(input.Quantity*unit.ConversionToBase,unit.BaseDecimalPlaces);if(baseQty<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        var tax=await ReadTax(cn,tx,companyId,input.TaxProfileId,ct);if(input.TaxProfileId is not null&&tax is null){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="ملف الضريبة غير نشط أو لا يتبع الشركة."});}
        var totals=Calculate(input.Quantity,input.UnitPrice,input.DiscountAmount,tax?.Rate??0,tax?.IsInclusive??false);
        const string sql="""
            INSERT pos.SalesInvoiceLines(CompanyId,SalesInvoiceId,ProductId,LineNumber,Quantity,UnitPrice,DiscountAmount,TaxAmount,LineTotal,UnitId,ConversionToBaseSnapshot,BaseQuantity,TaxProfileId,TaxRateSnapshot,TaxInclusiveSnapshot,LineNet,DescriptionSnapshot)
            OUTPUT INSERTED.SalesInvoiceLineId
            SELECT @CompanyId,@InvoiceId,@ProductId,COALESCE(MAX(LineNumber),0)+1,@Quantity,@Price,@Discount,@TaxAmount,@LineTotal,@UnitId,@Factor,@BaseQty,@TaxId,@TaxRate,@TaxInclusive,@LineNet,@Description
            FROM pos.SalesInvoiceLines WHERE CompanyId=@CompanyId AND SalesInvoiceId=@InvoiceId;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);
        InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);AddMoney(cmd,"@Price",input.UnitPrice);AddMoney(cmd,"@Discount",input.DiscountAmount);AddMoney(cmd,"@TaxAmount",totals.TaxAmount);AddMoney(cmd,"@LineTotal",totals.LineTotal);
        InventoryData.AddGuid(cmd,"@UnitId",input.UnitId);InventoryData.AddDecimal(cmd,"@Factor",unit.ConversionToBase,19,6);InventoryData.AddDecimal(cmd,"@BaseQty",baseQty);
        cmd.Parameters.Add("@TaxId",SqlDbType.UniqueIdentifier).Value=(object?)input.TaxProfileId??DBNull.Value;AddRate(cmd,"@TaxRate",tax?.Rate??0);cmd.Parameters.Add("@TaxInclusive",SqlDbType.Bit).Value=tax?.IsInclusive??false;AddMoney(cmd,"@LineNet",totals.LineNet);
        cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??unit.ProductName;
        var id=(Guid)(await cmd.ExecuteScalarAsync(ct))!;await Recalculate(cn,tx,companyId,invoiceId,ct);await tx.CommitAsync(ct);
        return Results.Created($"/api/companies/{companyId}/branches/{branchId}/sales-invoices/{invoiceId}/lines/{id}",new{id,baseQuantity=baseQty,totals});
    }
    private static async Task<IResult> UpdateLine(Guid companyId,Guid branchId,Guid invoiceId,Guid lineId,SalesInvoiceLineInput input,IConfiguration config,CancellationToken ct)
    {
        var validation=ValidateLine(input);if(validation is not null)return Results.BadRequest(new{error=validation});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var status=await ReadStatus(cn,tx,companyId,branchId,invoiceId,ct);if(status is null){await tx.RollbackAsync(ct);return Results.NotFound();}if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل فاتورة بيع غير مسودة."});}
        var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId,input.UnitId,ct);if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة أو المنتج لا يتتبع المخزون."});}
        var baseQty=InventoryData.RoundQuantity(input.Quantity*unit.ConversionToBase,unit.BaseDecimalPlaces);if(baseQty<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        var tax=await ReadTax(cn,tx,companyId,input.TaxProfileId,ct);if(input.TaxProfileId is not null&&tax is null){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="ملف الضريبة غير نشط أو لا يتبع الشركة."});}
        var totals=Calculate(input.Quantity,input.UnitPrice,input.DiscountAmount,tax?.Rate??0,tax?.IsInclusive??false);
        const string sql="""
            UPDATE pos.SalesInvoiceLines SET ProductId=@ProductId,UnitId=@UnitId,Quantity=@Quantity,UnitPrice=@Price,DiscountAmount=@Discount,TaxAmount=@TaxAmount,LineTotal=@LineTotal,
                ConversionToBaseSnapshot=@Factor,BaseQuantity=@BaseQty,TaxProfileId=@TaxId,TaxRateSnapshot=@TaxRate,TaxInclusiveSnapshot=@TaxInclusive,LineNet=@LineNet,DescriptionSnapshot=@Description
            WHERE CompanyId=@CompanyId AND SalesInvoiceId=@InvoiceId AND SalesInvoiceLineId=@LineId;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);InventoryData.AddGuid(cmd,"@LineId",lineId);InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);InventoryData.AddGuid(cmd,"@UnitId",input.UnitId);
        InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);AddMoney(cmd,"@Price",input.UnitPrice);AddMoney(cmd,"@Discount",input.DiscountAmount);AddMoney(cmd,"@TaxAmount",totals.TaxAmount);AddMoney(cmd,"@LineTotal",totals.LineTotal);
        InventoryData.AddDecimal(cmd,"@Factor",unit.ConversionToBase,19,6);InventoryData.AddDecimal(cmd,"@BaseQty",baseQty);cmd.Parameters.Add("@TaxId",SqlDbType.UniqueIdentifier).Value=(object?)input.TaxProfileId??DBNull.Value;AddRate(cmd,"@TaxRate",tax?.Rate??0);cmd.Parameters.Add("@TaxInclusive",SqlDbType.Bit).Value=tax?.IsInclusive??false;AddMoney(cmd,"@LineNet",totals.LineNet);cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??unit.ProductName;
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}await Recalculate(cn,tx,companyId,invoiceId,ct);await tx.CommitAsync(ct);return Results.NoContent();
    }
    private static async Task<IResult> DeleteLine(Guid companyId,Guid branchId,Guid invoiceId,Guid lineId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        var status=await ReadStatus(cn,tx,companyId,branchId,invoiceId,ct);if(status is null){await tx.RollbackAsync(ct);return Results.NotFound();}if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن حذف سطور فاتورة بيع غير مسودة."});}
        await using var cmd=new SqlCommand("DELETE pos.SalesInvoiceLines WHERE CompanyId=@CompanyId AND SalesInvoiceId=@InvoiceId AND SalesInvoiceLineId=@LineId;",cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}await Recalculate(cn,tx,companyId,invoiceId,ct);await tx.CommitAsync(ct);return Results.NoContent();
    }
    private static async Task<IResult> PostInvoice(Guid companyId,Guid branchId,Guid invoiceId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        const string headerSql="SELECT WarehouseId,CustomerId,DocumentStatus,CONVERT(datetime2(3),BusinessDate) FROM pos.SalesInvoices WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND SalesInvoiceId=@InvoiceId;";
        await using var header=new SqlCommand(headerSql,cn,tx);InventoryData.AddGuid(header,"@CompanyId",companyId);InventoryData.AddGuid(header,"@BranchId",branchId);InventoryData.AddGuid(header,"@InvoiceId",invoiceId);
        Guid warehouseId;Guid? customerId;byte status;DateTime occurred;
        await using(var rd=await header.ExecuteReaderAsync(ct)){if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.NotFound();}warehouseId=rd.GetGuid(0);customerId=rd.IsDBNull(1)?null:rd.GetGuid(1);status=rd.GetByte(2);occurred=DateTime.SpecifyKind(rd.GetDateTime(3),DateTimeKind.Utc);}
        if(status==1){await tx.RollbackAsync(ct);return Results.NoContent();}if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="فاتورة البيع ليست في حالة مسودة."});}
        const string activeSql="""
            SELECT CASE WHEN EXISTS(SELECT 1 FROM pos.Companies c INNER JOIN pos.Branches b ON b.CompanyId=c.CompanyId AND b.BranchId=@BranchId
              INNER JOIN pos.Warehouses w ON w.CompanyId=c.CompanyId AND w.BranchId=b.BranchId AND w.WarehouseId=@WarehouseId
              WHERE c.CompanyId=@CompanyId AND c.IsActive=1 AND b.IsActive=1 AND w.IsActive=1
                AND (@CustomerId IS NULL OR EXISTS(SELECT 1 FROM pos.Customers WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND IsActive=1)))
            THEN 1 ELSE 0 END;
            """;
        await using(var active=new SqlCommand(activeSql,cn,tx)){InventoryData.AddGuid(active,"@CompanyId",companyId);InventoryData.AddGuid(active,"@BranchId",branchId);InventoryData.AddGuid(active,"@WarehouseId",warehouseId);active.Parameters.Add("@CustomerId",SqlDbType.UniqueIdentifier).Value=(object?)customerId??DBNull.Value;if(Convert.ToInt32(await active.ExecuteScalarAsync(ct))!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="الشركة أو الفرع أو المخزن أو العميل غير نشط."});}}
        if(await InventoryData.IsWarehouseCountLockedAsync(cn,tx,companyId,warehouseId,ct)){await tx.RollbackAsync(ct);return Results.Conflict(new{error="المخزن مقفل بسبب جرد مقدم."});}
        const string linesSql="SELECT SalesInvoiceLineId,ProductId,BaseQuantity FROM pos.SalesInvoiceLines WHERE CompanyId=@CompanyId AND SalesInvoiceId=@InvoiceId ORDER BY LineNumber;";
        await using var linesCmd=new SqlCommand(linesSql,cn,tx);InventoryData.AddGuid(linesCmd,"@CompanyId",companyId);InventoryData.AddGuid(linesCmd,"@InvoiceId",invoiceId);
        var lines=new List<SalesPostingLine>();await using(var rd=await linesCmd.ExecuteReaderAsync(ct))while(await rd.ReadAsync(ct))lines.Add(new(rd.GetGuid(0),rd.GetGuid(1),rd.GetDecimal(2)));
        if(lines.Count==0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن ترحيل فاتورة بيع بدون أصناف."});}
        try
        {
            foreach(var line in lines)
            {
                await using(var product=new SqlCommand("SELECT TrackInventory,IsActive FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId;",cn,tx)){InventoryData.AddGuid(product,"@CompanyId",companyId);InventoryData.AddGuid(product,"@ProductId",line.ProductId);await using var rd=await product.ExecuteReaderAsync(ct);if(!await rd.ReadAsync(ct)||!rd.GetBoolean(0)||!rd.GetBoolean(1))throw new InventoryRuleException("أحد المنتجات لم يعد نشطًا أو لا يتتبع المخزون.");}
                var balance=await InventoryData.LockBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,ct);
                if(balance.QuantityOnHand<line.BaseQuantity)throw new InventoryRuleException($"الرصيد غير كافٍ للمنتج {line.ProductId}. المتاح {balance.QuantityOnHand}.");
                var cogs=balance.AverageUnitCost;var cogsAmount=InventoryData.RoundCost(line.BaseQuantity*cogs);var newQty=balance.QuantityOnHand-line.BaseQuantity;var newAvg=newQty==0?0:balance.AverageUnitCost;
                await InventoryData.SaveBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,newQty,newAvg,ct);
                await using(var update=new SqlCommand("UPDATE pos.SalesInvoiceLines SET COGSUnitCostSnapshot=@Cost,COGSAmount=@Amount WHERE CompanyId=@CompanyId AND SalesInvoiceId=@InvoiceId AND SalesInvoiceLineId=@LineId;",cn,tx))
                {InventoryData.AddGuid(update,"@CompanyId",companyId);InventoryData.AddGuid(update,"@InvoiceId",invoiceId);InventoryData.AddGuid(update,"@LineId",line.LineId);AddMoney(update,"@Cost",cogs);AddMoney(update,"@Amount",cogsAmount);await update.ExecuteNonQueryAsync(ct);}
                await InventoryData.InsertMovementAsync(cn,tx,companyId,branchId,warehouseId,line.ProductId,2,-line.BaseQuantity,cogs,invoiceId,7,occurred,$"{invoiceId:N}:{line.LineId:N}",ct);
            }
            await using var post=new SqlCommand("UPDATE pos.SalesInvoices SET DocumentStatus=1,PostedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND SalesInvoiceId=@InvoiceId AND DocumentStatus=0;",cn,tx);
            InventoryData.AddGuid(post,"@CompanyId",companyId);InventoryData.AddGuid(post,"@InvoiceId",invoiceId);if(await post.ExecuteNonQueryAsync(ct)!=1)throw new InventoryRuleException("تعذر ترحيل فاتورة البيع.");
            await tx.CommitAsync(ct);return Results.NoContent();
        }
        catch(InventoryRuleException ex){await tx.RollbackAsync(ct);return Results.Conflict(new{error=ex.Message});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تم تسجيل حركة مخزون مرتبطة بهذه الفاتورة مسبقًا."});}
    }
    private static async Task<IResult> Cancel(Guid companyId,Guid branchId,Guid invoiceId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.SalesInvoices SET DocumentStatus=2 WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND SalesInvoiceId=@InvoiceId AND DocumentStatus=0;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);
        return await cmd.ExecuteNonQueryAsync(ct)>0?Results.NoContent():Results.Conflict(new{error="لا يمكن إلغاء فاتورة بيع غير مسودة أو غير موجودة."});
    }
    private static async Task<byte?> ReadStatus(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid branchId,Guid invoiceId,CancellationToken ct)
    {await using var cmd=new SqlCommand("SELECT DocumentStatus FROM pos.SalesInvoices WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND SalesInvoiceId=@InvoiceId;",cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);var value=await cmd.ExecuteScalarAsync(ct);return value is byte status?status:null;}
    private static async Task<(decimal Rate,bool IsInclusive)?> ReadTax(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid? taxId,CancellationToken ct)
    {if(taxId is null)return null;await using var cmd=new SqlCommand("SELECT Rate,IsInclusive FROM pos.TaxProfiles WHERE CompanyId=@CompanyId AND TaxProfileId=@TaxId AND IsActive=1;",cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@TaxId",taxId.Value);await using var rd=await cmd.ExecuteReaderAsync(ct);return await rd.ReadAsync(ct)?(rd.GetDecimal(0),rd.GetBoolean(1)):null;}
    private static async Task Recalculate(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid invoiceId,CancellationToken ct)
    {const string sql="UPDATE i SET Subtotal=COALESCE(x.Subtotal,0),DiscountTotal=COALESCE(x.DiscountTotal,0),TaxTotal=COALESCE(x.TaxTotal,0),GrandTotal=COALESCE(x.GrandTotal,0) FROM pos.SalesInvoices i OUTER APPLY(SELECT SUM(Quantity*UnitPrice) Subtotal,SUM(DiscountAmount) DiscountTotal,SUM(TaxAmount) TaxTotal,SUM(LineTotal) GrandTotal FROM pos.SalesInvoiceLines WHERE CompanyId=i.CompanyId AND SalesInvoiceId=i.SalesInvoiceId) x WHERE i.CompanyId=@CompanyId AND i.SalesInvoiceId=@InvoiceId AND i.DocumentStatus=0;";await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);await cmd.ExecuteNonQueryAsync(ct);}
    private static (decimal LineNet,decimal TaxAmount,decimal LineTotal) Calculate(decimal qty,decimal price,decimal discount,decimal rate,bool inclusive)
    {var gross=InventoryData.RoundCost(qty*price);var taxable=gross-discount;if(inclusive&&rate>0){var net=InventoryData.RoundCost(taxable/(1+rate/100m));var tax=InventoryData.RoundCost(taxable-net);return(net,tax,taxable);}var exclusiveTax=InventoryData.RoundCost(taxable*rate/100m);return(taxable,exclusiveTax,InventoryData.RoundCost(taxable+exclusiveTax));}
    private static string? ValidateLine(SalesInvoiceLineInput p){if(p.ProductId==Guid.Empty||p.UnitId==Guid.Empty||p.Quantity<=0||p.UnitPrice<0||p.DiscountAmount<0||p.Description?.Length>200)return "بيانات سطر البيع غير صالحة.";if(InventoryData.RoundCost(p.Quantity*p.UnitPrice)<p.DiscountAmount)return "الخصم أكبر من إجمالي السطر.";return null;}
    private static void AddMoney(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=19;p.Scale=4;p.Value=value;}
    private static void AddRate(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=9;p.Scale=4;p.Value=value;}
}
public sealed record SalesInvoiceInput(Guid WarehouseId,Guid? CustomerId,string DocumentNo,DateOnly BusinessDate,string CurrencyCode,string? Notes,string? CustomerNameSnapshot,string? IdempotencyKey);
public sealed record SalesInvoiceLineInput(Guid ProductId,Guid UnitId,decimal Quantity,decimal UnitPrice,decimal DiscountAmount,Guid? TaxProfileId,string? Description);
internal sealed record SalesPostingLine(Guid LineId,Guid ProductId,decimal BaseQuantity);
