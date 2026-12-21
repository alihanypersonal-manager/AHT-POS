using Microsoft.Data.SqlClient;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var connectionString = builder.Configuration.GetConnectionString("AhtPos");
builder.Services.AddSingleton(new DatabaseReadiness(connectionString));

var app = builder.Build();

app.UseExceptionHandler();
app.MapOpenApi();

// Business CRUD remains development-only until phase 10 authentication and authorization are complete.
if (app.Environment.IsDevelopment())
{
    app.MapCompanyStructureEndpoints();
    app.MapCatalogEndpoints();
    app.MapStockDocumentEndpoints();
    app.MapStockTransferEndpoints();
    app.MapStockCountEndpoints();
    app.MapSupplierEndpoints();
    app.MapPurchaseInvoiceEndpoints();
    app.MapPaymentMethodEndpoints();
    app.MapSupplierPaymentEndpoints();
    app.MapTaxProfileEndpoints();
    app.MapPurchaseReturnEndpoints();
    app.MapCustomerEndpoints();
    app.MapSalesInvoiceEndpoints();
    app.MapCustomerPaymentEndpoints();
    app.MapSalesReturnEndpoints();
}

app.MapGet("/health/live", () => Results.Ok(new
{
    status = "healthy",
    service = "aht-pos-api"
}))
.WithName("Liveness");

app.MapGet("/health/ready", async (DatabaseReadiness database, CancellationToken cancellationToken) =>
{
    var result = await database.CheckAsync(cancellationToken);
    return result.IsReady
        ? Results.Ok(new { status = "ready", database = "available" })
        : Results.Json(
            new { status = "not_ready", database = "unavailable", reason = result.Reason },
            statusCode: StatusCodes.Status503ServiceUnavailable);
})
.WithName("Readiness");

app.MapGet("/", () => Results.Ok(new
{
    name = "AHT POS API",
    apiVersion = "0.1.0",
    documentation = "/openapi/v1.json",
    health = new[] { "/health/live", "/health/ready" }
}));

app.Run();

public sealed class DatabaseReadiness(string? connectionString)
{
    public async Task<DatabaseCheckResult> CheckAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return new DatabaseCheckResult(false, "ConnectionStrings:AhtPos is not configured.");
        }

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(cancellationToken);
            return new DatabaseCheckResult(true, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (SqlException)
        {
            return new DatabaseCheckResult(false, "SQL Server connection check failed.");
        }
        catch (InvalidOperationException)
        {
            return new DatabaseCheckResult(false, "Database connection configuration is invalid.");
        }
    }
}

public sealed record DatabaseCheckResult(bool IsReady, string? Reason);
