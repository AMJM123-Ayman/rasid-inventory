using Mizan.Domain.Tenancy;

namespace Mizan.Application.Abstractions;

/// <summary>
/// The company and user behind the current request, taken from the signed-in user's token.
/// Never from the request body, query or route.
/// </summary>
public interface ICurrentTenant
{
    bool HasTenant { get; }

    /// <summary>Throws when <see cref="HasTenant"/> is false, so a missing company never reads as Guid.Empty.</summary>
    Guid TenantId { get; }

    Guid UserId { get; }

    Role Role { get; }
}
