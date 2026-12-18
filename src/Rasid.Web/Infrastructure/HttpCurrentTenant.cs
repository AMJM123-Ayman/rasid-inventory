using Rasid.Application.Abstractions;
using Rasid.Domain.Tenancy;

namespace Rasid.Web.Infrastructure;

/// <summary>Reads the company, user and role from the signed-in user's token claims.</summary>
public sealed class HttpCurrentTenant(IHttpContextAccessor accessor) : ICurrentTenant, ITenantScope
{
    public const string TenantClaim = "tid";
    public const string UserClaim = "sub";
    public const string RoleClaim = "role";

    private Guid? _entered;
    private (Guid UserId, Role Role)? _enteredAs;

    public bool HasTenant => CurrentTenantId is not null;

    public Guid TenantId => CurrentTenantId ?? throw new InvalidOperationException("No company in context.");

    public bool HasUser => _enteredAs is not null || ReadGuid(UserClaim) is not null;

    public Guid UserId => _enteredAs?.UserId ?? ReadGuid(UserClaim) ?? throw new InvalidOperationException("No user in context.");

    public Role Role => _enteredAs?.Role ?? (Enum.TryParse<Role>(accessor.HttpContext?.User.FindFirst(RoleClaim)?.Value, out var role)
        ? role
        : throw new InvalidOperationException("No role in context."));

    private Guid? CurrentTenantId => _entered ?? ReadGuid(TenantClaim);

    public IDisposable Enter(Guid tenantId)
    {
        if (HasTenant)
        {
            throw new InvalidOperationException("A company is already in context.");
        }

        _entered = tenantId;
        return new Exit(this);
    }

    public IDisposable Enter(Guid tenantId, Guid userId, Role role)
    {
        var exit = Enter(tenantId);
        _enteredAs = (userId, role);
        return exit;
    }

    private Guid? ReadGuid(string claim) =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(claim)?.Value, out var id) && id != Guid.Empty ? id : null;

    private sealed class Exit(HttpCurrentTenant owner) : IDisposable
    {
        public void Dispose()
        {
            owner._entered = null;
            owner._enteredAs = null;
        }
    }
}
