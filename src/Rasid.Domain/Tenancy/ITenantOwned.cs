namespace Rasid.Domain.Tenancy;

/// <summary>Marks rows that belong to one company. The database layer filters and guards them by company.</summary>
public interface ITenantOwned
{
    Guid TenantId { get; }
}
