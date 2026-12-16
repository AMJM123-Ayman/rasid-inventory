using Rasid.Domain.Tenancy;

namespace Rasid.Domain.Stock;

/// <summary>
/// Current quantity of one item in one warehouse. Written only by StockService with single SQL statements
/// (see ADR 0005), in the same transaction as the movement; EF Core only reads it.
/// </summary>
public sealed class StockBalance : ITenantOwned
{
    private StockBalance()
    {
    }

    public Guid TenantId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid ItemId { get; private set; }
    public decimal Quantity { get; private set; }
}
