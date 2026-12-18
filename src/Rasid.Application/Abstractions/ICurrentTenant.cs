using Rasid.Domain.Tenancy;

namespace Rasid.Application.Abstractions;

/// <summary>
/// The company and user behind the current request, taken from the signed-in user's token.
/// Never from the request body, query or route.
/// </summary>
public interface ICurrentTenant
{
    bool HasTenant { get; }

    /// <summary>Throws when <see cref="HasTenant"/> is false, so a missing company never reads as Guid.Empty.</summary>
    Guid TenantId { get; }

    /// <summary>False inside <see cref="ITenantScope.Enter"/> before anyone has signed in, such as when accepting an invitation.</summary>
    bool HasUser { get; }

    Guid UserId { get; }

    Role Role { get; }
}

/// <summary>
/// Lets an anonymous request act inside one company after it has proved which company that is
/// (for example by presenting an invitation token), so the save guard still checks its writes.
/// </summary>
public interface ITenantScope
{
    IDisposable Enter(Guid tenantId);

    /// <summary>Acts as a known member with no request behind it, such as when filling the demo company.</summary>
    IDisposable Enter(Guid tenantId, Guid userId, Role role);
}
