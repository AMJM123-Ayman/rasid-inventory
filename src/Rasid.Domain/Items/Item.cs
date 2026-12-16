using Rasid.Domain.Tenancy;

namespace Rasid.Domain.Items;

public sealed class Item : ITenantOwned
{
    public const int SkuMaxLength = 20;
    public const int NameMaxLength = 150;
    public const decimal MaxPrice = 100_000_000m;
    public const decimal MaxQuantity = 1_000_000_000m;

    private Item()
    {
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Sku { get; private set; } = "";
    public string NameAr { get; private set; } = "";

    /// <summary>Optional: many shops name items in Arabic only. English screens fall back to the Arabic name.</summary>
    public string? NameEn { get; private set; }

    public Unit Unit { get; private set; }
    public decimal SalePrice { get; private set; }

    /// <summary>At or below this quantity the item shows as "below minimum".</summary>
    public decimal ReorderLevel { get; private set; }

    public bool IsActive { get; private set; }
    public byte[] Version { get; private set; } = [];

    public static Item Create(ItemDetails details)
    {
        var item = new Item { Id = Guid.CreateVersion7() };
        item.Update(details);
        return item;
    }

    public void Update(ItemDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        // Same rule as warehouse codes: what is printed on a shelf label, compared without case or edge spaces.
        Sku = Text.Required(details.Sku, SkuMaxLength, nameof(details.Sku)).ToUpperInvariant();
        NameAr = Text.Required(details.NameAr, NameMaxLength, nameof(details.NameAr));
        NameEn = Text.Optional(details.NameEn, NameMaxLength, nameof(details.NameEn));
        Unit = Enum.IsDefined(details.Unit) ? details.Unit : throw new ArgumentOutOfRangeException(nameof(details), "Unknown unit.");
        SalePrice = Amounts.Money(details.SalePrice, MaxPrice, nameof(details.SalePrice));
        ReorderLevel = Amounts.Quantity(details.ReorderLevel, MaxQuantity, nameof(details.ReorderLevel), allowZero: true);
        IsActive = details.IsActive;
    }
}

public sealed record ItemDetails(string Sku, string NameAr, string? NameEn, Unit Unit, decimal SalePrice, decimal ReorderLevel, bool IsActive = true);
