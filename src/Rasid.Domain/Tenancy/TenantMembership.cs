namespace Rasid.Domain.Tenancy;

public sealed class TenantMembership(Guid tenantId, Guid userId, Role role)
{
    public Guid TenantId { get; private set; } = tenantId;
    public Guid UserId { get; private set; } = userId;
    public Role Role { get; private set; } = role;

    /// <summary>Between Storekeeper and Accountant. The Owner role is never given or taken here.</summary>
    public void ChangeRole(Role role)
    {
        if (role is Role.Owner || Role is Role.Owner)
        {
            throw new InvalidOperationException("The Owner role is not changed this way.");
        }

        Role = role;
    }
}
