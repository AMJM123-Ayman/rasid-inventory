using Microsoft.AspNetCore.Authorization;
using Mizan.Application.Security;
using Mizan.Domain.Tenancy;

namespace Mizan.Web.Infrastructure;

public sealed record PermissionRequirement(Permission Permission) : IAuthorizationRequirement;

/// <summary>Marks an endpoint with the permission it needs. The role-to-permission table lives in <see cref="RolePermissions"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute(Permission permission) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public Permission Permission { get; } = permission;

    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(Permission)];
}

public sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        // A token without a company cannot use company endpoints, whatever its role says.
        var hasCompany = Guid.TryParse(context.User.FindFirst(HttpCurrentTenant.TenantClaim)?.Value, out _);
        if (hasCompany
            && Enum.TryParse<Role>(context.User.FindFirst(HttpCurrentTenant.RoleClaim)?.Value, out var role)
            && RolePermissions.For(role).Contains(requirement.Permission))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
