using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Domain.Invitations;
using Rasid.Domain.Tenancy;
using Rasid.Infrastructure.Persistence;

namespace Rasid.Infrastructure.Identity;

public sealed record IssuedInvitation(string Token, DateTimeOffset ExpiresAtUtc, string Language);

public abstract record InviteResult
{
    public sealed record Issued(IssuedInvitation Invitation) : InviteResult;

    /// <summary>A user belongs to one company in v1, so an email with an account cannot join another.</summary>
    public sealed record EmailTaken : InviteResult;
}

/// <summary>What the accept page shows before the person picks a password.</summary>
public sealed record InvitationPreview(string CompanyName, string Email, Role Role);

public abstract record AcceptResult
{
    public sealed record Accepted(AccessToken Token, SignedInUser User) : AcceptResult;

    /// <summary>Unknown, already used or expired: one answer for all three.</summary>
    public sealed record InvalidToken : AcceptResult;

    public sealed record EmailTaken : AcceptResult;

    public sealed record WeakPassword(string[] Errors) : AcceptResult;
}

public sealed class InvitationService(
    RasidDbContext db,
    UserManager<AppUser> users,
    TokenService tokens,
    ITenantScope tenantScope,
    TimeProvider clock)
{
    private const int TokenBytes = 32;

    public async Task<InviteResult> InviteAsync(string email, Role role, CancellationToken ct)
    {
        email = email.Trim();
        if (Demo.DemoCompany.IsDemoEmail(email) || await users.FindByEmailAsync(email) is not null)
        {
            return new InviteResult.EmailTaken();
        }

        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        var invitation = Invitation.Create(email, role, Hash(token), clock.GetUtcNow());

        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);

        var language = await db.Tenants.AsNoTracking().Where(t => t.Id == invitation.TenantId).Select(t => t.DefaultLanguage).SingleAsync(ct);
        return new InviteResult.Issued(new IssuedInvitation(token, invitation.ExpiresAtUtc, language));
    }

    public async Task<InvitationPreview?> PreviewAsync(string token, CancellationToken ct)
    {
        if (!LooksLikeOurToken(token))
        {
            return null;
        }

        var hash = Hash(token);
        var now = clock.GetUtcNow();
        // As in AcceptAsync, the token is what names the company, so this read crosses companies.
        var found = await (
                from i in db.Invitations.IgnoreQueryFilters()
                join t in db.Tenants on i.TenantId equals t.Id
                where i.TokenHash == hash
                select new { Invitation = i, t.Name })
            .AsNoTracking()
            .SingleOrDefaultAsync(ct);
        return found is null || !found.Invitation.CanBeAccepted(now)
            ? null
            : new InvitationPreview(found.Name, found.Invitation.Email, found.Invitation.Role);
    }

    public async Task<AcceptResult> AcceptAsync(string token, string password, CancellationToken ct)
    {
        if (!LooksLikeOurToken(token))
        {
            return new AcceptResult.InvalidToken();
        }

        var hash = Hash(token);
        // No company is known yet: the token is what tells us which one, so this one lookup crosses companies.
        var invitation = await db.Invitations.IgnoreQueryFilters().SingleOrDefaultAsync(i => i.TokenHash == hash, ct);
        var now = clock.GetUtcNow();
        if (invitation is null || !invitation.CanBeAccepted(now))
        {
            return new AcceptResult.InvalidToken();
        }

        if (await users.FindByEmailAsync(invitation.Email) is not null)
        {
            return new AcceptResult.EmailTaken();
        }

        using var _ = tenantScope.Enter(invitation.TenantId);
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = invitation.Email, Email = invitation.Email };

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                return created.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName))
                    ? new AcceptResult.EmailTaken()
                    : new AcceptResult.WeakPassword([.. created.Errors.Select(e => e.Description)]);
            }

            invitation.Accept(now);
            db.Memberships.Add(new TenantMembership(invitation.TenantId, user.Id, invitation.Role));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            return new AcceptResult.EmailTaken();
        }

        return new AcceptResult.Accepted(
            tokens.Issue(user.Id, invitation.TenantId, invitation.Role), new SignedInUser(user.Id, invitation.TenantId, invitation.Role));
    }

    private static bool LooksLikeOurToken(string token)
    {
        Span<byte> buffer = stackalloc byte[TokenBytes + 3];
        return token.Length <= 64
            && Base64Url.TryDecodeFromChars(token, buffer, out var written)
            && written == TokenBytes;
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}
