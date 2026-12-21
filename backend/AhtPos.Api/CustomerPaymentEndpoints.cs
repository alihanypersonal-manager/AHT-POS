using System.Data;
using Microsoft.Data.SqlClient;

public static class CustomerPaymentEndpoints
{
    public static IEndpointRouteBuilder MapCustomerPaymentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/payments");
        group.MapGet("",List);group.MapPost("",Create);group.MapPost("/{paymentId:guid}/post",PostPayment);group.MapDelete("/{paymentId:guid}",Cancel);
        endpoints.MapGet("/api/companies/{companyId:guid}/customers/{customerId:guid}/statement",CustomerStatement);
        return endpoints;
    }
    private static async Task<IResult> List(Guid companyId,Guid? customerId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT p.PaymentId,p.CustomerId,c.Name,p.SalesInvoiceId,p.SalesReturnId,p.PaymentMethodCodeSnapshot,p.PaymentMethodNameSnapshot,
                   p.IsCashSnapshot,p.Amount,p.Direction,p.ReferenceNo,p.ReceivedAtUtc,p.Status
            FROM pos.Payments p LEFT JOIN pos.Customers c ON c.CompanyId=p.CompanyId AND c.CustomerId=p.CustomerId
            WHERE p.CompanyId=@CompanyId AND (@CustomerId IS NULL OR p.CustomerId=@CustomerId)
            ORDER BY p.ReceivedAtUtc DESC;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);cmd.Parameters.Add("@CustomerId",SqlDbType.UniqueIdentifier).Value=(object?)customerId??DBNull.Value;
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),customerId=rd.IsDBNull(1)?(Guid?)null:rd.GetGuid(1),customerName=rd.IsDBNull(2)?null:rd.GetString(2),salesInvoiceId=rd.IsDBNull(3)?(Guid?)null:rd.GetGuid(3),salesReturnId=rd.IsDBNull(4)?(Guid?)null:rd.GetGuid(4),paymentMethodCode=rd.GetString(5),paymentMethodName=rd.GetString(6),isCash=rd.GetBoolean(7),amount=rd.GetDecimal(8),direction=rd.GetByte(9),reference=rd.IsDBNull(10)?null:rd.GetString(10),receivedAtUtc=rd.GetDateTime(11),status=rd.GetByte(12)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> Create(Guid companyId,CustomerPaymentInput input,IConfiguration config,CancellationToken ct)
    {
        if(input.Direction is not (1 or 2)||input.PaymentMethodId==Guid.Empty||input.Amount<=0||input.ReferenceNo?.Length>100||input.Notes?.Length>500||input.IdempotencyKey?.Trim().Length>100)
            return Results.BadRequest(new{error="بيانات دفعة العميل غير صالحة."});
        if(input.Direction==1&&input.SalesReturnId is not null)return Results.BadRequest(new{error="إيصال العميل لا يمكن ربطه بمرتجع بيع."});
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);
        string methodCode,methodName;bool isCash;
        await using(var method=new SqlCommand("SELECT Code,Name,IsCash FROM pos.PaymentMethods WHERE CompanyId=@CompanyId AND PaymentMethodId=@MethodId AND IsActive=1;",cn))
        {InventoryData.AddGuid(method,"@CompanyId",companyId);InventoryData.AddGuid(method,"@MethodId",input.PaymentMethodId);await using var rd=await method.ExecuteReaderAsync(ct);if(!await rd.ReadAsync(ct))return Results.BadRequest(new{error="طريقة الدفع غير نشطة أو لا تتبع الشركة."});methodCode=rd.GetString(0);methodName=rd.GetString(1);isCash=rd.GetBoolean(2);}
        Guid? customerId=input.CustomerId;Guid? invoiceId=input.SalesInvoiceId;
        if(input.SalesInvoiceId is Guid requestedInvoice)
        {
            await using var invoice=new SqlCommand("SELECT CustomerId,DocumentStatus FROM pos.SalesInvoices WHERE CompanyId=@CompanyId AND SalesInvoiceId=@InvoiceId;",cn);InventoryData.AddGuid(invoice,"@CompanyId",companyId);InventoryData.AddGuid(invoice,"@InvoiceId",requestedInvoice);
            await using var rd=await invoice.ExecuteReaderAsync(ct);if(!await rd.ReadAsync(ct)||rd.GetByte(1)!=1)return Results.BadRequest(new{error="فاتورة البيع غير مرحلة أو غير موجودة."});
            var invoiceCustomer=rd.IsDBNull(0)?(Guid?)null:rd.GetGuid(0);if(customerId is not null&&customerId!=invoiceCustomer)return Results.BadRequest(new{error="العميل لا يطابق فاتورة البيع."});customerId=invoiceCustomer;
        }
        if(input.SalesReturnId is Guid requestedReturn)
        {
            if(input.Direction!=2)return Results.BadRequest(new{error="مرتجع البيع يقبل رد أموال فقط."});
            await using var ret=new SqlCommand("SELECT CustomerId,SalesInvoiceId,Status FROM pos.SalesReturns WHERE CompanyId=@CompanyId AND SalesReturnId=@ReturnId;",cn);InventoryData.AddGuid(ret,"@CompanyId",companyId);InventoryData.AddGuid(ret,"@ReturnId",requestedReturn);
            await using var rd=await ret.ExecuteReaderAsync(ct);if(!await rd.ReadAsync(ct)||rd.GetByte(2)!=1)return Results.BadRequest(new{error="مرتجع البيع غير مرحّل أو غير موجود."});
            var returnCustomer=rd.IsDBNull(0)?(Guid?)null:rd.GetGuid(0);var returnInvoice=rd.GetGuid(1);
            if(customerId is not null&&customerId!=returnCustomer)return Results.BadRequest(new{error="العميل لا يطابق مرتجع البيع."});
            if(invoiceId is not null&&invoiceId!=returnInvoice)return Results.BadRequest(new{error="الفاتورة لا تطابق مرتجع البيع."});
            customerId=returnCustomer;invoiceId=returnInvoice;
        }
        if(customerId is null&&input.CustomerId is null&&invoiceId is null)return Results.BadRequest(new{error="الإيصال أو رد الأموال غير المرتبط بمستند يتطلب تحديد العميل."});
        if(customerId is Guid customer)
        {
            await using var exists=new SqlCommand("SELECT IsActive FROM pos.Customers WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId;",cn);InventoryData.AddGuid(exists,"@CompanyId",companyId);InventoryData.AddGuid(exists,"@CustomerId",customer);
            if(await exists.ExecuteScalarAsync(ct) is not bool active||!active)return Results.BadRequest(new{error="العميل غير نشط أو لا يتبع الشركة."});
        }
        var id=Guid.NewGuid();var key=string.IsNullOrWhiteSpace(input.IdempotencyKey)?Guid.NewGuid().ToString("N"):input.IdempotencyKey.Trim();
        const string insert="""
            INSERT pos.Payments(PaymentId,CompanyId,BranchId,SalesInvoiceId,PaymentMethodId,Amount,Direction,ReferenceNo,ReceivedAtUtc,IdempotencyKey,CustomerId,SalesReturnId,PaymentMethodCodeSnapshot,PaymentMethodNameSnapshot,IsCashSnapshot,Notes,Status)
            SELECT @Id,@CompanyId,@BranchId,@InvoiceId,@MethodId,@Amount,@Direction,@Reference,SYSUTCDATETIME(),@Key,@CustomerId,@ReturnId,@MethodCode,@MethodName,@IsCash,@Notes,0
            WHERE EXISTS(SELECT 1 FROM pos.Branches WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND IsActive=1);
            """;
        await using var cmd=new SqlCommand(insert,cn);InventoryData.AddGuid(cmd,"@Id",id);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@BranchId",input.BranchId);
        cmd.Parameters.Add("@InvoiceId",SqlDbType.UniqueIdentifier).Value=(object?)invoiceId??DBNull.Value;InventoryData.AddGuid(cmd,"@MethodId",input.PaymentMethodId);AddMoney(cmd,"@Amount",input.Amount);cmd.Parameters.Add("@Direction",SqlDbType.TinyInt).Value=input.Direction;
        cmd.Parameters.Add("@Reference",SqlDbType.NVarChar,100).Value=(object?)input.ReferenceNo??DBNull.Value;InventoryData.AddText(cmd,"@Key",key,100);
        cmd.Parameters.Add("@CustomerId",SqlDbType.UniqueIdentifier).Value=(object?)customerId??DBNull.Value;cmd.Parameters.Add("@ReturnId",SqlDbType.UniqueIdentifier).Value=(object?)input.SalesReturnId??DBNull.Value;
        InventoryData.AddText(cmd,"@MethodCode",methodCode,30);InventoryData.AddText(cmd,"@MethodName",methodName,100);cmd.Parameters.Add("@IsCash",SqlDbType.Bit).Value=isCash;cmd.Parameters.Add("@Notes",SqlDbType.NVarChar,500).Value=(object?)input.Notes??DBNull.Value;
        try{if(await cmd.ExecuteNonQueryAsync(ct)==0)return Results.NotFound();return Results.Created($"/api/companies/{companyId}/payments/{id}",new{id});}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="مفتاح تكرار الدفعة مستخدم بالفعل."});}
    }
    private static async Task<IResult> PostPayment(Guid companyId,Guid paymentId,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var tx=(SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        const string headerSql="SELECT CustomerId,SalesInvoiceId,SalesReturnId,Amount,Direction,Status FROM pos.Payments WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND PaymentId=@Id;";
        await using var header=new SqlCommand(headerSql,cn,tx);InventoryData.AddGuid(header,"@CompanyId",companyId);InventoryData.AddGuid(header,"@Id",paymentId);
        Guid? customerId,invoiceId,returnId;decimal amount;byte direction,status;
        await using(var rd=await header.ExecuteReaderAsync(ct)){if(!await rd.ReadAsync(ct)){await rd.DisposeAsync();await tx.RollbackAsync(ct);return Results.NotFound();}customerId=rd.IsDBNull(0)?null:rd.GetGuid(0);invoiceId=rd.IsDBNull(1)?null:rd.GetGuid(1);returnId=rd.IsDBNull(2)?null:rd.GetGuid(2);amount=rd.GetDecimal(3);direction=rd.GetByte(4);status=rd.GetByte(5);}
        if(status==1){await tx.RollbackAsync(ct);return Results.NoContent();}if(status!=0){await tx.RollbackAsync(ct);return Results.Conflict(new{error="الدفعة ليست في حالة مسودة."});}
        if(customerId is Guid customer)
        {
            await using var customerCmd=new SqlCommand("SELECT IsActive FROM pos.Customers WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId;",cn,tx);InventoryData.AddGuid(customerCmd,"@CompanyId",companyId);InventoryData.AddGuid(customerCmd,"@CustomerId",customer);
            if(await customerCmd.ExecuteScalarAsync(ct) is not bool active||!active){await tx.RollbackAsync(ct);return Results.Conflict(new{error="العميل غير نشط."});}
        }
        if(direction==1)
        {
            decimal customerOutstanding;
            if(invoiceId is Guid linkedInvoice)
            {
                const string invoiceSql="""
                    SELECT i.GrandTotal
                      -COALESCE((SELECT SUM(r.GrandTotal) FROM pos.SalesReturns r WHERE r.CompanyId=i.CompanyId AND r.SalesInvoiceId=i.SalesInvoiceId AND r.Status=1),0)
                      -COALESCE((SELECT SUM(p.Amount) FROM pos.Payments p WHERE p.CompanyId=i.CompanyId AND p.SalesInvoiceId=i.SalesInvoiceId AND p.Direction=1 AND p.Status=1),0)
                      +COALESCE((SELECT SUM(p.Amount) FROM pos.Payments p WHERE p.CompanyId=i.CompanyId AND p.SalesInvoiceId=i.SalesInvoiceId AND p.Direction=2 AND p.Status=1),0)
                    FROM pos.SalesInvoices i WITH (UPDLOCK,HOLDLOCK)
                    WHERE i.CompanyId=@CompanyId AND i.SalesInvoiceId=@InvoiceId AND i.DocumentStatus=1;
                    """;
                await using var inv=new SqlCommand(invoiceSql,cn,tx);InventoryData.AddGuid(inv,"@CompanyId",companyId);InventoryData.AddGuid(inv,"@InvoiceId",linkedInvoice);
                var value=await inv.ExecuteScalarAsync(ct);if(value is null||value is DBNull){await tx.RollbackAsync(ct);return Results.Conflict(new{error="فاتورة البيع غير مرحلة أو غير موجودة."});}
                var invoiceOutstanding=Convert.ToDecimal(value);
                customerOutstanding=customerId is null?invoiceOutstanding:await CustomerOutstanding(cn,tx,companyId,customerId,ct);
                if(amount>Math.Min(invoiceOutstanding,customerOutstanding)){await tx.RollbackAsync(ct);return Results.Conflict(new{error="قيمة الإيصال تتجاوز المستحق على الفاتورة أو العميل."});}
            }
            else
            {
                customerOutstanding=await CustomerOutstanding(cn,tx,companyId,customerId,ct);
                if(amount>customerOutstanding){await tx.RollbackAsync(ct);return Results.Conflict(new{error="قيمة الإيصال تتجاوز إجمالي مستحق العميل."});}
            }
        }
        else
        {
            if(returnId is Guid linkedReturn)
            {
                const string returnSql="""
                    SELECT r.GrandTotal-COALESCE((SELECT SUM(p.Amount) FROM pos.Payments p WHERE p.CompanyId=r.CompanyId AND p.SalesReturnId=r.SalesReturnId AND p.Direction=2 AND p.Status=1),0)
                    FROM pos.SalesReturns r WITH (UPDLOCK,HOLDLOCK)
                    WHERE r.CompanyId=@CompanyId AND r.SalesReturnId=@ReturnId AND r.Status=1;
                    """;
                await using var ret=new SqlCommand(returnSql,cn,tx);InventoryData.AddGuid(ret,"@CompanyId",companyId);InventoryData.AddGuid(ret,"@ReturnId",linkedReturn);
                var value=await ret.ExecuteScalarAsync(ct);if(value is null||value is DBNull||amount>Convert.ToDecimal(value)){await tx.RollbackAsync(ct);return Results.Conflict(new{error="قيمة رد الأموال تتجاوز رصيد المرتجع المتاح."});}
            }
            else
            {
                var customerOutstanding=await CustomerOutstanding(cn,tx,companyId,customerId,ct);
                if(amount>-customerOutstanding){await tx.RollbackAsync(ct);return Results.Conflict(new{error="لا يوجد رصيد دائن كافٍ لرد المبلغ للعميل."});}
            }
        }
        await using var post=new SqlCommand("UPDATE pos.Payments SET Status=1,PostedAtUtc=SYSUTCDATETIME() WHERE CompanyId=@CompanyId AND PaymentId=@Id AND Status=0;",cn,tx);
        InventoryData.AddGuid(post,"@CompanyId",companyId);InventoryData.AddGuid(post,"@Id",paymentId);if(await post.ExecuteNonQueryAsync(ct)!=1){await tx.RollbackAsync(ct);return Results.Conflict(new{error="تعذر ترحيل الدفعة."});}
        await tx.CommitAsync(ct);return Results.NoContent();
    }
    private static async Task<decimal> CustomerOutstanding(SqlConnection cn,SqlTransaction tx,Guid companyId,Guid? customerId,CancellationToken ct)
    {
        if(customerId is null)return 0;
        const string sql="""
            SELECT COALESCE((SELECT SUM(GrandTotal) FROM pos.SalesInvoices WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND DocumentStatus=1),0)
                 -COALESCE((SELECT SUM(GrandTotal) FROM pos.SalesReturns WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND Status=1),0)
                 -COALESCE((SELECT SUM(Amount) FROM pos.Payments WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND Direction=1 AND Status=1),0)
                 +COALESCE((SELECT SUM(Amount) FROM pos.Payments WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND Direction=2 AND Status=1),0);
            """;
        await using var cmd=new SqlCommand(sql,cn,tx);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@CustomerId",customerId.Value);return Convert.ToDecimal(await cmd.ExecuteScalarAsync(ct));
    }
    private static async Task<IResult> Cancel(Guid companyId,Guid paymentId,IConfiguration config,CancellationToken ct)
    {const string sql="UPDATE pos.Payments SET Status=2 WHERE CompanyId=@CompanyId AND PaymentId=@Id AND Status=0;";await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@Id",paymentId);return await cmd.ExecuteNonQueryAsync(ct)>0?Results.NoContent():Results.Conflict(new{error="لا يمكن إلغاء دفعة غير مسودة أو غير موجودة."});}
    private static async Task<IResult> CustomerStatement(Guid companyId,Guid customerId,DateOnly? from,DateOnly? to,IConfiguration config,CancellationToken ct)
    {
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);
        await using(var exists=new SqlCommand("SELECT 1 FROM pos.Customers WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId;",cn)){InventoryData.AddGuid(exists,"@CompanyId",companyId);InventoryData.AddGuid(exists,"@CustomerId",customerId);if(await exists.ExecuteScalarAsync(ct) is null)return Results.NotFound();}
        const string sql="""
            WITH Ledger AS(
                SELECT BusinessDate TransactionDate,DocumentNo Reference,N'فاتورة بيع' Description,GrandTotal Debit,CONVERT(decimal(19,4),0) Credit,1 SortOrder
                FROM pos.SalesInvoices WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND DocumentStatus=1
                UNION ALL
                SELECT BusinessDate,DocumentNo,N'مرتجع بيع',CONVERT(decimal(19,4),0),GrandTotal,2
                FROM pos.SalesReturns WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND Status=1
                UNION ALL
                SELECT CONVERT(date,ReceivedAtUtc),COALESCE(ReferenceNo,CONVERT(nvarchar(50),PaymentId)),CASE WHEN Direction=1 THEN N'تحصيل من العميل' ELSE N'رد مبلغ للعميل' END,
                       CASE WHEN Direction=2 THEN Amount ELSE CONVERT(decimal(19,4),0) END,
                       CASE WHEN Direction=1 THEN Amount ELSE CONVERT(decimal(19,4),0) END,3
                FROM pos.Payments WHERE CompanyId=@CompanyId AND CustomerId=@CustomerId AND Status=1
            ), Running AS(
                SELECT TransactionDate,Reference,Description,Debit,Credit,SortOrder,SUM(Debit-Credit) OVER(ORDER BY TransactionDate,SortOrder,Reference ROWS UNBOUNDED PRECEDING) RunningBalance
                FROM Ledger
            )
            SELECT TransactionDate,Reference,Description,Debit,Credit,RunningBalance FROM Running
            WHERE (@From IS NULL OR TransactionDate>=@From) AND (@To IS NULL OR TransactionDate<=@To)
            ORDER BY TransactionDate,SortOrder,Reference;
            """;
        await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@CustomerId",customerId);
        cmd.Parameters.Add("@From",SqlDbType.Date).Value=from is DateOnly f?f.ToDateTime(TimeOnly.MinValue):DBNull.Value;cmd.Parameters.Add("@To",SqlDbType.Date).Value=to is DateOnly t?t.ToDateTime(TimeOnly.MinValue):DBNull.Value;
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();while(await rd.ReadAsync(ct))rows.Add(new{date=rd.GetDateTime(0),reference=rd.GetString(1),description=rd.GetString(2),debit=rd.GetDecimal(3),credit=rd.GetDecimal(4),runningBalance=rd.GetDecimal(5)});return Results.Ok(rows);
    }
    private static void AddMoney(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=19;p.Scale=4;p.Value=value;}
}
public sealed record CustomerPaymentInput(Guid BranchId,Guid? CustomerId,Guid? SalesInvoiceId,Guid? SalesReturnId,Guid PaymentMethodId,decimal Amount,byte Direction,string? ReferenceNo,string? Notes,string? IdempotencyKey);
