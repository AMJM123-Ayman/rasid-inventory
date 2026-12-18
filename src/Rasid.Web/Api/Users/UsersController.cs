using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Rasid.Application.Security;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Identity;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Users;

public sealed record ChangeRoleRequest([Required] Role? Role);

[ApiController]
[Route("api/v1/users")]
[RequirePermission(Permission.ManageUsers)]
public sealed class UsersController(TeamService team) : ControllerBase
{
    /// <summary>Members of the company and invitations not yet accepted.</summary>
    [HttpGet]
    public Task<TeamDto> List(CancellationToken ct) => team.GetAsync(ct);

    [HttpPut("{userId:guid}/role")]
    public async Task<IActionResult> ChangeRole(Guid userId, ChangeRoleRequest request, CancellationToken ct) =>
        Answer(await team.ChangeRoleAsync(userId, request.Role!.Value, ct));

    [HttpDelete("{userId:guid}")]
    public async Task<IActionResult> Remove(Guid userId, CancellationToken ct) =>
        Answer(await team.RemoveAsync(userId, ct));

    private IActionResult Answer(TeamResult result) => result switch
    {
        TeamResult.Done => NoContent(),
        TeamResult.NotFound => NotFound(),
        TeamResult.Yourself => Problem(statusCode: StatusCodes.Status409Conflict, title: "Not on yourself",
            detail: "You cannot change your own role or remove yourself; the company would be left without an owner."),
        _ => Problem(statusCode: StatusCodes.Status409Conflict, title: "Owner role",
            detail: "The Owner role is not given or taken here. Choose Storekeeper or Accountant."),
    };
}
