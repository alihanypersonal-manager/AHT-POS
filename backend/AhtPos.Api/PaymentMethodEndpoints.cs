using System.Data;
using Microsoft.Data.SqlClient;

public static class PaymentMethodEndpoints
{
    public static IEndpointRouteBuilder MapPaymentMethodEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/payment-methods");
        group.MapGet("",List);
        group.MapPost("",Create);
        group.MapPut("/{paymentMethodId:guid}",Update);
        group.MapDelete("/{paymentMethodId:guid}",Deactivate);
        return endpoints;
    }
    private static async Task<IResult> List(Guid companyId,IConfiguration config,CancellationToken ct)
    {
        const string sql="SELECT PaymentMethodId,Code,Name,IsCash,IsActive FROM pos.PaymentMethods WHERE CompanyId=@CompanyId ORDER BY Name;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),code=rd.GetString(1),name=rd.GetString(2),isCash=rd.GetBoolean(3),isActive=rd.GetBoolean(4)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> Create(Guid companyId,PaymentMethodInput input,IConfiguration config,CancellationToken ct)
    {
        if(!InventoryData.Valid(input.Code,30)||!InventoryData.Valid(input.Name,100))return Results.BadRequest(new{error="بيانات طريقة الدفع غير صالحة."});
        const string sql="INSERT pos.PaymentMethods(CompanyId,Code,Name,IsCash) OUTPUT INSERTED.PaymentMethodId SELECT @CompanyId,@Code,@Name,@IsCash WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1);";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddText(cmd,"@Code",input.Code,30);InventoryData.AddText(cmd,"@Name",input.Name,100);cmd.Parameters.Add("@IsCash",SqlDbType.Bit).Value=input.IsCash;
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/payment-methods/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="كود طريقة الدفع مستخدم بالفعل."});}
    }
    private static async Task<IResult> Update(Guid companyId,Guid paymentMethodId,PaymentMethodInput input,IConfiguration config,CancellationToken ct)
    {
        if(!InventoryData.Valid(input.Code,30)||!InventoryData.Valid(input.Name,100))return Results.BadRequest(new{error="بيانات طريقة الدفع غير صالحة."});
        const string sql="UPDATE pos.PaymentMethods SET Code=@Code,Name=@Name,IsCash=@IsCash WHERE CompanyId=@CompanyId AND PaymentMethodId=@Id AND IsActive=1;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@Id",paymentMethodId);InventoryData.AddText(cmd,"@Code",input.Code,30);InventoryData.AddText(cmd,"@Name",input.Name,100);cmd.Parameters.Add("@IsCash",SqlDbType.Bit).Value=input.IsCash;
        try{return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.NoContent();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="كود طريقة الدفع مستخدم بالفعل."});}
    }
    private static async Task<IResult> Deactivate(Guid companyId,Guid paymentMethodId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE m SET IsActive=0 FROM pos.PaymentMethods m WHERE m.CompanyId=@CompanyId AND m.PaymentMethodId=@Id AND m.IsActive=1 AND NOT EXISTS(SELECT 1 FROM pos.SupplierPayments p WHERE p.CompanyId=m.CompanyId AND p.PaymentMethodId=m.PaymentMethodId AND p.Status=0) AND NOT EXISTS(SELECT 1 FROM pos.Payments p WHERE p.CompanyId=m.CompanyId AND p.PaymentMethodId=m.PaymentMethodId AND p.Status=0);";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@Id",paymentMethodId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        return Results.Conflict(new{error="لا يمكن إيقاف طريقة الدفع؛ قد تكون مستخدمة في مدفوعات مسودة أو غير موجودة."});
    }
}
public sealed record PaymentMethodInput(string Code,string Name,bool IsCash);
