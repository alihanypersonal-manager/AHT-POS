using System.Data;
using Microsoft.Data.SqlClient;

public static class PurchaseReturnEndpoints
{
    public static IEndpointRouteBuilder MapPurchaseReturnEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/branches/{branchId:guid}/purchase-returns");
        group.MapGet("",List);
        group.MapPost("",Create);
        group.MapGet("/{returnId:guid}/lines",ListLines);
        group.MapPost("/{returnId:guid}/lines",AddLine);
        group.MapDelete("/{returnId:guid}/lines/{lineId:guid}",DeleteLine);
        group.MapPost("/{returnId:guid}/post",PostReturn);
        group.MapDelete("/{returnId:guid}",Cancel);
        return endpoints;
    }

    private static async Task<IResult> List(Guid companyId,Guid branchId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT r.PurchaseReturnId,r.DocumentNo,r.SupplierId,s.Name,r.WarehouseId,r.PurchaseInvoiceId,r.BusinessDate,r.Status,
                   r.Subtotal,r.DiscountTotal,r.TaxTotal,r.GrandTotal,r.Notes,r.CreatedAtUtc,r.PostedAtUtc
            FROM pos.PurchaseReturns r INNER JOIN pos.Suppliers s ON s.CompanyId=r.CompanyId AND s.SupplierId=r.SupplierId
            WHERE r.CompanyId=@CompanyId AND r.BranchId=@BranchId ORDER BY r.BusinessDate DESC,r.CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),documentNo=rd.GetString(1),supplierId=rd.GetGuid(2),supplierName=rd.GetString(3),warehouseId=rd.GetGuid(4),purchaseInvoiceId=rd.IsDBNull(5)?(Guid?)null:rd.GetGuid(5),businessDate=rd.GetDateTime(6),status=rd.GetByte(7),subtotal=rd.GetDecimal(8),discountTotal=rd.GetDecimal(9),taxTotal=rd.GetDecimal(10),grandTotal=rd.GetDecimal(11),notes=rd.IsDBNull(12)?null:rd.GetString(12),createdAtUtc=rd.GetDateTime(13),postedAtUtc=rd.IsDBNull(14)?(DateTime?)null:rd.GetDateTime(14)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> Create(Guid companyId,Guid branchId,PurchaseReturnInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.SupplierId==Guid.Empty||input.WarehouseId==Guid.Empty||!InventoryData.Valid(input.DocumentNo,50)||input.Notes?.Length>500||input.IdempotencyKey?.Trim().Length>100)
            return Results.BadRequest(new{error="بيانات مرتجع المشتريات غير صالحة."});
        var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        const string sql="""
            INSERT pos.PurchaseReturns(CompanyId,BranchId,WarehouseId,SupplierId,PurchaseInvoiceId,DocumentNo,BusinessDate,Notes,IdempotencyKey)
            OUTPUT INSERTED.PurchaseReturnId
            SELECT @CompanyId,@BranchId,@WarehouseId,@SupplierId,@InvoiceId,@DocumentNo,@BusinessDate,@Notes,@Key
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Suppliers WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND IsActive=1)
              AND (@InvoiceId IS NULL OR EXISTS(SELECT 1 FROM pos.PurchaseInvoices WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND PurchaseInvoiceId=@InvoiceId AND Status=1));
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",input.WarehouseId);InventoryData.AddGuid(cmd,"@SupplierId",input.SupplierId);
        cmd.Parameters.Add("@InvoiceId",SqlDbType.UniqueIdentifier).Value=(object?)input.PurchaseInvoiceId??DBNull.Value;InventoryData.AddText(cmd,"@DocumentNo",input.DocumentNo,50);
        cmd.Parameters.Add("@BusinessDate",SqlDbType.Date).Value=input.BusinessDate.ToDateTime(TimeOnly.MinValue);cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;InventoryData.AddText(cmd,"@Key",key,100);
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/branches/{branchId}/purchase-returns/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="رقم المرتجع أو مفتاح التكرار مستخدم بالفعل."});}
    }

    private static async Task<IResult> ListLines(Guid companyId,Guid branchId,Guid returnId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT l.PurchaseReturnLineId,l.LineNumber,l.PurchaseInvoiceLineId,l.ProductId,p.Sku,p.Name,l.UnitId,u.Name,l.Quantity,
                   l.ConversionToBaseSnapshot,l.BaseQuantity,l.ReturnUnitPrice,l.TaxRateSnapshot,l.TaxInclusiveSnapshot,l.TaxAmount,l.LineNet,l.LineTotal,l.DescriptionSnapshot
            FROM pos.PurchaseReturnLines l
            INNER JOIN pos.PurchaseReturns r ON r.CompanyId=l.CompanyId AND r.PurchaseReturnId=l.PurchaseReturnId
            INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=l.CompanyId AND u.UnitId=l.UnitId
            WHERE r.CompanyId=@CompanyId AND r.BranchId=@BranchId AND r.PurchaseReturnId=@ReturnId ORDER BY l.LineNumber;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),lineNumber=rd.GetInt32(1),purchaseInvoiceLineId=rd.IsDBNull(2)?(Guid?)null:rd.GetGuid(2),productId=rd.GetGuid(3),sku=rd.GetString(4),productName=rd.GetString(5),unitId=rd.GetGuid(6),unitName=rd.GetString(7),quantity=rd.GetDecimal(8),conversionToBase=rd.GetDecimal(9),baseQuantity=rd.GetDecimal(10),returnUnitPrice=rd.GetDecimal(11),taxRate=rd.GetDecimal(12),taxInclusive=rd.GetBoolean(13),taxAmount=rd.GetDecimal(14),lineNet=rd.GetDecimal(15),lineTotal=rd.GetDecimal(16),description=rd.IsDBNull(17)?null:rd.GetString(17)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> AddLine(Guid companyId,Guid branchId,Guid returnId,PurchaseReturnLineInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.Quantity<=0||input.Description?.Length>200)return Results.BadRequest(new{error="كمية أو وصف سطر المرتجع غير صالح."});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,returnId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل مرتجع غير مسودة."});}
        Guid productId,unitId;decimal factor,unitPrice,taxRate;bool taxInclusive;byte decimals;string productName;
        if(input.PurchaseInvoiceLineId is Guid sourceLine)
        {
            const string sourceSql="""
                SELECT l.ProductId,l.UnitId,l.ConversionToBaseSnapshot,l.UnitCost,l.DiscountAmount,l.Quantity,l.TaxRateSnapshot,l.TaxInclusiveSnapshot,
                       u.DecimalPlaces,p.Name,i.PurchaseInvoiceId,i.SupplierId,i.Status
                FROM pos.PurchaseInvoiceLines l
                INNER JOIN pos.PurchaseInvoices i ON i.CompanyId=l.CompanyId AND i.PurchaseInvoiceId=l.PurchaseInvoiceId
                INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
                INNER JOIN pos.Units u ON u.CompanyId=p.CompanyId AND u.UnitId=p.UnitId
                WHERE l.CompanyId=@CompanyId AND l.PurchaseInvoiceLineId=@SourceLine;
                """;
            await using var source=new SqlCommand(sourceSql,cn,tx);InventoryData.AddGuid(source,"@CompanyId",companyId);InventoryData.AddGuid(source,"@SourceLine",sourceLine);
            await using var rd=await source.ExecuteReaderAsync(ct);
            if(!await rd.ReadAsync(ct)){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="سطر فاتورة الشراء الأصلية غير موجود."});}
            productId=rd.GetGuid(0);unitId=rd.GetGuid(1);factor=rd.GetDecimal(2);var originalPrice=rd.GetDecimal(3);var discount=rd.GetDecimal(4);var originalQty=rd.GetDecimal(5);taxRate=rd.GetDecimal(6);taxInclusive=rd.GetBoolean(7);decimals=rd.GetByte(8);productName=rd.GetString(9);
            var invoiceId=rd.GetGuid(10);var supplierId=rd.GetGuid(11);var invoiceStatus=rd.GetByte(12);
            if(header.Value.InvoiceId!=invoiceId||header.Value.SupplierId!=supplierId||invoiceStatus!=1){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.BadRequest(new{error="سطر الفاتورة لا يتبع المورد أو الفاتورة المحددة في المرتجع."});}
            if(input.Quantity>originalQty){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.BadRequest(new{error="كمية المرتجع أكبر من كمية سطر الفاتورة الأصلية."});}
            unitPrice=InventoryData.RoundCost(originalPrice-(discount/originalQty));
        }
        else
        {
            if(header.Value.InvoiceId is not null||input.ProductId is null||input.UnitId is null||input.ReturnUnitPrice is null||input.ReturnUnitPrice<0)
            {await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المرتجع المرتبط بفاتورة يتطلب اختيار سطر أصلي؛ والمرتجع الحر يتطلب منتجًا ووحدة وسعرًا."});}
            var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId.Value,input.UnitId.Value,ct);
            if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة أو المنتج لا يتتبع المخزون."});}
            productId=input.ProductId.Value;unitId=input.UnitId.Value;factor=unit.ConversionToBase;decimals=unit.BaseDecimalPlaces;productName=unit.ProductName;unitPrice=input.ReturnUnitPrice.Value;taxRate=0;taxInclusive=false;
        }
        var baseQty=InventoryData.RoundQuantity(input.Quantity*factor,decimals);
        if(baseQty<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        var totals=Calculate(input.Quantity,unitPrice,taxRate,taxInclusive);
        const string insert="""
            INSERT pos.PurchaseReturnLines(CompanyId,PurchaseReturnId,LineNumber,PurchaseInvoiceLineId,ProductId,UnitId,Quantity,ConversionToBaseSnapshot,BaseQuantity,ReturnUnitPrice,TaxRateSnapshot,TaxInclusiveSnapshot,TaxAmount,LineNet,LineTotal,DescriptionSnapshot)
            OUTPUT INSERTED.PurchaseReturnLineId
            SELECT @CompanyId,@ReturnId,COALESCE(MAX(LineNumber),0)+1,@SourceLine,@ProductId,@UnitId,@Quantity,@Factor,@BaseQty,@UnitPrice,@TaxRate,@TaxInclusive,@TaxAmount,@LineNet,@LineTotal,@Description
            FROM pos.PurchaseReturnLines WHERE CompanyId=@CompanyId AND PurchaseReturnId=@ReturnId;
            """;
        await using var cmd=new SqlCommand(insert,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);
        cmd.Parameters.Add("@SourceLine",SqlDbType.UniqueIdentifier).Value=(object?)input.PurchaseInvoiceLineId??DBNull.Value;InventoryData.AddGuid(cmd,"@ProductId",productId);InventoryData.AddGuid(cmd,"@UnitId",unitId);
        InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);InventoryData.AddDecimal(cmd,"@Factor",factor,19,6);InventoryData.AddDecimal(cmd,"@BaseQty",baseQty);AddMoney(cmd,"@UnitPrice",unitPrice);AddRate(cmd,"@TaxRate",taxRate);
        cmd.Parameters.Add("@TaxInclusive",SqlDbType.Bit).Value=taxInclusive;AddMoney(cmd,"@TaxAmount",totals.TaxAmount);AddMoney(cmd,"@LineNet",totals.LineNet);AddMoney(cmd,"@LineTotal",totals.LineTotal);
        cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??productName;
        var id=(Guid)(await cmd.ExecuteScalarAsync(ct))!;await Recalculate(cn,tx,companyId,returnId,ct);await tx.CommitAsync(ct);
        return Results.Created($"/api/companies/{companyId}/branches/{branchId}/purchase-returns/{returnId}/lines/{id}",new{id,baseQuantity=baseQty,totals});
    }

    private static async Task<IResult> DeleteLine(Guid companyId,Guid branchId,Guid returnId,Guid lineId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,returnId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن حذف سطور مرتجع غير مسودة."});}
        await using var cmd=new SqlCommand("DELETE pos.PurchaseReturnLines WHERE CompanyId=@CompanyId AND PurchaseReturnId=@ReturnId AND PurchaseReturnLineId=@LineId;",cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await Recalculate(cn,tx,companyId,returnId,ct);await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> PostReturn(Guid companyId,Guid branchId,Guid returnId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        const string headerSql="SELECT WarehouseId,SupplierId,PurchaseInvoiceId,Status,CONVERT(datetime2(3),BusinessDate) FROM pos.PurchaseReturns WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND PurchaseReturnId=@ReturnId;";
        await using var headerCmd=new SqlCommand(headerSql,cn,tx);InventoryData.AddGuid(headerCmd,"@CompanyId",companyId);InventoryData.AddGuid(headerCmd,"@BranchId",branchId);InventoryData.AddGuid(headerCmd,"@ReturnId",returnId);
        Guid warehouseId,supplierId;Guid? invoiceId;byte status;DateTime occurred;
        await using(var rd=await headerCmd.ExecuteReaderAsync(ct))
        {
            if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.NotFound();}
            warehouseId=rd.GetGuid(0);supplierId=rd.GetGuid(1);invoiceId=rd.IsDBNull(2)?null:rd.GetGuid(2);status=rd.GetByte(3);occurred=DateTime.SpecifyKind(rd.GetDateTime(4),DateTimeKind.Utc);
        }
        if(status==1){await tx.RollbackAsync(ct);return Results.NoContent();}
        if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="مرتجع المشتريات ليس في حالة مسودة."});}
        if(await InventoryData.IsWarehouseCountLockedAsync(cn,tx,companyId,warehouseId,ct)){await tx.RollbackAsync(ct);return Results.Conflict(new{error="المخزن مقفل بسبب جرد مقدم."});}
        const string activeSql="""
            SELECT CASE WHEN EXISTS(
                SELECT 1 FROM pos.Companies c
                INNER JOIN pos.Branches b ON b.CompanyId=c.CompanyId AND b.BranchId=@BranchId
                INNER JOIN pos.Warehouses w ON w.CompanyId=c.CompanyId AND w.BranchId=b.BranchId AND w.WarehouseId=@WarehouseId
                INNER JOIN pos.Suppliers s ON s.CompanyId=c.CompanyId AND s.SupplierId=@SupplierId
                WHERE c.CompanyId=@CompanyId AND c.IsActive=1 AND b.IsActive=1 AND w.IsActive=1 AND s.IsActive=1
            ) THEN 1 ELSE 0 END;
            """;
        await using(var active=new SqlCommand(activeSql,cn,tx))
        {
            InventoryData.AddGuid(active,"@CompanyId",companyId);InventoryData.AddGuid(active,"@BranchId",branchId);InventoryData.AddGuid(active,"@SupplierId",supplierId);InventoryData.AddGuid(active,"@WarehouseId",warehouseId);
            if(Convert.ToInt32(await active.ExecuteScalarAsync(ct))!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="الشركة أو الفرع أو المخزن أو المورد غير نشط."});}
        }
        if(invoiceId is Guid linkedInvoice)
        {
            await using var sourceInvoice=new SqlCommand("SELECT SupplierId,Status FROM pos.PurchaseInvoices WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND PurchaseInvoiceId=@InvoiceId;",cn,tx);
            InventoryData.AddGuid(sourceInvoice,"@CompanyId",companyId);InventoryData.AddGuid(sourceInvoice,"@InvoiceId",linkedInvoice);
            await using var sourceReader=await sourceInvoice.ExecuteReaderAsync(ct);
            if(!await sourceReader.ReadAsync(ct)||sourceReader.GetGuid(0)!=supplierId||sourceReader.GetByte(1)!=1)
            {await sourceReader.DisposeAsync();await tx.RollbackAsync(ct);return Results.Conflict(new{error="فاتورة المصدر غير مرحلة أو لا تتبع المورد المحدد."});}
        }
        const string linesSql="SELECT PurchaseReturnLineId,PurchaseInvoiceLineId,ProductId,BaseQuantity,Quantity FROM pos.PurchaseReturnLines WHERE CompanyId=@CompanyId AND PurchaseReturnId=@ReturnId ORDER BY LineNumber;";
        await using var linesCmd=new SqlCommand(linesSql,cn,tx);InventoryData.AddGuid(linesCmd,"@CompanyId",companyId);InventoryData.AddGuid(linesCmd,"@ReturnId",returnId);
        var lines=new List<ReturnPostingLine>();await using(var rd=await linesCmd.ExecuteReaderAsync(ct))while(await rd.ReadAsync(ct))lines.Add(new(rd.GetGuid(0),rd.IsDBNull(1)?null:rd.GetGuid(1),rd.GetGuid(2),rd.GetDecimal(3),rd.GetDecimal(4)));
        if(lines.Count==0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن ترحيل مرتجع بدون سطور."});}
        try
        {
            foreach(var line in lines)
            {
                if(invoiceId is not null&&line.InvoiceLineId is null)throw new InventoryRuleException("كل سطور المرتجع المرتبط بفاتورة يجب أن تشير إلى سطر أصلي.");
                if(invoiceId is null&&line.InvoiceLineId is not null)throw new InventoryRuleException("لا يمكن ربط سطر بفاتورة في مرتجع غير مرتبط.");
                if(line.InvoiceLineId is Guid sourceLine)
                {
                    const string remainingSql="""
                        SELECT original.Quantity-COALESCE((SELECT SUM(rl.Quantity) FROM pos.PurchaseReturnLines rl
                          INNER JOIN pos.PurchaseReturns r ON r.CompanyId=rl.CompanyId AND r.PurchaseReturnId=rl.PurchaseReturnId
                          WHERE rl.CompanyId=original.CompanyId AND rl.PurchaseInvoiceLineId=original.PurchaseInvoiceLineId AND r.Status=1),0)
                        FROM pos.PurchaseInvoiceLines original WITH (UPDLOCK,HOLDLOCK)
                        WHERE original.CompanyId=@CompanyId AND original.PurchaseInvoiceLineId=@SourceLine;
                        """;
                    await using var remaining=new SqlCommand(remainingSql,cn,tx);InventoryData.AddGuid(remaining,"@CompanyId",companyId);InventoryData.AddGuid(remaining,"@SourceLine",sourceLine);
                    var value=await remaining.ExecuteScalarAsync(ct);if(value is null||value is DBNull||line.Quantity>Convert.ToDecimal(value))throw new InventoryRuleException("كمية المرتجع تتجاوز الكمية المتبقية من سطر فاتورة الشراء.");
                }
                await using(var product=new SqlCommand("SELECT TrackInventory,IsActive FROM pos.Products WHERE CompanyId=@CompanyId AND ProductId=@ProductId;",cn,tx))
                {
                    InventoryData.AddGuid(product,"@CompanyId",companyId);InventoryData.AddGuid(product,"@ProductId",line.ProductId);await using var rd=await product.ExecuteReaderAsync(ct);
                    if(!await rd.ReadAsync(ct)||!rd.GetBoolean(0)||!rd.GetBoolean(1))throw new InventoryRuleException("أحد المنتجات لم يعد نشطًا أو لا يتتبع المخزون.");
                }
                var balance=await InventoryData.LockBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,ct);
                if(balance.QuantityOnHand<line.BaseQuantity)throw new InventoryRuleException($"الرصيد غير كافٍ لإرجاع المنتج {line.ProductId} إلى المورد.");
                var newQty=balance.QuantityOnHand-line.BaseQuantity;var avg=newQty==0?0:balance.AverageUnitCost;
                await InventoryData.SaveBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,newQty,avg,ct);
                await InventoryData.InsertMovementAsync(cn,tx,companyId,branchId,warehouseId,line.ProductId,2,-line.BaseQuantity,balance.AverageUnitCost,returnId,6,occurred,$"{returnId:N}:{line.LineId:N}",ct);
            }
            await using var post=new SqlCommand("UPDATE pos.PurchaseReturns SET Status=1,PostedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND PurchaseReturnId=@ReturnId AND Status=0;",cn,tx);
            InventoryData.AddGuid(post,"@CompanyId",companyId);InventoryData.AddGuid(post,"@ReturnId",returnId);if(await post.ExecuteNonQueryAsync(ct)!=1)throw new InventoryRuleException("تعذر ترحيل مرتجع المشتريات.");
            await tx.CommitAsync(ct);return Results.NoContent();
        }
        catch(InventoryRuleException ex){await tx.RollbackAsync(ct);return Results.Conflict(new{error=ex.Message});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تم تسجيل حركة مخزون مرتبطة بهذا المرتجع مسبقًا."});}
    }

    private static async Task<IResult> Cancel(Guid companyId,Guid branchId,Guid returnId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.PurchaseReturns SET Status=2 WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND PurchaseReturnId=@ReturnId AND Status=0;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن إلغاء مرتجع غير مسودة أو غير موجود."});
    }

    private static async Task<(byte Status,Guid SupplierId,Guid? InvoiceId)?> ReadHeader(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid branchId,Guid returnId,CancellationToken ct)
    {
        const string sql="SELECT Status,SupplierId,PurchaseInvoiceId FROM pos.PurchaseReturns WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND PurchaseReturnId=@ReturnId;";
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);return await rd.ReadAsync(ct)?(rd.GetByte(0),rd.GetGuid(1),rd.IsDBNull(2)?null:rd.GetGuid(2)):null;
    }

    private static async Task Recalculate(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid returnId,CancellationToken ct)
    {
        const string sql="""
            UPDATE r SET Subtotal=COALESCE(x.Subtotal,0),TaxTotal=COALESCE(x.TaxTotal,0),GrandTotal=COALESCE(x.GrandTotal,0)
            FROM pos.PurchaseReturns r OUTER APPLY(
                SELECT SUM(Quantity*ReturnUnitPrice) Subtotal,SUM(TaxAmount) TaxTotal,SUM(LineTotal) GrandTotal
                FROM pos.PurchaseReturnLines WHERE CompanyId=r.CompanyId AND PurchaseReturnId=r.PurchaseReturnId
            ) x WHERE r.CompanyId=@CompanyId AND r.PurchaseReturnId=@ReturnId AND r.Status=0;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@ReturnId",returnId);await cmd.ExecuteNonQueryAsync(ct);
    }

    private static (decimal LineNet,decimal TaxAmount,decimal LineTotal) Calculate(decimal quantity,decimal unitPrice,decimal taxRate,bool inclusive)
    {
        var gross=InventoryData.RoundCost(quantity*unitPrice);
        if(inclusive&&taxRate>0){var net=InventoryData.RoundCost(gross/(1+(taxRate/100m)));var tax=InventoryData.RoundCost(gross-net);return(net,tax,gross);}
        var exclusiveTax=InventoryData.RoundCost(gross*taxRate/100m);return(gross,exclusiveTax,InventoryData.RoundCost(gross+exclusiveTax));
    }
    private static void AddMoney(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=19;p.Scale=4;p.Value=value;}
    private static void AddRate(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=9;p.Scale=4;p.Value=value;}
}
public sealed record PurchaseReturnInput(Guid SupplierId,Guid WarehouseId,Guid? PurchaseInvoiceId,string DocumentNo,DateOnly BusinessDate,string? Notes,string? IdempotencyKey);
public sealed record PurchaseReturnLineInput(Guid? PurchaseInvoiceLineId,Guid? ProductId,Guid? UnitId,decimal Quantity,decimal? ReturnUnitPrice,string? Description);
internal sealed record ReturnPostingLine(Guid LineId,Guid? InvoiceLineId,Guid ProductId,decimal BaseQuantity,decimal Quantity);
