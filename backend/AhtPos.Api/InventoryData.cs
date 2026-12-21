using System.Data;
using Microsoft.Data.SqlClient;

public static class InventoryData
{
    public static string ConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString("AhtPos")
        ?? throw new InvalidOperationException("ConnectionStrings:AhtPos is not configured.");

    public static bool Valid(string? value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= maxLength;

    public static void AddText(SqlCommand command, string name, string value, int size) =>
        command.Parameters.Add(name, SqlDbType.NVarChar, size).Value = value.Trim();

    public static void AddGuid(SqlCommand command, string name, Guid value) =>
        command.Parameters.Add(name, SqlDbType.UniqueIdentifier).Value = value;

    public static void AddDecimal(SqlCommand command, string name, decimal value, byte precision = 19, byte scale = 4)
    {
        var parameter = command.Parameters.Add(name, SqlDbType.Decimal);
        parameter.Precision = precision;
        parameter.Scale = scale;
        parameter.Value = value;
    }

    public static async Task<InventoryProductUnit?> ResolveProductUnitAsync(
        SqlConnection connection, SqlTransaction transaction, Guid companyId, Guid productId, Guid unitId, CancellationToken ct)
    {
        const string sql = """
            SELECT pu.ConversionToBase, baseUnit.DecimalPlaces, p.TrackInventory, p.Name
            FROM pos.ProductUnits pu
            INNER JOIN pos.Products p ON p.CompanyId=pu.CompanyId AND p.ProductId=pu.ProductId
            INNER JOIN pos.Units selectedUnit ON selectedUnit.CompanyId=pu.CompanyId AND selectedUnit.UnitId=pu.UnitId
            INNER JOIN pos.Units baseUnit ON baseUnit.CompanyId=p.CompanyId AND baseUnit.UnitId=p.UnitId
            WHERE pu.CompanyId=@CompanyId AND pu.ProductId=@ProductId AND pu.UnitId=@UnitId
              AND pu.IsActive=1 AND selectedUnit.IsActive=1 AND baseUnit.IsActive=1 AND p.IsActive=1;
            """;
        await using var command = new SqlCommand(sql, connection, transaction);
        AddGuid(command, "@CompanyId", companyId);
        AddGuid(command, "@ProductId", productId);
        AddGuid(command, "@UnitId", unitId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new InventoryProductUnit(reader.GetDecimal(0), reader.GetByte(1), reader.GetBoolean(2), reader.GetString(3));
    }

    public static async Task<InventoryBalance> LockBalanceAsync(
        SqlConnection connection, SqlTransaction transaction, Guid companyId, Guid warehouseId, Guid productId, CancellationToken ct)
    {
        const string sql = """
            SELECT QuantityOnHand, AverageUnitCost
            FROM pos.StockBalances WITH (UPDLOCK, HOLDLOCK)
            WHERE CompanyId=@CompanyId AND WarehouseId=@WarehouseId AND ProductId=@ProductId;
            """;
        await using var command = new SqlCommand(sql, connection, transaction);
        AddGuid(command, "@CompanyId", companyId);
        AddGuid(command, "@WarehouseId", warehouseId);
        AddGuid(command, "@ProductId", productId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return new InventoryBalance(0m, 0m, false);
        return new InventoryBalance(reader.GetDecimal(0), reader.GetDecimal(1), true);
    }

    public static async Task SaveBalanceAsync(
        SqlConnection connection, SqlTransaction transaction, Guid companyId, Guid warehouseId, Guid productId,
        decimal quantity, decimal averageCost, CancellationToken ct)
    {
        const string update = """
            UPDATE pos.StockBalances
            SET QuantityOnHand=@Quantity, AverageUnitCost=@AverageCost, UpdatedAtUtc=SYSUTCDATETIME()
            WHERE CompanyId=@CompanyId AND WarehouseId=@WarehouseId AND ProductId=@ProductId;
            """;
        await using var command = new SqlCommand(update, connection, transaction);
        AddGuid(command, "@CompanyId", companyId);
        AddGuid(command, "@WarehouseId", warehouseId);
        AddGuid(command, "@ProductId", productId);
        AddDecimal(command, "@Quantity", quantity);
        AddDecimal(command, "@AverageCost", averageCost);
        if (await command.ExecuteNonQueryAsync(ct) == 0)
        {
            const string insert = """
                INSERT pos.StockBalances(CompanyId,WarehouseId,ProductId,QuantityOnHand,AverageUnitCost)
                VALUES(@CompanyId,@WarehouseId,@ProductId,@Quantity,@AverageCost);
                """;
            await using var insertCommand = new SqlCommand(insert, connection, transaction);
            AddGuid(insertCommand, "@CompanyId", companyId);
            AddGuid(insertCommand, "@WarehouseId", warehouseId);
            AddGuid(insertCommand, "@ProductId", productId);
            AddDecimal(insertCommand, "@Quantity", quantity);
            AddDecimal(insertCommand, "@AverageCost", averageCost);
            await insertCommand.ExecuteNonQueryAsync(ct);
        }
    }

    public static async Task InsertMovementAsync(
        SqlConnection connection, SqlTransaction transaction, Guid companyId, Guid branchId, Guid warehouseId,
        Guid productId, byte movementType, decimal quantityDelta, decimal unitCost, Guid sourceDocumentId,
        byte sourceDocumentType, DateTime occurredAtUtc, string idempotencyKey, CancellationToken ct)
    {
        const string sql = """
            INSERT pos.StockMovements
                (StockMovementId,CompanyId,BranchId,WarehouseId,ProductId,MovementType,QuantityDelta,UnitCost,
                 SourceDocumentId,SourceDocumentType,OccurredAtUtc,IdempotencyKey)
            VALUES
                (NEWID(),@CompanyId,@BranchId,@WarehouseId,@ProductId,@MovementType,@QuantityDelta,@UnitCost,
                 @SourceDocumentId,@SourceDocumentType,@OccurredAtUtc,@IdempotencyKey);
            """;
        await using var command = new SqlCommand(sql, connection, transaction);
        AddGuid(command, "@CompanyId", companyId);
        AddGuid(command, "@BranchId", branchId);
        AddGuid(command, "@WarehouseId", warehouseId);
        AddGuid(command, "@ProductId", productId);
        command.Parameters.Add("@MovementType", SqlDbType.TinyInt).Value = movementType;
        AddDecimal(command, "@QuantityDelta", quantityDelta);
        AddDecimal(command, "@UnitCost", unitCost);
        AddGuid(command, "@SourceDocumentId", sourceDocumentId);
        command.Parameters.Add("@SourceDocumentType", SqlDbType.TinyInt).Value = sourceDocumentType;
        command.Parameters.Add("@OccurredAtUtc", SqlDbType.DateTime2).Value = occurredAtUtc;
        AddText(command, "@IdempotencyKey", idempotencyKey, 100);
        await command.ExecuteNonQueryAsync(ct);
    }

    public static async Task<bool> IsWarehouseCountLockedAsync(
        SqlConnection connection, SqlTransaction transaction, Guid companyId, Guid warehouseId, CancellationToken ct)
    {
        const string sql = "SELECT CASE WHEN EXISTS(SELECT 1 FROM pos.StockCounts WITH (UPDLOCK,HOLDLOCK) WHERE CompanyId=@CompanyId AND WarehouseId=@WarehouseId AND Status=1) THEN 1 ELSE 0 END;";
        await using var command = new SqlCommand(sql, connection, transaction);
        AddGuid(command, "@CompanyId", companyId);
        AddGuid(command, "@WarehouseId", warehouseId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct)) == 1;
    }

    public static decimal RoundQuantity(decimal value, byte decimalPlaces) =>
        decimal.Round(value, decimalPlaces, MidpointRounding.AwayFromZero);

    public static decimal RoundCost(decimal value) =>
        decimal.Round(value, 4, MidpointRounding.AwayFromZero);
}

public sealed record InventoryProductUnit(decimal ConversionToBase, byte BaseDecimalPlaces, bool TrackInventory, string ProductName);
public sealed record InventoryBalance(decimal QuantityOnHand, decimal AverageUnitCost, bool Exists);
