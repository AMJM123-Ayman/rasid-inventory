using Rasid.Domain.Tenancy;

namespace Rasid.Domain.Customers;

public sealed class Customer : ITenantOwned
{
    public const int NameMaxLength = 150;
    public const int PhoneMaxLength = 20;
    public const int TaxNumberMaxLength = 20;

    private Customer()
    {
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = "";
    public string? Phone { get; private set; }

    /// <summary>Only business customers have one; it is printed on their invoices.</summary>
    public string? TaxNumber { get; private set; }

    public bool IsActive { get; private set; }
    public byte[] Version { get; private set; } = [];

    public static Customer Create(string name, string? phone, string? taxNumber, bool isActive = true)
    {
        var customer = new Customer { Id = Guid.CreateVersion7() };
        customer.Update(name, phone, taxNumber, isActive);
        return customer;
    }

    public void Update(string name, string? phone, string? taxNumber, bool isActive)
    {
        // Names may repeat (two "محمد أحمد" are normal), so nothing here is unique.
        Name = Text.Required(name, NameMaxLength, nameof(name));
        Phone = Text.Optional(phone, PhoneMaxLength, nameof(phone));
        TaxNumber = Text.Optional(taxNumber, TaxNumberMaxLength, nameof(taxNumber));
        IsActive = isActive;
    }
}
