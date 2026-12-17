namespace Rasid.Application.Stock;

/// <summary>A balance that has just dropped to its item's minimum or below.</summary>
public sealed record LowStockAlert(
    Guid WarehouseId,
    string WarehouseName,
    Guid ItemId,
    string Sku,
    string NameAr,
    string? NameEn,
    decimal Quantity,
    decimal ReorderLevel);

/// <summary>Tells the company's signed-in users. Sent after the change is saved, never before.</summary>
public interface ILowStockNotifier
{
    Task SendAsync(Guid tenantId, IReadOnlyList<LowStockAlert> alerts, CancellationToken ct);
}
