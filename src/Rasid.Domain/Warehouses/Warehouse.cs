using Rasid.Domain.Tenancy;

namespace Rasid.Domain.Warehouses;

public sealed class Warehouse : ITenantOwned
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 100;

    private Warehouse()
    {
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public bool IsActive { get; private set; }

    /// <summary>Changes on every save; an edit based on an older value is refused.</summary>
    public byte[] Version { get; private set; } = [];

    public static Warehouse Create(string code, string name)
    {
        var warehouse = new Warehouse { Id = Guid.CreateVersion7(), IsActive = true };
        warehouse.Update(code, name, isActive: true);
        return warehouse;
    }

    public void Update(string code, string name, bool isActive)
    {
        // Codes are compared as typed on paper labels: "wh-1" and " WH-1" are the same warehouse.
        Code = Text.Required(code, CodeMaxLength, nameof(code)).ToUpperInvariant();
        Name = Text.Required(name, NameMaxLength, nameof(name));
        IsActive = isActive;
    }
}
