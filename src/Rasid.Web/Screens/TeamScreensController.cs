using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Rasid.Application.Company;
using Rasid.Application.Security;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Identity;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}/users")]
[RequirePermission(Permission.ManageUsers)]
public sealed class TeamScreensController(TeamService team, InvitationService invitations, IStringLocalizer<SharedResource> text) : ScreenController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Team"] = await team.GetAsync(ct);
        return View(new InviteForm());
    }

    [HttpPost("invite")]
    [LockedInDemo]
    public async Task<IActionResult> Invite(InviteForm form, CancellationToken ct)
    {
        if (form.Role is Role.Owner)
        {
            ModelState.AddModelError(nameof(form.Role), text["NotValidValue"]);
        }

        if (ModelState.IsValid)
        {
            switch (await invitations.InviteAsync(form.Email, form.Role!.Value, ct))
            {
                case InviteResult.Issued issued:
                    // Shown once: only the token's hash is stored, so this page is the one chance to copy it.
                    TempData["InviteLink"] = $"{Request.Scheme}://{Request.Host}{InvitationLinks.AcceptPath(issued.Invitation)}";
                    TempData["InviteEmail"] = form.Email.Trim();
                    return LocalRedirect($"/{Culture}/users");
                default:
                    ModelState.AddModelError(nameof(form.Email), text["EmailHasAccount"]);
                    break;
            }
        }

        ViewData["Team"] = await team.GetAsync(ct);
        return View("Index", form);
    }

    [HttpPost("{userId:guid}/role")]
    [LockedInDemo]
    public async Task<IActionResult> ChangeRole(Guid userId, Role role, CancellationToken ct) =>
        Done(await team.ChangeRoleAsync(userId, role, ct), "RoleChanged");

    [HttpPost("{userId:guid}/remove")]
    [LockedInDemo]
    public async Task<IActionResult> Remove(Guid userId, CancellationToken ct) =>
        Done(await team.RemoveAsync(userId, ct), "MemberRemoved");

    [HttpPost("invitations/{id:guid}/revoke")]
    [LockedInDemo]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct) =>
        Done(await team.RevokeAsync(id, ct), "InvitationRevoked");

    private IActionResult Done(TeamResult result, string message)
    {
        if (result == TeamResult.NotFound)
        {
            return NotFound();
        }

        // The page never offers these on the owner's own row; a hand-made post gets a plain refusal.
        if (result != TeamResult.Done)
        {
            return BadRequest();
        }

        TempData["Saved"] = text[message].Value;
        return LocalRedirect($"/{Culture}/users");
    }
}

[Route("{culture:culture}/settings")]
[RequirePermission(Permission.ManageCompany)]
public sealed class CompanyScreensController(CompanyService company, IStringLocalizer<SharedResource> text) : ScreenController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var current = await company.GetAsync(ct);
        ViewData["Company"] = current;
        // Dividing by 1.00…0 drops the stored trailing zeros, so the field shows 14 rather than 14.00.
        return View(new CompanyForm { Name = current.Name, VatRate = current.VatRate / 1.000000000000000000000000000000000m, DefaultLanguage = current.DefaultLanguage });
    }

    [HttpPost("")]
    [LockedInDemo]
    public async Task<IActionResult> Index(CompanyForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            ViewData["Company"] = await company.GetAsync(ct);
            return View(form);
        }

        await company.UpdateAsync(new CompanySettings(form.Name, form.VatRate, form.DefaultLanguage), ct);
        TempData["Saved"] = text["SettingsSaved"].Value;
        return LocalRedirect($"/{Culture}/settings");
    }
}
