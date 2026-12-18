using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Common;
using Rasid.Application.Security;
using Rasid.Infrastructure.Audit;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}/audit")]
[RequirePermission(Permission.ReadAudit)]
public sealed class AuditScreensController(AuditQueries audit) : ScreenController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? entity, int page = 1, CancellationToken ct = default)
    {
        // Unknown values show everything rather than an empty page.
        entity = AuditQueries.Entities.Contains(entity) ? entity : null;
        ViewData["Entity"] = entity;
        return View(await audit.ListAsync(entity, new PageRequest(page), ct));
    }
}
