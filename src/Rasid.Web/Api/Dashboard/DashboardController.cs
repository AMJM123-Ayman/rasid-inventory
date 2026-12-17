using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Abstractions;
using Rasid.Application.Dashboard;
using Rasid.Application.Security;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Dashboard;

[ApiController]
[Route("api/v1/dashboard")]
[RequirePermission(Permission.ReadLowStock)]
public sealed class DashboardController(DashboardService dashboard, ICurrentTenant tenant) : ControllerBase
{
    /// <summary>Sales figures are null for a role without ReadSalesDashboard (the storekeeper sees only low stock).</summary>
    [HttpGet]
    public Task<DashboardView> Get(CancellationToken ct) =>
        dashboard.GetAsync(RolePermissions.For(tenant.Role).Contains(Permission.ReadSalesDashboard), ct);
}
