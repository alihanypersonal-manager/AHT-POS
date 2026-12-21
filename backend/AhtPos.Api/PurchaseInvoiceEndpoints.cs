using System.Data;
using Microsoft.Data.SqlClient;

public static class PurchaseInvoiceEndpoints
{
    public static IEndpointRouteBuilder MapPurchaseInvoiceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/branches/{branchId:guid}/purchase-invoices");
        group.MapGet("",List);
        group.MapPost("",Create);
        group.MapGet("/{invoiceId:guid}/lines",ListLines);
        group.MapPost("/{invoiceId:guid}/lines",AddLine);
        group.MapPut("/{invoiceId:guid}/lines/{lineId:guid}",UpdateLine);
        group.MapDelete("/{invoiceId:guid}/lines/{lineId:guid}",DeleteLine);
        group.MapPost("/{invoiceId:guid}/post",PostInvoice);
        group.MapDelete("/{invoiceId:guid}",Cancel);
        return endpoints;
    }

    private static async Task<IResult> List(Guid companyId,Guid branchId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT i.PurchaseInvoiceId,i.DocumentNo,i.SupplierInvoiceNo,i.SupplierId,s.Name,i.WarehouseId,i.BusinessDate,i.DueDate,
                   i.Status,i.Subtotal,i.DiscountTotal,i.TaxTotal,i.GrandTotal,i.Notes,i.CreatedAtUtc,i.PostedAtUtc
            FROM pos.PurchaseInvoices i INNER JOIN pos.Suppliers s ON s.CompanyId=i.CompanyId AND s.SupplierId=i.SupplierId
            WHERE i.CompanyId=@CompanyId AND i.BranchId=@BranchId ORDER BY i.BusinessDate DESC,i.CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),documentNo=rd.GetString(1),supplierInvoiceNo=rd.IsDBNull(2)?null:rd.GetString(2),supplierId=rd.GetGuid(3),supplierName=rd.GetString(4),warehouseId=rd.GetGuid(5),businessDate=rd.GetDateTime(6),dueDate=rd.IsDBNull(7)?(DateTime?)null:rd.GetDateTime(7),status=rd.GetByte(8),subtotal=rd.GetDecimal(9),discountTotal=rd.GetDecimal(10),taxTotal=rd.GetDecimal(11),grandTotal=rd.GetDecimal(12),notes=rd.IsDBNull(13)?null:rd.GetString(13),createdAtUtc=rd.GetDateTime(14),postedAtUtc=rd.IsDBNull(15)?(DateTime?)null:rd.GetDateTime(15)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> Create(Guid companyId,Guid branchId,PurchaseInvoiceInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.SupplierId==Guid.Empty||input.WarehouseId==Guid.Empty||!InventoryData.Valid(input.DocumentNo,50)||input.SupplierInvoiceNo?.Length>80||input.Notes?.Length>500||input.IdempotencyKey?.Trim().Length>100)
            return Results.BadRequest(new{error="بيانات فاتورة المشتريات غير صالحة."});
        var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        const string sql="""
            INSERT pos.PurchaseInvoices(CompanyId,BranchId,WarehouseId,SupplierId,DocumentNo,SupplierInvoiceNo,BusinessDate,DueDate,Notes,IdempotencyKey)
            OUTPUT INSERTED.PurchaseInvoiceId
            SELECT @CompanyId,@BranchId,@WarehouseId,@SupplierId,@DocumentNo,@SupplierInvoiceNo,@BusinessDate,@DueDate,@Notes,@Key
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@WarehouseId AND IsActive=1)
              AND EXISTS(SELECT 1 FROM pos.Suppliers WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND IsActive=1);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@WarehouseId",input.WarehouseId);InventoryData.AddGuid(cmd,"@SupplierId",input.SupplierId);
        InventoryData.AddText(cmd,"@DocumentNo",input.DocumentNo,50);
        cmd.Parameters.Add("@SupplierInvoiceNo",SqlDbType.NVarChar,80).Value=(object?)input.SupplierInvoiceNo??DBNull.Value;
        cmd.Parameters.Add("@BusinessDate",SqlDbType.Date).Value=input.BusinessDate.ToDateTime(TimeOnly.MinValue);
        cmd.Parameters.Add("@DueDate",SqlDbType.Date).Value=input.DueDate is DateOnly due?due.ToDateTime(TimeOnly.MinValue):DBNull.Value;
        cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;InventoryData.AddText(cmd,"@Key",key,100);
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/branches/{branchId}/purchase-invoices/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="رقم الفاتورة أو مفتاح التكرار مستخدم بالفعل."});}
    }

    private static async Task<IResult> ListLines(Guid companyId,Guid branchId,Guid invoiceId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT l.PurchaseInvoiceLineId,l.LineNumber,l.ProductId,p.Sku,p.Name,l.UnitId,u.Name,l.Quantity,l.ConversionToBaseSnapshot,l.BaseQuantity,
                   l.UnitCost,l.DiscountAmount,l.TaxProfileId,l.TaxRateSnapshot,l.TaxInclusiveSnapshot,l.TaxAmount,l.LineNet,l.LineTotal,l.DescriptionSnapshot
            FROM pos.PurchaseInvoiceLines l
            INNER JOIN pos.PurchaseInvoices i ON i.CompanyId=l.CompanyId AND i.PurchaseInvoiceId=l.PurchaseInvoiceId
            INNER JOIN pos.Products p ON p.CompanyId=l.CompanyId AND p.ProductId=l.ProductId
            INNER JOIN pos.Units u ON u.CompanyId=l.CompanyId AND u.UnitId=l.UnitId
            WHERE i.CompanyId=@CompanyId AND i.BranchId=@BranchId AND i.PurchaseInvoiceId=@InvoiceId ORDER BY l.LineNumber;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),lineNumber=rd.GetInt32(1),productId=rd.GetGuid(2),sku=rd.GetString(3),productName=rd.GetString(4),unitId=rd.GetGuid(5),unitName=rd.GetString(6),quantity=rd.GetDecimal(7),conversionToBase=rd.GetDecimal(8),baseQuantity=rd.GetDecimal(9),unitCost=rd.GetDecimal(10),discountAmount=rd.GetDecimal(11),taxProfileId=rd.IsDBNull(12)?(Guid?)null:rd.GetGuid(12),taxRate=rd.GetDecimal(13),taxInclusive=rd.GetBoolean(14),taxAmount=rd.GetDecimal(15),lineNet=rd.GetDecimal(16),lineTotal=rd.GetDecimal(17),description=rd.IsDBNull(18)?null:rd.GetString(18)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> AddLine(Guid companyId,Guid branchId,Guid invoiceId,PurchaseInvoiceLineInput input,IConfiguration config,CancellationToken ct)
    {
        var validation=ValidateLine(input);if(validation is not null)return Results.BadRequest(new{error=validation});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,invoiceId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل فاتورة مشتريات غير مسودة."});}
        var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId,input.UnitId,ct);
        if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة، أو المنتج لا يتتبع المخزون."});}
        var baseQty=InventoryData.RoundQuantity(input.Quantity*unit.ConversionToBase,unit.BaseDecimalPlaces);
        if(baseQty<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        var tax=await ReadTax(cn,tx,companyId,input.TaxProfileId,ct);
        if(input.TaxProfileId is not null&&tax is null){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="ملف الضريبة غير نشط أو لا يتبع الشركة."});}
        var totals=Calculate(input.Quantity,input.UnitCost,input.DiscountAmount,tax?.Rate??0,tax?.IsInclusive??false);
        const string sql="""
            INSERT pos.PurchaseInvoiceLines(CompanyId,PurchaseInvoiceId,LineNumber,ProductId,UnitId,Quantity,ConversionToBaseSnapshot,BaseQuantity,UnitCost,DiscountAmount,TaxProfileId,TaxRateSnapshot,TaxInclusiveSnapshot,TaxAmount,LineNet,LineTotal,DescriptionSnapshot)
            OUTPUT INSERTED.PurchaseInvoiceLineId
            SELECT @CompanyId,@InvoiceId,COALESCE(MAX(LineNumber),0)+1,@ProductId,@UnitId,@Quantity,@Factor,@BaseQty,@UnitCost,@Discount,@TaxId,@TaxRate,@TaxInclusive,@TaxAmount,@LineNet,@LineTotal,@Description
            FROM pos.PurchaseInvoiceLines WHERE CompanyId=@CompanyId AND PurchaseInvoiceId=@InvoiceId;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);
        InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);InventoryData.AddGuid(cmd,"@UnitId",input.UnitId);InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);
        InventoryData.AddDecimal(cmd,"@Factor",unit.ConversionToBase,19,6);InventoryData.AddDecimal(cmd,"@BaseQty",baseQty);
        AddMoney(cmd,"@UnitCost",input.UnitCost);AddMoney(cmd,"@Discount",input.DiscountAmount);
        cmd.Parameters.Add("@TaxId",SqlDbType.UniqueIdentifier).Value=(object?)input.TaxProfileId??DBNull.Value;
        AddTaxRate(cmd,"@TaxRate",tax?.Rate??0);cmd.Parameters.Add("@TaxInclusive",SqlDbType.Bit).Value=tax?.IsInclusive??false;
        AddMoney(cmd,"@TaxAmount",totals.TaxAmount);AddMoney(cmd,"@LineNet",totals.LineNet);AddMoney(cmd,"@LineTotal",totals.LineTotal);
        cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??unit.ProductName;
        var id=(Guid)(await cmd.ExecuteScalarAsync(ct))!;await Recalculate(cn,tx,companyId,invoiceId,ct);await tx.CommitAsync(ct);
        return Results.Created($"/api/companies/{companyId}/branches/{branchId}/purchase-invoices/{invoiceId}/lines/{id}",new{id,baseQuantity=baseQty,totals});
    }

    private static async Task<IResult> UpdateLine(Guid companyId,Guid branchId,Guid invoiceId,Guid lineId,PurchaseInvoiceLineInput input,IConfiguration config,CancellationToken ct)
    {
        var validation=ValidateLine(input);if(validation is not null)return Results.BadRequest(new{error=validation});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,invoiceId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن تعديل فاتورة مشتريات غير مسودة."});}
        var unit=await InventoryData.ResolveProductUnitAsync(cn,tx,companyId,input.ProductId,input.UnitId,ct);
        if(unit is null||!unit.TrackInventory){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="المنتج أو الوحدة غير نشطة، أو المنتج لا يتتبع المخزون."});}
        var baseQty=InventoryData.RoundQuantity(input.Quantity*unit.ConversionToBase,unit.BaseDecimalPlaces);
        if(baseQty<=0){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="الكمية بعد التحويل إلى الوحدة الأساسية يجب أن تكون أكبر من صفر."});}
        var tax=await ReadTax(cn,tx,companyId,input.TaxProfileId,ct);
        if(input.TaxProfileId is not null&&tax is null){await tx.RollbackAsync(ct);return Results.BadRequest(new{error="ملف الضريبة غير نشط أو لا يتبع الشركة."});}
        var totals=Calculate(input.Quantity,input.UnitCost,input.DiscountAmount,tax?.Rate??0,tax?.IsInclusive??false);
        const string sql="""
            UPDATE pos.PurchaseInvoiceLines SET ProductId=@ProductId,UnitId=@UnitId,Quantity=@Quantity,ConversionToBaseSnapshot=@Factor,BaseQuantity=@BaseQty,
                UnitCost=@UnitCost,DiscountAmount=@Discount,TaxProfileId=@TaxId,TaxRateSnapshot=@TaxRate,TaxInclusiveSnapshot=@TaxInclusive,
                TaxAmount=@TaxAmount,LineNet=@LineNet,LineTotal=@LineTotal,DescriptionSnapshot=@Description
            WHERE CompanyId=@CompanyId AND PurchaseInvoiceId=@InvoiceId AND PurchaseInvoiceLineId=@LineId;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        InventoryData.AddGuid(cmd,"@ProductId",input.ProductId);InventoryData.AddGuid(cmd,"@UnitId",input.UnitId);InventoryData.AddDecimal(cmd,"@Quantity",input.Quantity);InventoryData.AddDecimal(cmd,"@Factor",unit.ConversionToBase,19,6);InventoryData.AddDecimal(cmd,"@BaseQty",baseQty);
        AddMoney(cmd,"@UnitCost",input.UnitCost);AddMoney(cmd,"@Discount",input.DiscountAmount);cmd.Parameters.Add("@TaxId",SqlDbType.UniqueIdentifier).Value=(object?)input.TaxProfileId??DBNull.Value;
        AddTaxRate(cmd,"@TaxRate",tax?.Rate??0);cmd.Parameters.Add("@TaxInclusive",SqlDbType.Bit).Value=tax?.IsInclusive??false;
        AddMoney(cmd,"@TaxAmount",totals.TaxAmount);AddMoney(cmd,"@LineNet",totals.LineNet);AddMoney(cmd,"@LineTotal",totals.LineTotal);cmd.Parameters.Add("@Description",SqlDbType.NVarChar,200).Value=(object?)input.Description??unit.ProductName;
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await Recalculate(cn,tx,companyId,invoiceId,ct);await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> DeleteLine(Guid companyId,Guid branchId,Guid invoiceId,Guid lineId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(ct);
        var header=await ReadHeader(cn,tx,companyId,branchId,invoiceId,ct);
        if(header is null){await tx.RollbackAsync(ct);return Results.NotFound();}
        if(header.Value.Status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن حذف سطور فاتورة غير مسودة."});}
        await using var cmd=new SqlCommand("DELETE pos.PurchaseInvoiceLines WHERE CompanyId=@CompanyId AND PurchaseInvoiceId=@InvoiceId AND PurchaseInvoiceLineId=@LineId;",cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);InventoryData.AddGuid(cmd,"@LineId",lineId);
        if(await cmd.ExecuteNonQueryAsync(ct)==0){await tx.RollbackAsync(ct);return Results.NotFound();}
        await Recalculate(cn,tx,companyId,invoiceId,ct);await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> PostInvoice(Guid companyId,Guid branchId,Guid invoiceId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        const string headerSql="SELECT WarehouseId,SupplierId,Status,OccurredAtUtc=CONVERT(datetime2(3),BusinessDate) FROM pos.PurchaseInvoices WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND PurchaseInvoiceId=@InvoiceId;";
        await using var headerCmd=new SqlCommand(headerSql,cn,tx);InventoryData.AddGuid(headerCmd,"@CompanyId",companyId);InventoryData.AddGuid(headerCmd,"@BranchId",branchId);InventoryData.AddGuid(headerCmd,"@InvoiceId",invoiceId);
        Guid warehouseId,supplierId;byte status;DateTime occurred;
        await using(var rd=await headerCmd.ExecuteReaderAsync(ct))
        {
            if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.NotFound();}
            warehouseId=rd.GetGuid(0);supplierId=rd.GetGuid(1);status=rd.GetByte(2);occurred=DateTime.SpecifyKind(rd.GetDateTime(3),DateTimeKind.Utc);
        }
        if(status==1){await tx.RollbackAsync(ct);return Results.NoContent();}
        if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="فاتورة المشتريات ليست في حالة مسودة."});}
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
            InventoryData.AddGuid(active,"@CompanyId",companyId);InventoryData.AddGuid(active,"@BranchId",branchId);InventoryData.AddGuid(active,"@WarehouseId",warehouseId);InventoryData.AddGuid(active,"@SupplierId",supplierId);
            if(Convert.ToInt32(await active.ExecuteScalarAsync(ct))!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="الشركة أو الفرع أو المخزن أو المورد غير نشط."});}
        }
        if(await InventoryData.IsWarehouseCountLockedAsync(cn,tx,companyId,warehouseId,ct)){await tx.RollbackAsync(ct);return Results.Conflict(new{error="المخزن مقفل بسبب جرد مقدم."});}
        const string linesSql="SELECT PurchaseInvoiceLineId,ProductId,BaseQuantity,LineNet FROM pos.PurchaseInvoiceLines WHERE CompanyId=@CompanyId AND PurchaseInvoiceId=@InvoiceId ORDER BY LineNumber;";
        await using var linesCmd=new SqlCommand(linesSql,cn,tx);InventoryData.AddGuid(linesCmd,"@CompanyId",companyId);InventoryData.AddGuid(linesCmd,"@InvoiceId",invoiceId);
        var lines=new List<PurchasePostingLine>();await using(var rd=await linesCmd.ExecuteReaderAsync(ct))while(await rd.ReadAsync(ct))lines.Add(new(rd.GetGuid(0),rd.GetGuid(1),rd.GetDecimal(2),rd.GetDecimal(3)));
        if(lines.Count==0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يمكن ترحيل فاتورة مشتريات بدون سطور."});}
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
                var balance=await InventoryData.LockBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,ct);
                var cost=InventoryData.RoundCost(line.LineNet/line.BaseQuantity);
                var newQty=balance.QuantityOnHand+line.BaseQuantity;
                var newAvg=InventoryData.RoundCost(((balance.QuantityOnHand*balance.AverageUnitCost)+(line.BaseQuantity*cost))/newQty);
                await InventoryData.SaveBalanceAsync(cn,tx,companyId,warehouseId,line.ProductId,newQty,newAvg,ct);
                await InventoryData.InsertMovementAsync(cn,tx,companyId,branchId,warehouseId,line.ProductId,1,line.BaseQuantity,cost,invoiceId,5,occurred,$"{invoiceId:N}:{line.LineId:N}",ct);
            }
            await using var post=new SqlCommand("UPDATE pos.PurchaseInvoices SET Status=1,PostedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND PurchaseInvoiceId=@InvoiceId AND Status=0;",cn,tx);
            InventoryData.AddGuid(post,"@CompanyId",companyId);InventoryData.AddGuid(post,"@InvoiceId",invoiceId);
            if(await post.ExecuteNonQueryAsync(ct)!=1)throw new InventoryRuleException("تعذر ترحيل فاتورة المشتريات.");
            await tx.CommitAsync(ct);return Results.NoContent();
        }
        catch(InventoryRuleException ex){await tx.RollbackAsync(ct);return Results.Conflict(new{error=ex.Message});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تم تسجيل حركة مخزون مرتبطة بهذه الفاتورة مسبقًا."});}
    }

    private static async Task<IResult> Cancel(Guid companyId,Guid branchId,Guid invoiceId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.PurchaseInvoices SET Status=2 WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND PurchaseInvoiceId=@InvoiceId AND Status=0;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن إلغاء فاتورة مشتريات غير مسودة أو غير موجودة."});
    }

    private static async Task<(byte Status,Guid SupplierId,Guid WarehouseId)?> ReadHeader(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid branchId,Guid invoiceId,CancellationToken ct)
    {
        const string sql="SELECT Status,SupplierId,WarehouseId FROM pos.PurchaseInvoices WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND PurchaseInvoiceId=@InvoiceId;";
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",branchId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);return await rd.ReadAsync(ct)?(rd.GetByte(0),rd.GetGuid(1),rd.GetGuid(2)):null;
    }

    private static async Task<(decimal Rate,bool IsInclusive)?> ReadTax(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid? taxId,CancellationToken ct)
    {
        if(taxId is null)return null;
        await using var cmd=new SqlCommand("SELECT Rate,IsInclusive FROM pos.TaxProfiles WHERE CompanyId=@CompanyId AND TaxProfileId=@TaxId AND IsActive=1;",cn,tx);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@TaxId",taxId.Value);
        await using var rd=await cmd.ExecuteReaderAsync(ct);return await rd.ReadAsync(ct)?(rd.GetDecimal(0),rd.GetBoolean(1)):null;
    }

    private static async Task Recalculate(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid invoiceId,CancellationToken ct)
    {
        const string sql="""
            UPDATE i SET
                Subtotal=COALESCE(x.Subtotal,0),DiscountTotal=COALESCE(x.DiscountTotal,0),
                TaxTotal=COALESCE(x.TaxTotal,0),GrandTotal=COALESCE(x.GrandTotal,0)
            FROM pos.PurchaseInvoices i
            OUTER APPLY(
                SELECT SUM(Quantity*UnitCost) Subtotal,SUM(DiscountAmount) DiscountTotal,SUM(TaxAmount) TaxTotal,SUM(LineTotal) GrandTotal
                FROM pos.PurchaseInvoiceLines WHERE CompanyId=i.CompanyId AND PurchaseInvoiceId=i.PurchaseInvoiceId
            ) x
            WHERE i.CompanyId=@CompanyId AND i.PurchaseInvoiceId=@InvoiceId AND i.Status=0;
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@InvoiceId",invoiceId);await cmd.ExecuteNonQueryAsync(ct);
    }

    private static (decimal LineNet,decimal TaxAmount,decimal LineTotal) Calculate(decimal quantity,decimal unitCost,decimal discount,decimal taxRate,bool inclusive)
    {
        var gross=InventoryData.RoundCost(quantity*unitCost);
        var taxable=gross-discount;
        if(inclusive&&taxRate>0)
        {
            var net=InventoryData.RoundCost(taxable/(1+(taxRate/100m)));
            var tax=InventoryData.RoundCost(taxable-net);
            return(net,tax,taxable);
        }
        var taxExclusive=InventoryData.RoundCost(taxable*taxRate/100m);
        return(taxable,taxExclusive,InventoryData.RoundCost(taxable+taxExclusive));
    }

    private static string? ValidateLine(PurchaseInvoiceLineInput p)
    {
        if(p.ProductId==Guid.Empty||p.UnitId==Guid.Empty||p.Quantity<=0||p.UnitCost<0||p.DiscountAmount<0||p.Description?.Length>200)return "بيانات سطر فاتورة المشتريات غير صالحة.";
        if(InventoryData.RoundCost(p.Quantity*p.UnitCost)<p.DiscountAmount)return "الخصم أكبر من إجمالي السطر.";
        return null;
    }
    private static void AddMoney(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=19;p.Scale=4;p.Value=value;}
    private static void AddTaxRate(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=9;p.Scale=4;p.Value=value;}
}

public sealed record PurchaseInvoiceInput(Guid SupplierId,Guid WarehouseId,string DocumentNo,string? SupplierInvoiceNo,DateOnly BusinessDate,DateOnly? DueDate,string? Notes,string? IdempotencyKey);
public sealed record PurchaseInvoiceLineInput(Guid ProductId,Guid UnitId,decimal Quantity,decimal UnitCost,decimal DiscountAmount,Guid? TaxProfileId,string? Description);
internal sealed record PurchasePostingLine(Guid LineId,Guid ProductId,decimal BaseQuantity,decimal LineNet);
