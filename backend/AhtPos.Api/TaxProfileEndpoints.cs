using System.Data;
using Microsoft.Data.SqlClient;

public static class TaxProfileEndpoints
{
    public static IEndpointRouteBuilder MapTaxProfileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/companies/{companyId:guid}/tax-profiles");
        group.MapGet("",List);
        group.MapPost("",Create);
        group.MapPut("/{taxProfileId:guid}",Update);
        group.MapDelete("/{taxProfileId:guid}",Deactivate);
        return endpoints;
    }
    private static async Task<IResult> List(Guid companyId,IConfiguration config,CancellationToken ct)
    {
        const string sql="SELECT TaxProfileId,Code,Name,Rate,IsInclusive,IsActive FROM pos.TaxProfiles WHERE CompanyId=@CompanyId ORDER BY Name;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);
        await using var rd=await cmd.ExecuteReaderAsync(ct);var rows=new List<object>();
        while(await rd.ReadAsync(ct))rows.Add(new{id=rd.GetGuid(0),code=rd.GetString(1),name=rd.GetString(2),rate=rd.GetDecimal(3),isInclusive=rd.GetBoolean(4),isActive=rd.GetBoolean(5)});
        return Results.Ok(rows);
    }
    private static async Task<IResult> Create(Guid companyId,TaxProfileInput input,IConfiguration config,CancellationToken ct)
    {
        var error=Validate(input);if(error is not null)return Results.BadRequest(new{error});
        const string sql="INSERT pos.TaxProfiles(CompanyId,Code,Name,Rate,IsInclusive) OUTPUT INSERTED.TaxProfileId SELECT @CompanyId,@Code,@Name,@Rate,@Inclusive WHERE EXISTS(SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1);";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddText(cmd,"@Code",input.Code,30);InventoryData.AddText(cmd,"@Name",input.Name,100);AddRate(cmd,"@Rate",input.Rate);cmd.Parameters.Add("@Inclusive",SqlDbType.Bit).Value=input.IsInclusive;
        try{var value=await cmd.ExecuteScalarAsync(ct);return value is Guid id?Results.Created($"/api/companies/{companyId}/tax-profiles/{id}",new{id}):Results.NotFound();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="كود ملف الضريبة مستخدم بالفعل."});}
    }
    private static async Task<IResult> Update(Guid companyId,Guid taxProfileId,TaxProfileInput input,IConfiguration config,CancellationToken ct)
    {
        var error=Validate(input);if(error is not null)return Results.BadRequest(new{error});
        const string sql="UPDATE pos.TaxProfiles SET Code=@Code,Name=@Name,Rate=@Rate,IsInclusive=@Inclusive WHERE CompanyId=@CompanyId AND TaxProfileId=@Id AND IsActive=1;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);
        InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@Id",taxProfileId);InventoryData.AddText(cmd,"@Code",input.Code,30);InventoryData.AddText(cmd,"@Name",input.Name,100);AddRate(cmd,"@Rate",input.Rate);cmd.Parameters.Add("@Inclusive",SqlDbType.Bit).Value=input.IsInclusive;
        try{return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.NoContent();}
        catch(SqlException ex)when(ex.Number is 2601 or 2627){return Results.Conflict(new{error="كود ملف الضريبة مستخدم بالفعل."});}
    }
    private static async Task<IResult> Deactivate(Guid companyId,Guid taxProfileId,IConfiguration config,CancellationToken ct)
    {
        const string sql="UPDATE pos.TaxProfiles SET IsActive=0 WHERE CompanyId=@CompanyId AND TaxProfileId=@Id AND IsActive=1;";
        await using var cn=new SqlConnection(InventoryData.ConnectionString(config));await cn.OpenAsync(ct);await using var cmd=new SqlCommand(sql,cn);InventoryData.AddGuid(cmd,"@CompanyId",companyId);InventoryData.AddGuid(cmd,"@Id",taxProfileId);
        return await cmd.ExecuteNonQueryAsync(ct)==0?Results.NotFound():Results.NoContent();
    }
    private static string? Validate(TaxProfileInput p)=>!InventoryData.Valid(p.Code,30)||!InventoryData.Valid(p.Name,100)||p.Rate<0||p.Rate>100?"بيانات ملف الضريبة غير صالحة.":null;
    private static void AddRate(SqlCommand cmd,string name,decimal value){var p=cmd.Parameters.Add(name,SqlDbType.Decimal);p.Precision=9;p.Scale=4;p.Value=value;}
}
public sealed record TaxProfileInput(string Code,string Name,decimal Rate,bool IsInclusive);
