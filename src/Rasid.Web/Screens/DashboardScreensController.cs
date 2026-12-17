using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Dashboard;
using Rasid.Application.Security;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}/dashboard")]
[RequirePermission(Permission.ReadLowStock)]
public sealed class DashboardScreensController(DashboardService dashboard) : ScreenController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(await dashboard.GetAsync(User.Can(Permission.ReadSalesDashboard), ct));
}
