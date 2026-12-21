using Microsoft.Data.SqlClient;

var connectionString = Environment.GetEnvironmentVariable("AHT_POS_TEST_CONNECTION_STRING")
    ?? throw new InvalidOperationException("AHT_POS_TEST_CONNECTION_STRING is required.");
var migrationPaths = args.Length > 0
    ? args
    : new[] { "database/migrations/001_initial_core.sql", "database/migrations/002_product_catalog.sql", "database/migrations/003_inventory_operations.sql", "database/migrations/004_purchasing.sql", "database/migrations/005_sales_pos.sql" };

await using var connection = new SqlConnection(connectionString);
for (var attempt = 1; ; attempt++)
{
    try
    {
        await connection.OpenAsync();
        break;
    }
    catch (SqlException) when (attempt < 60)
    {
        await Task.Delay(TimeSpan.FromSeconds(2));
    }
}

Console.WriteLine("SQL Server connection established.");
foreach (var migrationPath in migrationPaths)
{
    var migration = await File.ReadAllTextAsync(migrationPath);
    await using var command = connection.CreateCommand();
    command.CommandTimeout = 180;
    command.CommandText = migration;
    await command.ExecuteNonQueryAsync();
    Console.WriteLine($"Migration {Path.GetFileName(migrationPath)} executed successfully.");
}

// The migration sets XACT_ABORT ON for its own atomic execution; disable it for expected constraint-error assertions.
await using (var sessionOptions = connection.CreateCommand())
{
    sessionOptions.CommandText = "SET XACT_ABORT OFF;";
    await sessionOptions.ExecuteNonQueryAsync();
}

using var transaction = connection.BeginTransaction();
var companyA = Guid.NewGuid();
var companyB = Guid.NewGuid();
var branchA = Guid.NewGuid();
var warehouseA = Guid.NewGuid();

await ExecuteAsync(connection, transaction,
    "INSERT INTO pos.Companies (CompanyId, Code, Name) VALUES (@Id, @Code, @Name);",
    ("@Id", companyA), ("@Code", "CI-A-" + companyA.ToString("N")[..8]), ("@Name", "CI Company A"));
await ExecuteAsync(connection, transaction,
    "INSERT INTO pos.Companies (CompanyId, Code, Name) VALUES (@Id, @Code, @Name);",
    ("@Id", companyB), ("@Code", "CI-B-" + companyB.ToString("N")[..8]), ("@Name", "CI Company B"));
await ExecuteAsync(connection, transaction,
    "INSERT INTO pos.Branches (BranchId, CompanyId, Code, Name) VALUES (@BranchId, @CompanyId, N'MAIN', N'Main branch');",
    ("@BranchId", branchA), ("@CompanyId", companyA));
await ExecuteAsync(connection, transaction,
    "INSERT INTO pos.Warehouses (WarehouseId, CompanyId, BranchId, Code, Name) VALUES (@WarehouseId, @CompanyId, @BranchId, N'MAIN', N'Main warehouse');",
    ("@WarehouseId", warehouseA), ("@CompanyId", companyA), ("@BranchId", branchA));

await ExpectSqlErrorAsync(connection, transaction, 547,
    "INSERT INTO pos.Warehouses (CompanyId, BranchId, Code, Name) VALUES (@CompanyId, @BranchId, N'BAD', N'Cross-tenant');",
    ("@CompanyId", companyB), ("@BranchId", branchA));
await ExpectSqlErrorAsync(connection, transaction, 2627,
    "INSERT INTO pos.Branches (CompanyId, Code, Name) VALUES (@CompanyId, N'MAIN', N'Duplicate');",
    ("@CompanyId", companyA));

transaction.Rollback();
Console.WriteLine("Tenant-isolation and company-scoped uniqueness smoke tests passed.");

static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql,
    params (string Name, object Value)[] parameters)
{
    await using var command = new SqlCommand(sql, connection, transaction);
    foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Name, parameter.Value);
    await command.ExecuteNonQueryAsync();
}

static async Task ExpectSqlErrorAsync(SqlConnection connection, SqlTransaction transaction, int expectedNumber,
    string sql, params (string Name, object Value)[] parameters)
{
    await using var command = new SqlCommand(sql, connection, transaction);
    foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Name, parameter.Value);
    try
    {
        await command.ExecuteNonQueryAsync();
        throw new InvalidOperationException($"Expected SQL error {expectedNumber}, but statement succeeded.");
    }
    catch (SqlException exception) when (exception.Number == expectedNumber)
    {
        Console.WriteLine($"Expected integrity constraint rejected invalid data (SQL {expectedNumber}).");
    }
}
