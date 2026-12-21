using System.Data;
using Microsoft.Data.SqlClient;

public static class CustomerEndpoints
{
    public static IEndpointRouteBuilder MapCustomerEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/customers");
        group.MapGet("",List);group.MapPost("",Create);group.MapPut("/{customerId:guid}",Update);group.MapDelete("/{customerId:guid}",Deactivate);
        return endpoints;
    }
    private static async Task<IResult> List(Guid companyId,IConfiguration config,CancellationToken ct)
    {
        const string sql="SELECT CustomerId,Code,Name,Phone,Email,Address,TaxRegistrationNo,Notes,CreditLimit,IsActive FROM pos.Customers WHERE CompanyId=@CompanyId ORDER BY Name;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),code=rd.GetString(1),name=rd.GetString(2),phone=rd.IsDBNull(3)?null:rd.GetString(3),email=rd.IsDBNull(4)?null:rd.GetString(4),address=rd.IsDBNull(5)?null:rd.GetString(5),taxRegistrationNo=rd.IsDBNull(6)?null:rd.GetString(6),notes=rd.IsDBNull(7)?null:rd.GetString(7),creditLimit=rd.IsDBNull(8)?(decimal?)null:rd.GetDecimal(8),isActive=rd.GetBoolean(9)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> Create(Guid companyId,CustomerInput input,IConfiguration config,CancellationToken ct)
    {
        var error=Validate(input);if(error is not null)return Results.BadRequest(new{error});
        const string sql="""
            INSERT pos.Customers(CompanyId,Code,Name,Phone,Email,Address,TaxRegistrationNo,Notes,CreditLimit)
            OUTPUT INSERTED.CustomerId
            SELECT @CompanyId,@Code,@Name,@Phone,@Email,@Address,@TaxNo,@Notes,@CreditLimit
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddText(cmd,"@Code",input.Code,40);InventoryData.AddText(cmd,"@Name",input.Name,200);
        Optional(cmd,"@Phone",input.Phone,40);Optional(cmd,"@Email",input.Email,254);Optional(cmd,"@Address",input.Address,500);Optional(cmd,"@TaxNo",input.TaxRegistrationNo,80);Optional(cmd,"@Notes",input.Notes,500);
        cmd.Parameters.Add("@CreditLimit",SqlDbType.Decimal).Value=(object?)input.CreditLimit??DBNull.Value;
        var p=cmd.Parameters["@CreditLimit"];p.Precision=19;p.Scale=4;
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/customers/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="كود العميل مستخدم بالفعل داخل الشركة."});}
    }
    private static async Task<IResult> Update(Guid companyId,Guid customerId,CustomerInput input,IConfiguration config,CancellationToken ct)
    {
        var error=Validate(input);if(error is not null)return Results.BadRequest(new{error});
        const string sql="UPDATE pos.Customers SET Code=@Code,Name=@Name,Phone=@Phone,Email=@Email,Address=@Address,TaxRegistrationNo=@TaxNo,Notes=@Notes,CreditLimit=@CreditLimit WHERE CompanyId=@CompanyId AND CustomerId=@Id AND IsActive=1;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@Id",customerId);InventoryData.AddText(cmd,"@Code",input.Code,40);InventoryData.AddText(cmd,"@Name",input.Name,200);
        Optional(cmd,"@Phone",input.Phone,40);Optional(cmd,"@Email",input.Email,254);Optional(cmd,"@Address",input.Address,500);Optional(cmd,"@TaxNo",input.TaxRegistrationNo,80);Optional(cmd,"@Notes",input.Notes,500);
        var p=cmd.Parameters.Add("@CreditLimit",SqlDbType.Decimal);p.Precision=19;p.Scale=4;p.Value=(object?)input.CreditLimit??DBNull.Value;
        try{return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.NoContent();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="كود العميل مستخدم بالفعل داخل الشركة."});}
    }
    private static async Task<IResult> Deactivate(Guid companyId,Guid customerId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            UPDATE c SET IsActive=0 FROM pos.Customers c
            WHERE c.CompanyId=@CompanyId AND c.CustomerId=@Id AND c.IsActive=1
              AND NOT EXISTS(SELECT 1 FROM pos.SalesInvoices i WHERE i.CompanyId=c.CompanyId AND i.CustomerId=c.CustomerId AND i.DocumentStatus=0)
              AND NOT EXISTS(SELECT 1 FROM pos.SalesReturns r WHERE r.CompanyId=c.CompanyId AND r.CustomerId=c.CustomerId AND r.Status=0)
              AND NOT EXISTS(SELECT 1 FROM pos.Payments p WHERE p.CompanyId=c.CompanyId AND p.CustomerId=c.CustomerId AND p.Status=0);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@Id",customerId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        await using var exists=new SqlCommand("SELECT COUNT(*) FROM pos.Customers WHERE CompanyId=@CompanyId AND CustomerId=@Id;",cn);InventoryData.AddGuid(exists,"@CompanyId",companyId);InventoryData.AddGuid(exists,"@Id",customerId);
        return Convert.ToInt32(await exists.ExecuteScalarAsync(ct))==0?Results.NotFound():Results.Conflict(new{error="لا يمكن إيقاف العميل مع وجود مستندات أو مدفوعات مسودة."});
    }
    private static string? Validate(CustomerInput p)
    {
        if(!InventoryData.Valid(p.Code,40)||!InventoryData.Valid(p.Name,200)||p.Phone?.Length>40||p.Email?.Length>254||p.Address?.Length>500||p.TaxRegistrationNo?.Length>80||p.Notes?.Length>500||p.CreditLimit<0)return "بيانات العميل غير صالحة.";
        if(!string.IsNullOrWhiteSpace(p.Email)&&!System.Net.Mail.MailAddress.TryCreate(p.Email,out _))return "البريد الإلكتروني غير صالح.";
        return null;
    }
    private static void Optional(SqlCommand cmd,string name,string? value,int size)=>cmd.Parameters.Add(name,SqlDbType.NVarChar,size).Value=string.IsNullOrWhiteSpace(value)?DBNull.Value:value.Trim();
}
public sealed record CustomerInput(string Code,string Name,string? Phone,string? Email,string? Address,string? TaxRegistrationNo,string? Notes,decimal? CreditLimit);
