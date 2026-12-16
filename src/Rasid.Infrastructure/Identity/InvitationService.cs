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

public sealed record IssuedInvitation(string Token, DateTimeOffset ExpiresAtUtc);

public abstract record AcceptResult
{
    public sealed record Accepted(AccessToken Token) : AcceptResult;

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

    public async Task<IssuedInvitation> InviteAsync(string email, Role role, CancellationToken ct)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        var invitation = Invitation.Create(email, role, Hash(token), clock.GetUtcNow());

        db.Invitations.Add(invitation);
        await db.SaveChangesAsync(ct);

        return new IssuedInvitation(token, invitation.ExpiresAtUtc);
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

        return new AcceptResult.Accepted(tokens.Issue(user.Id, invitation.TenantId, invitation.Role));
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
