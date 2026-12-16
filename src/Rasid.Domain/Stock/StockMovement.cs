using Rasid.Domain.Tenancy;

namespace Rasid.Domain.Stock;

public enum MovementType
{
    Receipt,
    Issue,
    Transfer,
    Adjustment,
    Sale,
    SaleReversal,
}

/// <summary>One line of the stock ledger. Never edited or deleted; a mistake is fixed by a new movement.</summary>
public sealed class StockMovement : ITenantOwned
{
    public const int ReferenceMaxLength = 200;

    private StockMovement()
    {
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid ItemId { get; private set; }

    /// <summary>Positive adds to the warehouse, negative takes from it.</summary>
    public decimal Quantity { get; private set; }

    public MovementType Type { get; private set; }
    public string? Reference { get; private set; }

    /// <summary>Shared by the rows one operation writes, such as both halves of a transfer.</summary>
    public Guid OperationId { get; private set; }

    public Guid UserId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static StockMovement Record(
        Guid operationId, Guid warehouseId, Guid itemId, decimal quantity, MovementType type, string? reference, Guid userId, DateTimeOffset now)
    {
        if (quantity == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "A movement must change the balance.");
        }

        return new StockMovement
        {
            Id = Guid.CreateVersion7(),
            OperationId = operationId,
            WarehouseId = warehouseId,
            ItemId = itemId,
            Quantity = quantity,
            Type = type,
            Reference = Text.Optional(reference, ReferenceMaxLength, nameof(reference)),
            UserId = userId,
            CreatedAtUtc = now.ToUniversalTime(),
        };
    }
}
