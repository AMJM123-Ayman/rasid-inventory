using Mizan.Application.Abstractions;
using Mizan.Domain.Tenancy;

namespace Mizan.Web.Infrastructure;

/// <summary>Reads the company, user and role from the signed-in user's token claims.</summary>
public sealed class HttpCurrentTenant(IHttpContextAccessor accessor) : ICurrentTenant
{
    public const string TenantClaim = "tid";
    public const string UserClaim = "sub";
    public const string RoleClaim = "role";

    public bool HasTenant => ReadGuid(TenantClaim) is not null;

    public Guid TenantId => ReadGuid(TenantClaim) ?? throw new InvalidOperationException("No company in context.");

    public Guid UserId => ReadGuid(UserClaim) ?? throw new InvalidOperationException("No user in context.");

    public Role Role => Enum.TryParse<Role>(accessor.HttpContext?.User.FindFirst(RoleClaim)?.Value, out var role)
        ? role
        : throw new InvalidOperationException("No role in context.");

    private Guid? ReadGuid(string claim) =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(claim)?.Value, out var id) && id != Guid.Empty ? id : null;
}
