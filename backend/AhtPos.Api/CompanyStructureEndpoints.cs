using System.Data;
using Microsoft.Data.SqlClient;

public static class CompanyStructureEndpoints
{
    public static IEndpointRouteBuilder MapCompanyStructureEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var companies = endpoints.MapGroup("/api/companies");
        companies.MapGet("", ListCompanies);
        companies.MapPost("", CreateCompany);
        companies.MapPut("/{companyId:guid}", UpdateCompany);
        companies.MapDelete("/{companyId:guid}", DeactivateCompany);

        var branches = endpoints.MapGroup("/api/companies/{companyId:guid}/branches");
        branches.MapGet("", ListBranches);
        branches.MapPost("", CreateBranch);
        branches.MapPut("/{branchId:guid}", UpdateBranch);
        branches.MapDelete("/{branchId:guid}", DeactivateBranch);

        var warehouses = endpoints.MapGroup("/api/companies/{companyId:guid}/branches/{branchId:guid}/warehouses");
        warehouses.MapGet("", ListWarehouses);
        warehouses.MapPost("", CreateWarehouse);
        warehouses.MapPut("/{warehouseId:guid}", UpdateWarehouse);
        warehouses.MapDelete("/{warehouseId:guid}", DeactivateWarehouse);

        return endpoints;
    }

    private static string ConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString("AhtPos")
        ?? throw new InvalidOperationException("ConnectionStrings:AhtPos is not configured.");

    private static async Task<IResult> ListCompanies(IConfiguration config, CancellationToken ct)
    {
        const string sql = """
            SELECT CompanyId, Code, Name, CurrencyCode, TimeZoneId, IsActive, CreatedAtUtc
            FROM pos.Companies ORDER BY Name;
            """;
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<object>();
        while (await reader.ReadAsync(ct))
            items.Add(new { id = reader.GetGuid(0), code = reader.GetString(1), name = reader.GetString(2),
                currencyCode = reader.GetString(3), timeZoneId = reader.GetString(4),
                isActive = reader.GetBoolean(5), createdAtUtc = reader.GetDateTime(6) });
        return Results.Ok(items);
    }

    private static async Task<IResult> CreateCompany(CompanyInput input, IConfiguration config, CancellationToken ct)
    {
        if (!Valid(input.Code, 30) || !Valid(input.Name, 200) || !Valid(input.CurrencyCode, 3) ||
            !Valid(input.TimeZoneId, 100) || input.CurrencyCode.Length != 3)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["company"] = ["بيانات الشركة غير مكتملة أو تتجاوز الحدود المسموحة."] });
        const string sql = """
            INSERT INTO pos.Companies (Code, Name, CurrencyCode, TimeZoneId)
            OUTPUT INSERTED.CompanyId
            VALUES (@Code, @Name, @CurrencyCode, @TimeZoneId);
            """;
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        Add(command, "@Code", input.Code.Trim().ToUpperInvariant(), 30);
        Add(command, "@Name", input.Name.Trim(), 200);
        Add(command, "@CurrencyCode", input.CurrencyCode.Trim().ToUpperInvariant(), 3);
        Add(command, "@TimeZoneId", input.TimeZoneId.Trim(), 100);
        try
        {
            var id = (Guid)(await command.ExecuteScalarAsync(ct))!;
            return Results.Created($"/api/companies/{id}", new { id });
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return Results.Conflict(new { error = "يوجد بالفعل كود شركة مطابق." });
        }
    }

    private static async Task<IResult> UpdateCompany(Guid companyId, CompanyInput input, IConfiguration config, CancellationToken ct)
    {
        if (!Valid(input.Code, 30) || !Valid(input.Name, 200) || !Valid(input.CurrencyCode, 3) ||
            !Valid(input.TimeZoneId, 100) || input.CurrencyCode.Length != 3)
            return Results.BadRequest(new { error = "بيانات الشركة غير صالحة." });
        const string sql = """
            UPDATE pos.Companies SET Code=@Code, Name=@Name, CurrencyCode=@CurrencyCode, TimeZoneId=@TimeZoneId
            WHERE CompanyId=@CompanyId;
            """;
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        Add(command, "@Code", input.Code.Trim().ToUpperInvariant(), 30);
        Add(command, "@Name", input.Name.Trim(), 200);
        Add(command, "@CurrencyCode", input.CurrencyCode.Trim().ToUpperInvariant(), 3);
        Add(command, "@TimeZoneId", input.TimeZoneId.Trim(), 100);
        command.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
        try { return await command.ExecuteNonQueryAsync(ct) == 0 ? Results.NotFound() : Results.NoContent(); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return Results.Conflict(new { error = "كود الشركة مستخدم بالفعل." }); }
    }

    private static async Task<IResult> DeactivateCompany(Guid companyId, IConfiguration config, CancellationToken ct)
    {
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var company = new SqlCommand(
            "UPDATE pos.Companies SET IsActive=0 WHERE CompanyId=@CompanyId;", connection, transaction);
        company.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
        if (await company.ExecuteNonQueryAsync(ct) == 0)
        {
            await transaction.RollbackAsync(ct);
            return Results.NotFound();
        }
        await using (var branches = new SqlCommand(
            "UPDATE pos.Branches SET IsActive=0 WHERE CompanyId=@CompanyId;", connection, transaction))
        {
            branches.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
            await branches.ExecuteNonQueryAsync(ct);
        }
        await using (var warehouses = new SqlCommand(
            "UPDATE pos.Warehouses SET IsActive=0 WHERE CompanyId=@CompanyId;", connection, transaction))
        {
            warehouses.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
            await warehouses.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ListBranches(Guid companyId, IConfiguration config, CancellationToken ct)
    {
        const string sql = """
            SELECT BranchId, Code, Name, IsActive, CreatedAtUtc
            FROM pos.Branches WHERE CompanyId=@CompanyId ORDER BY Name;
            """;
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<object>();
        while (await reader.ReadAsync(ct))
            items.Add(new { id = reader.GetGuid(0), code = reader.GetString(1), name = reader.GetString(2),
                isActive = reader.GetBoolean(3), createdAtUtc = reader.GetDateTime(4) });
        return Results.Ok(items);
    }

    private static async Task<IResult> CreateBranch(Guid companyId, NamedInput input, IConfiguration config, CancellationToken ct)
    {
        if (!Valid(input.Code, 30) || !Valid(input.Name, 200)) return Results.BadRequest(new { error = "كود واسم الفرع مطلوبان." });
        const string sql = """
            INSERT INTO pos.Branches (CompanyId, Code, Name)
            OUTPUT INSERTED.BranchId
            SELECT @CompanyId, @Code, @Name WHERE EXISTS (SELECT 1 FROM pos.Companies WHERE CompanyId=@CompanyId AND IsActive=1);
            """;
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
        Add(command, "@Code", input.Code.Trim().ToUpperInvariant(), 30);
        Add(command, "@Name", input.Name.Trim(), 200);
        try
        {
            var result = await command.ExecuteScalarAsync(ct);
            return result is Guid id ? Results.Created($"/api/companies/{companyId}/branches/{id}", new { id }) : Results.NotFound();
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return Results.Conflict(new { error = "كود الفرع مستخدم داخل الشركة." }); }
    }

    private static async Task<IResult> UpdateBranch(Guid companyId, Guid branchId, NamedInput input, IConfiguration config, CancellationToken ct)
    {
        if (!Valid(input.Code, 30) || !Valid(input.Name, 200)) return Results.BadRequest(new { error = "كود واسم الفرع مطلوبان." });
        const string sql = "UPDATE pos.Branches SET Code=@Code, Name=@Name WHERE CompanyId=@CompanyId AND BranchId=@Id;";
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
        command.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = branchId;
        Add(command, "@Code", input.Code.Trim().ToUpperInvariant(), 30);
        Add(command, "@Name", input.Name.Trim(), 200);
        try { return await command.ExecuteNonQueryAsync(ct) == 0 ? Results.NotFound() : Results.NoContent(); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return Results.Conflict(new { error = "كود الفرع مستخدم داخل الشركة." }); }
    }

    private static Task<IResult> DeactivateBranch(Guid companyId, Guid branchId, IConfiguration config, CancellationToken ct) =>
        SetActive("pos.Branches", "BranchId", branchId, "CompanyId", companyId, false, config, ct);

    private static async Task<IResult> ListWarehouses(Guid companyId, Guid branchId, IConfiguration config, CancellationToken ct)
    {
        const string sql = """
            SELECT WarehouseId, Code, Name, IsActive
            FROM pos.Warehouses WHERE CompanyId=@CompanyId AND BranchId=@BranchId ORDER BY Name;
            """;
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
        command.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = branchId;
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<object>();
        while (await reader.ReadAsync(ct))
            items.Add(new { id = reader.GetGuid(0), code = reader.GetString(1), name = reader.GetString(2), isActive = reader.GetBoolean(3) });
        return Results.Ok(items);
    }

    private static async Task<IResult> CreateWarehouse(Guid companyId, Guid branchId, NamedInput input, IConfiguration config, CancellationToken ct)
    {
        if (!Valid(input.Code, 30) || !Valid(input.Name, 150)) return Results.BadRequest(new { error = "كود واسم المخزن مطلوبان." });
        const string sql = """
            INSERT INTO pos.Warehouses (CompanyId, BranchId, Code, Name)
            OUTPUT INSERTED.WarehouseId
            SELECT @CompanyId, @BranchId, @Code, @Name
            WHERE EXISTS (SELECT 1 FROM pos.Companies c INNER JOIN pos.Branches b ON b.CompanyId=c.CompanyId WHERE c.CompanyId=@CompanyId AND b.BranchId=@BranchId AND c.IsActive=1 AND b.IsActive=1);
            """;
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
        command.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = branchId;
        Add(command, "@Code", input.Code.Trim().ToUpperInvariant(), 30);
        Add(command, "@Name", input.Name.Trim(), 150);
        try
        {
            var result = await command.ExecuteScalarAsync(ct);
            return result is Guid id ? Results.Created($"/api/companies/{companyId}/branches/{branchId}/warehouses/{id}", new { id }) : Results.NotFound();
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return Results.Conflict(new { error = "كود المخزن مستخدم داخل الفرع." }); }
    }

    private static async Task<IResult> UpdateWarehouse(Guid companyId, Guid branchId, Guid warehouseId, NamedInput input, IConfiguration config, CancellationToken ct)
    {
        if (!Valid(input.Code, 30) || !Valid(input.Name, 150)) return Results.BadRequest(new { error = "كود واسم المخزن مطلوبان." });
        const string sql = """
            UPDATE pos.Warehouses SET Code=@Code, Name=@Name
            WHERE CompanyId=@CompanyId AND BranchId=@BranchId AND WarehouseId=@Id;
            """;
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@CompanyId", SqlDbType.UniqueIdentifier).Value = companyId;
        command.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = branchId;
        command.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = warehouseId;
        Add(command, "@Code", input.Code.Trim().ToUpperInvariant(), 30);
        Add(command, "@Name", input.Name.Trim(), 150);
        try { return await command.ExecuteNonQueryAsync(ct) == 0 ? Results.NotFound() : Results.NoContent(); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return Results.Conflict(new { error = "كود المخزن مستخدم داخل الفرع." }); }
    }

    private static Task<IResult> DeactivateWarehouse(Guid companyId, Guid branchId, Guid warehouseId, IConfiguration config, CancellationToken ct) =>
        SetActive("pos.Warehouses", "WarehouseId", warehouseId, "CompanyId", companyId, false, config, ct, "BranchId", branchId);

    private static async Task<IResult> SetActive(string table, string idColumn, Guid id, string? scopeColumn, Guid? scopeId,
        bool active, IConfiguration config, CancellationToken ct, string? secondScopeColumn = null, Guid? secondScopeId = null)
    {
        var sql = $"UPDATE {table} SET IsActive=@Active WHERE {idColumn}=@Id";
        if (scopeColumn is not null) sql += $" AND {scopeColumn}=@ScopeId";
        if (secondScopeColumn is not null) sql += $" AND {secondScopeColumn}=@SecondScopeId";
        await using var connection = new SqlConnection(ConnectionString(config));
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@Active", SqlDbType.Bit).Value = active;
        command.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
        if (scopeColumn is not null) command.Parameters.Add("@ScopeId", SqlDbType.UniqueIdentifier).Value = scopeId!.Value;
        if (secondScopeColumn is not null) command.Parameters.Add("@SecondScopeId", SqlDbType.UniqueIdentifier).Value = secondScopeId!.Value;
        return await command.ExecuteNonQueryAsync(ct) == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static bool Valid(string? value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= maxLength;

    private static void Add(SqlCommand command, string name, string value, int size) =>
        command.Parameters.Add(name, SqlDbType.NVarChar, size).Value = value;
}

public sealed record CompanyInput(string Code, string Name, string CurrencyCode, string TimeZoneId);
public sealed record NamedInput(string Code, string Name);
