using System.Data;
using Microsoft.Data.SqlClient;

public static class SupplierPaymentEndpoints
{
    public static IEndpointRouteBuilder MapSupplierPaymentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/supplier-payments");
        group.MapGet("",List);
        group.MapPost("",Create);
        group.MapPost("/{paymentId:guid}/post",PostPayment);
        group.MapDelete("/{paymentId:guid}",Cancel);
        endpoints.MapGet("/api/companies/{companyId:guid}/suppliers/{supplierId:guid}/statement",SupplierStatement);
        return endpoints;
    }

    private static async Task<IResult> List(Guid companyId,Guid? supplierId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT p.SupplierPaymentId,p.SupplierId,s.Name,p.PurchaseInvoiceId,p.PaymentMethodId,p.PaymentMethodCodeSnapshot,
                   p.PaymentMethodNameSnapshot,p.IsCashSnapshot,p.PaymentDate,p.Amount,p.Reference,p.Status,p.CreatedAtUtc,p.PostedAtUtc
            FROM pos.SupplierPayments p INNER JOIN pos.Suppliers s ON s.CompanyId=p.CompanyId AND s.SupplierId=p.SupplierId
            WHERE p.CompanyId=@CompanyId AND (@SupplierId IS NULL OR p.SupplierId=@SupplierId)
            ORDER BY p.PaymentDate DESC,p.CreatedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);
        await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);cmd.Parameters.Add("@SupplierId",SqlDbType.UniqueIdentifier).Value=(object?)supplierId??DBNull.Value;
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),supplierId=rd.GetGuid(1),supplierName=rd.GetString(2),purchaseInvoiceId=rd.IsDBNull(3)?(Guid?)null:rd.GetGuid(3),paymentMethodId=rd.GetGuid(4),paymentMethodCode=rd.GetString(5),paymentMethodName=rd.GetString(6),isCash=rd.GetBoolean(7),paymentDate=rd.GetDateTime(8),amount=rd.GetDecimal(9),reference=rd.IsDBNull(10)?null:rd.GetString(10),status=rd.GetByte(11),createdAtUtc=rd.GetDateTime(12),postedAtUtc=rd.IsDBNull(13)?(DateTime?)null:rd.GetDateTime(13)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> Create(Guid companyId,SupplierPaymentInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.SupplierId==Guid.Empty||input.PaymentMethodId==Guid.Empty||input.Amount<=0||input.Reference?.Length>100||input.Notes?.Length>500||input.IdempotencyKey?.Trim().Length>100)
            return Results.BadRequest(new{error="بيانات دفعة المورد غير صالحة."});
        var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);
        const string methodSql="SELECT Code,Name,IsCash FROM pos.PaymentMethods WHERE CompanyId=@CompanyId AND PaymentMethodId=@MethodId AND IsActive=1;";
        string methodCode,methodName;bool isCash;
        await using(var method=new SqlCommand(methodSql,cn)){InventoryData.AddGuid(method,"@CompanyId",companyId);InventoryData.AddGuid(method,"@MethodId",input.PaymentMethodId);await using var rd=await method.ExecuteReaderAsync(ct);if(!await rd.ReadAsync(ct))return Results.BadRequest(new{error="طريقة الدفع غير نشطة أو لا تتبع الشركة."});methodCode=rd.GetString(0);methodName=rd.GetString(1);isCash=rd.GetBoolean(2);}
        const string sql="""
            INSERT pos.SupplierPayments(CompanyId,SupplierId,PurchaseInvoiceId,PaymentMethodId,PaymentMethodCodeSnapshot,PaymentMethodNameSnapshot,IsCashSnapshot,PaymentDate,Amount,Reference,Notes,IdempotencyKey)
            OUTPUT INSERTED.SupplierPaymentId
            SELECT @CompanyId,@SupplierId,@InvoiceId,@MethodId,@MethodCode,@MethodName,@IsCash,@PaymentDate,@Amount,@Reference,@Notes,@Key
            WHERE EXISTS(SELECT 1 FROM pos.Suppliers WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND IsActive=1)
              AND (@InvoiceId IS NULL OR EXISTS(SELECT 1 FROM pos.PurchaseInvoices WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND PurchaseInvoiceId=@InvoiceId AND Status=1));
            """;
        await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@SupplierId",input.SupplierId);
        cmd.Parameters.Add("@InvoiceId",SqlDbType.UniqueIdentifier).Value=(object?)input.PurchaseInvoiceId??DBNull.Value;InventoryData.AddGuid(cmd,"@MethodId",input.PaymentMethodId);
        InventoryData.AddText(cmd,"@MethodCode",methodCode,30);InventoryData.AddText(cmd,"@MethodName",methodName,100);cmd.Parameters.Add("@IsCash",SqlDbType.Bit).Value=isCash;
        cmd.Parameters.Add("@PaymentDate",SqlDbType.Date).Value=input.PaymentDate.ToDateTime(TimeOnly.MinValue);AddMoney(cmd,"@Amount",input.Amount);
        cmd.Parameters.Add("@Reference",SqlDbType.NVarChar,100).Value=(object?)input.Reference??DBNull.Value;cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;InventoryData.AddText(cmd,"@Key",key,100);
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/supplier-payments/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="مفتاح تكرار دفعة المورد مستخدم بالفعل."});}
    }

    private static async Task<IResult> PostPayment(Guid companyId,Guid paymentId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        const string headerSql="SELECT SupplierId,PurchaseInvoiceId,Amount,Status FROM pos.SupplierPayments WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND SupplierPaymentId=@PaymentId;";
        await using var header=new SqlCommand(headerSql,cn,tx);InventoryData.AddGuid(header,"@CompanyId",companyId);InventoryData.AddGuid(header,"@PaymentId",paymentId);
        Guid supplierId;Guid? invoiceId;decimal amount;byte status;
        await using(var rd=await header.ExecuteReaderAsync(ct))
        {
            if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.NotFound();}
            supplierId=rd.GetGuid(0);invoiceId=rd.IsDBNull(1)?null:rd.GetGuid(1);amount=rd.GetDecimal(2);status=rd.GetByte(3);
        }
        if(status==1){await tx.RollbackAsync(ct);return Results.NoContent();}
        if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="دفعة المورد ليست في حالة مسودة."});}
        await using(var supplier=new SqlCommand("SELECT IsActive FROM pos.Suppliers WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId;",cn,tx))
        {
            InventoryData.AddGuid(supplier,"@CompanyId",companyId);InventoryData.AddGuid(supplier,"@SupplierId",supplierId);
            var active=await supplier.ExecuteScalarAsync(ct);if(active is not bool isActive||!isActive){await tx.RollbackAsync(ct);return Results.Conflict(new{error="المورد غير نشط."});}
        }
        decimal outstanding;
        if(invoiceId is Guid linkedInvoice)
        {
            const string invoiceSql="""
                SELECT i.GrandTotal
                    -COALESCE((SELECT SUM(p.Amount) FROM pos.SupplierPayments p WHERE p.CompanyId=i.CompanyId AND p.PurchaseInvoiceId=i.PurchaseInvoiceId AND p.Status=1),0)
                    -COALESCE((SELECT SUM(r.GrandTotal) FROM pos.PurchaseReturns r WHERE r.CompanyId=i.CompanyId AND r.PurchaseInvoiceId=i.PurchaseInvoiceId AND r.Status=1),0)
                FROM pos.PurchaseInvoices i WITH (UPDLOCK,HOLDLOCK)
                WHERE i.CompanyId=@CompanyId AND i.SupplierId=@SupplierId AND i.PurchaseInvoiceId=@InvoiceId AND i.Status=1;
                """;
            await using var inv=new SqlCommand(invoiceSql,cn,tx);InventoryData.AddGuid(inv,"@CompanyId",companyId);InventoryData.AddGuid(inv,"@SupplierId",supplierId);InventoryData.AddGuid(inv,"@InvoiceId",linkedInvoice);
            var value=await inv.ExecuteScalarAsync(ct);if(value is null||value is DBNull){await tx.RollbackAsync(ct);return Results.Conflict(new{error="فاتورة المورد غير مرحلة أو غير موجودة."});}
            var invoiceOutstanding=Convert.ToDecimal(value);
            const string supplierOutstandingSql="""
                SELECT COALESCE((SELECT SUM(GrandTotal) FROM pos.PurchaseInvoices WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1),0)
                     -COALESCE((SELECT SUM(GrandTotal) FROM pos.PurchaseReturns WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1),0)
                     -COALESCE((SELECT SUM(Amount) FROM pos.SupplierPayments WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1),0);
                """;
            await using var supplierBalance=new SqlCommand(supplierOutstandingSql,cn,tx);
            InventoryData.AddGuid(supplierBalance,"@CompanyId",companyId);InventoryData.AddGuid(supplierBalance,"@SupplierId",supplierId);
            var supplierOutstanding=Convert.ToDecimal(await supplierBalance.ExecuteScalarAsync(ct));
            outstanding=Math.Min(invoiceOutstanding,supplierOutstanding);
        }
        else
        {
            const string supplierSql="""
                SELECT COALESCE((SELECT SUM(GrandTotal) FROM pos.PurchaseInvoices WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1),0)
                     -COALESCE((SELECT SUM(GrandTotal) FROM pos.PurchaseReturns WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1),0)
                     -COALESCE((SELECT SUM(Amount) FROM pos.SupplierPayments WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1),0);
                """;
            await using var balance=new SqlCommand(supplierSql,cn,tx);InventoryData.AddGuid(balance,"@CompanyId",companyId);InventoryData.AddGuid(balance,"@SupplierId",supplierId);outstanding=Convert.ToDecimal(await balance.ExecuteScalarAsync(ct));
        }
        if(amount>outstanding){await tx.RollbackAsync(ct);return Results.Conflict(new{error=$"قيمة الدفعة أكبر من المبلغ المستحق. المستحق الحالي {outstanding:0.0000}."});}
        await using var post=new SqlCommand("UPDATE pos.SupplierPayments SET Status=1,PostedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND SupplierPaymentId=@PaymentId AND Status=0;",cn,tx);
        InventoryData.AddGuid(post,"@CompanyId",companyId);InventoryData.AddGuid(post,"@PaymentId",paymentId);
        if(await post.ExecuteNonQueryAsync(ct)!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تعذر ترحيل دفعة المورد."});}
        await tx.CommitAsync(ct);return Results.NoContent();
    }

    private static async Task<IResult> Cancel(Guid companyId,Guid paymentId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.SupplierPayments SET Status=2 WHERE CompanyId=@CompanyId AND SupplierPaymentId=@PaymentId AND Status=0;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@PaymentId",paymentId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن إلغاء دفعة غير مسودة أو غير موجودة."});
    }

    private static async Task<IResult> SupplierStatement(Guid companyId,Guid supplierId,DateOnly? from,DateOnly? to,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);
        await using(var exists=new SqlCommand("SELECT 1 FROM pos.Suppliers WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId;",cn))
        {
            InventoryData.AddGuid(exists,"@CompanyId",companyId);InventoryData.AddGuid(exists,"@SupplierId",supplierId);
            if(await exists.ExecuteScalarAsync(ct) is null)return Results.NotFound();
        }
        const string sql="""
            WITH Ledger AS(
                SELECT BusinessDate TransactionDate,DocumentNo Reference,N'فاتورة مشتريات' Description,GrandTotal Debit,CONVERT(decimal(19,4),0) Credit,1 SortOrder
                FROM pos.PurchaseInvoices WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1
                UNION ALL
                SELECT BusinessDate,DocumentNo,N'مرتجع مشتريات',CONVERT(decimal(19,4),0),GrandTotal,2
                FROM pos.PurchaseReturns WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1
                UNION ALL
                SELECT PaymentDate,COALESCE(Reference,CONVERT(nvarchar(50),SupplierPaymentId)),N'دفعة مورد',CONVERT(decimal(19,4),0),Amount,3
                FROM pos.SupplierPayments WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND Status=1
            ), Running AS(
                SELECT TransactionDate,Reference,Description,Debit,Credit,SortOrder,
                       SUM(Debit-Credit) OVER(ORDER BY TransactionDate,SortOrder,Reference ROWS UNBOUNDED PRECEDING) RunningBalance
                FROM Ledger
            )
            SELECT TransactionDate,Reference,Description,Debit,Credit,RunningBalance
            FROM Running
            WHERE (@From IS NULL OR TransactionDate>=@From) AND (@To IS NULL OR TransactionDate<=@To)
            ORDER BY TransactionDate,SortOrder,Reference;
            """;
        await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@SupplierId",supplierId);
        cmd.Parameters.Add("@From",SqlDbType.Date).Value=from is DateOnly f?f.ToDateTime(TimeOnly.MinValue):DBNull.Value;
        cmd.Parameters.Add("@To",SqlDbType.Date).Value=to is DateOnly t?t.ToDateTime(TimeOnly.MinValue):DBNull.Value;
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{date=rd.GetDateTime(0),reference=rd.GetString(1),description=rd.GetString(2),debit=rd.GetDecimal(3),credit=rd.GetDecimal(4),runningBalance=rd.GetDecimal(5)});
        return Results.Ok(rows);
    }

    private static void AddMoney(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=19;p.Scale=4;p.Value=value;}
}
public sealed record SupplierPaymentInput(Guid SupplierId,Guid? PurchaseInvoiceId,Guid PaymentMethodId,DateOnly PaymentDate,decimal Amount,string? Reference,string? Notes,string? IdempotencyKey);
