using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rasid.Application.Security;
using Rasid.Domain.Invitations;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Identity;
using Rasid.Web.Api.Auth;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Api.Invitations;

public sealed record InviteRequest(
    [Required, EmailAddress, StringLength(Invitation.EmailMaxLength)] string Email,
    [Required] Role? Role);

public sealed record InvitationResponse(string AcceptUrl, DateTimeOffset ExpiresAtUtc);

public sealed record AcceptInvitationRequest(
    [Required, StringLength(64)] string Token,
    [Required, StringLength(128)] string Password);

[ApiController]
[Route("api/v1/invitations")]
public sealed class InvitationsController(InvitationService invitations, TeamService team) : ControllerBase
{
    [HttpPost]
    [RequirePermission(Permission.ManageUsers)]
    public async Task<IActionResult> Invite(InviteRequest request, CancellationToken ct)
    {
        if (request.Role is Role.Owner)
        {
            ModelState.AddModelError(nameof(request.Role), "Invite a Storekeeper or an Accountant.");
            return ValidationProblem();
        }

        return await invitations.InviteAsync(request.Email, request.Role!.Value, ct) switch
        {
            // Email sending is out of scope for v1: the owner copies this link to the person.
            InviteResult.Issued issued => StatusCode(
                StatusCodes.Status201Created, new InvitationResponse(InvitationLinks.AcceptPath(issued.Invitation), issued.Invitation.ExpiresAtUtc)),
            _ => Problem(statusCode: StatusCodes.Status409Conflict, title: "Email already registered",
                detail: "This email already has an account. A user belongs to one company."),
        };
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permission.ManageUsers)]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct) =>
        await team.RevokeAsync(id, ct) == TeamResult.Done ? NoContent() : NotFound();

    [HttpPost("accept")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Accept(AcceptInvitationRequest request, CancellationToken ct) =>
        await invitations.AcceptAsync(request.Token, request.Password, ct) switch
        {
            AcceptResult.Accepted accepted => Ok(new AccessTokenResponse(accepted.Token.Value, accepted.Token.ExpiresAtUtc)),
            AcceptResult.EmailTaken => Problem(statusCode: StatusCodes.Status409Conflict, title: "Email already registered",
                detail: "This email already has an account. A user belongs to one company."),
            AcceptResult.WeakPassword weak => WeakPassword(weak.Errors),
            _ => Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invitation not valid",
                detail: "This invitation link is not valid, was already used or has expired. Ask for a new one."),
        };

    private ActionResult WeakPassword(string[] errors)
    {
        foreach (var error in errors)
        {
            ModelState.AddModelError("password", error);
        }

        return ValidationProblem();
    }
}
