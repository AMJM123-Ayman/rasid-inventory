using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Persistence;

namespace Rasid.Infrastructure.Identity;

public sealed record MemberDto(Guid UserId, string Email, Role Role, bool IsYou);

public sealed record PendingInvitationDto(Guid Id, string Email, Role Role, DateTimeOffset ExpiresAtUtc);

public sealed record TeamDto(IReadOnlyList<MemberDto> Members, IReadOnlyList<PendingInvitationDto> Pending);

public enum TeamResult
{
    Done,
    NotFound,

    /// <summary>The Owner cannot demote or remove themself: the company would be left without one.</summary>
    Yourself,

    /// <summary>The Owner role is not given or taken from this page.</summary>
    OwnerRole,
}

/// <summary>
/// The Owner's view of the company's people. Memberships are not filtered by the company automatically
/// (sign-in has to find them before a company is known), so every query here names the company itself.
/// </summary>
public sealed class TeamService(RasidDbContext db, ICurrentTenant tenant, TimeProvider clock)
{
    public async Task<TeamDto> GetAsync(CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        var members = await (
                from m in db.Memberships.AsNoTracking()
                join u in db.Users on m.UserId equals u.Id
                where m.TenantId == tenantId
                orderby m.Role, u.Email
                select new MemberDto(m.UserId, u.Email!, m.Role, m.UserId == tenant.UserId))
            .ToListAsync(ct);

        var now = clock.GetUtcNow();
        var pending = await db.Invitations.AsNoTracking()
            .Where(i => i.AcceptedAtUtc == null && i.ExpiresAtUtc > now)
            .OrderByDescending(i => i.ExpiresAtUtc)
            .Select(i => new PendingInvitationDto(i.Id, i.Email, i.Role, i.ExpiresAtUtc))
            .ToListAsync(ct);

        return new TeamDto(members, pending);
    }

    public async Task<TeamResult> ChangeRoleAsync(Guid userId, Role role, CancellationToken ct)
    {
        if (role is Role.Owner)
        {
            return TeamResult.OwnerRole;
        }

        if (await FindAsync(userId, ct) is not { } membership)
        {
            return TeamResult.NotFound;
        }

        if (userId == tenant.UserId)
        {
            return TeamResult.Yourself;
        }

        if (membership.Role is Role.Owner)
        {
            return TeamResult.OwnerRole;
        }

        membership.ChangeRole(role);
        await db.SaveChangesAsync(ct);
        return TeamResult.Done;
    }

    /// <summary>
    /// Takes the person out of the company: their sign-in, cookie and token stop working at once.
    /// The account itself stays, because movements and invoices point at who made them.
    /// </summary>
    public async Task<TeamResult> RemoveAsync(Guid userId, CancellationToken ct)
    {
        if (await FindAsync(userId, ct) is not { } membership)
        {
            return TeamResult.NotFound;
        }

        if (userId == tenant.UserId)
        {
            return TeamResult.Yourself;
        }

        if (membership.Role is Role.Owner)
        {
            return TeamResult.OwnerRole;
        }

        db.Memberships.Remove(membership);
        await db.SaveChangesAsync(ct);
        return TeamResult.Done;
    }

    /// <summary>Deletes a pending invitation, so its link stops working. Accepted ones are history and stay.</summary>
    public async Task<TeamResult> RevokeAsync(Guid invitationId, CancellationToken ct)
    {
        var invitation = await db.Invitations.SingleOrDefaultAsync(i => i.Id == invitationId && i.AcceptedAtUtc == null, ct);
        if (invitation is null)
        {
            return TeamResult.NotFound;
        }

        db.Invitations.Remove(invitation);
        await db.SaveChangesAsync(ct);
        return TeamResult.Done;
    }

    private Task<TenantMembership?> FindAsync(Guid userId, CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        return db.Memberships.SingleOrDefaultAsync(m => m.TenantId == tenantId && m.UserId == userId, ct);
    }
}
