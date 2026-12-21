using System.Data;
using Microsoft.Data.SqlClient;

public static class SupplierEndpoints
{
    public static IEndpointRouteBuilder MapSupplierEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/suppliers");
        group.MapGet("",List);
        group.MapPost("",Create);
        group.MapPut("/{supplierId:guid}",Update);
        group.MapDelete("/{supplierId:guid}",Deactivate);
        return endpoints;
    }

    private static async Task<IResult> List(Guid companyId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            SELECT SupplierId,Code,Name,Phone,Email,Address,TaxRegistrationNo,Notes,IsActive
            FROM pos.Suppliers WHERE CompanyId=@CompanyId ORDER BY Name;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),code=rd.GetString(1),name=rd.GetString(2),phone=rd.IsDBNull(3)?null:rd.GetString(3),email=rd.IsDBNull(4)?null:rd.GetString(4),address=rd.IsDBNull(5)?null:rd.GetString(5),taxRegistrationNo=rd.IsDBNull(6)?null:rd.GetString(6),notes=rd.IsDBNull(7)?null:rd.GetString(7),isActive=rd.GetBoolean(8)});
        return Results.Ok(rows);
    }

    private static async Task<IResult> Create(Guid companyId,SupplierInput input,IConfiguration config,CancellationToken ct)
    {
        var error=Validate(input);if(error is not null)return Results.BadRequest(new{error});
        const string sql="""
            INSERT pos.Suppliers(CompanyId,Code,Name,Phone,Email,Address,TaxRegistrationNo,Notes)
            OUTPUT INSERTED.SupplierId
            SELECT @CompanyId,@Code,@Name,@Phone,@Email,@Address,@TaxNo,@Notes
            WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddText(cmd,"@Code",input.Code,40);InventoryData.AddText(cmd,"@Name",input.Name,200);
        AddOptional(cmd,"@Phone",input.Phone,40);AddOptional(cmd,"@Email",input.Email,254);AddOptional(cmd,"@Address",input.Address,500);AddOptional(cmd,"@TaxNo",input.TaxRegistrationNo,80);AddOptional(cmd,"@Notes",input.Notes,500);
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/suppliers/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="كود المورد مستخدم بالفعل داخل الشركة."});}
    }

    private static async Task<IResult> Update(Guid companyId,Guid supplierId,SupplierInput input,IConfiguration config,CancellationToken ct)
    {
        var error=Validate(input);if(error is not null)return Results.BadRequest(new{error});
        const string sql="""
            UPDATE pos.Suppliers SET Code=@Code,Name=@Name,Phone=@Phone,Email=@Email,Address=@Address,TaxRegistrationNo=@TaxNo,Notes=@Notes
            WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId AND IsActive=1;
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@SupplierId",supplierId);InventoryData.AddText(cmd,"@Code",input.Code,40);InventoryData.AddText(cmd,"@Name",input.Name,200);
        AddOptional(cmd,"@Phone",input.Phone,40);AddOptional(cmd,"@Email",input.Email,254);AddOptional(cmd,"@Address",input.Address,500);AddOptional(cmd,"@TaxNo",input.TaxRegistrationNo,80);AddOptional(cmd,"@Notes",input.Notes,500);
        try{return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.NoContent();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="كود المورد مستخدم بالفعل داخل الشركة."});}
    }

    private static async Task<IResult> Deactivate(Guid companyId,Guid supplierId,IConfiguration config,CancellationToken ct)
    {
        const string sql="""
            UPDATE s SET IsActive=0
            FROM pos.Suppliers s
            WHERE s.CompanyId=@CompanyId AND s.SupplierId=@SupplierId AND s.IsActive=1
              AND NOT EXISTS(SELECT 1 FROM pos.PurchaseInvoices i WHERE i.CompanyId=s.CompanyId AND i.SupplierId=s.SupplierId AND i.Status=0)
              AND NOT EXISTS(SELECT 1 FROM pos.SupplierPayments p WHERE p.CompanyId=s.CompanyId AND p.SupplierId=s.SupplierId AND p.Status=0)
              AND NOT EXISTS(SELECT 1 FROM pos.PurchaseReturns r WHERE r.CompanyId=s.CompanyId AND r.SupplierId=s.SupplierId AND r.Status=0);
            """;
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@SupplierId",supplierId);
        if(await cmd.ExecuteNonQueryAsync(ct)>0)return Results.NoContent();
        await using var exists=new SqlCommand("SELECT COUNT(*) FROM pos.Suppliers WHERE CompanyId=@CompanyId AND SupplierId=@SupplierId;",cn);
        InventoryData.AddGuid(exists,"@CompanyId",companyId);InventoryData.AddGuid(exists,"@SupplierId",supplierId);
        return Convert.ToInt32(await exists.ExecuteScalarAsync(ct))==0?Results.NotFound():Results.Conflict(new{error="لا يمكن إيقاف المورد مع وجود مستندات أو مدفوعات مسودة."});
    }

    private static string? Validate(SupplierInput p)
    {
        if(!InventoryData.Valid(p.Code,40)||!InventoryData.Valid(p.Name,200)||p.Phone?.Length>40||p.Email?.Length>254||p.Address?.Length>500||p.TaxRegistrationNo?.Length>80||p.Notes?.Length>500)
            return "بيانات المورد غير صالحة.";
        if(!string.IsNullOrWhiteSpace(p.Email)&&!System.Net.Mail.MailAddress.TryCreate(p.Email,out _))return "البريد الإلكتروني غير صالح.";
        return null;
    }
    private static void AddOptional(SqlCommand cmd,string name,string? value,int size)=>cmd.Parameters.Add(name,SqlDbType.NVarChar,size).Value=string.IsNullOrWhiteSpace(value)?DBNull.Value:value.Trim();
}

public sealed record SupplierInput(string Code,string Name,string? Phone,string? Email,string? Address,string? TaxRegistrationNo,string? Notes);
