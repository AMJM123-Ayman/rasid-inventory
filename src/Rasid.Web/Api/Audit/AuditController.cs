using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Common;
using Rasid.Application.Security;
using Rasid.Infrastructure.Audit;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Audit;

[ApiController]
[Route("api/v1/audit")]
[RequirePermission(Permission.ReadAudit)]
public sealed class AuditController(AuditQueries audit) : ControllerBase
{
    /// <summary>Newest first. <paramref name="entity"/>: Invoice, Item, Customer, Warehouse, Invitation, Member or Company.</summary>
    [HttpGet]
    public Task<PagedResult<AuditRow>> List(string? entity, int page = 1, int pageSize = PageRequest.DefaultSize, CancellationToken ct = default) =>
        audit.ListAsync(entity, new PageRequest(page, pageSize), ct);
}
