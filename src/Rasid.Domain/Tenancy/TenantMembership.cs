namespace Rasid.Domain.Tenancy;

public sealed class TenantMembership(Guid tenantId, Guid userId, Role role)
{
    public Guid TenantId { get; private set; } = tenantId;
    public Guid UserId { get; private set; } = userId;
    public Role Role { get; private set; } = role;
}
