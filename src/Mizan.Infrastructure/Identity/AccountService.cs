using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mizan.Application.Abstractions;
using Mizan.Domain.Tenancy;
using Mizan.Infrastructure.Persistence;

namespace Mizan.Infrastructure.Identity;

public sealed record SignUp(string CompanyName, Country Country, string Email, string Password, string Language);

public abstract record SignUpResult
{
    public sealed record Created(AccessToken Token) : SignUpResult;

    public sealed record EmailTaken : SignUpResult;

    /// <summary>Password rule failures, keyed like a validation problem.</summary>
    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : SignUpResult;
}

public sealed class AccountService(
    MizanDbContext db,
    UserManager<AppUser> users,
    TokenService tokens,
    ILogger<AccountService> logger)
{
    private static readonly string DummyHash =
        new PasswordHasher<AppUser>().HashPassword(new AppUser(), "not-a-real-password-" + Guid.NewGuid());

    public async Task<SignUpResult> SignUpAsync(SignUp request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = email, Email = email };

        var passwordErrors = await PasswordErrorsAsync(user, request.Password);
        if (passwordErrors.Length > 0)
        {
            return new SignUpResult.Invalid(new Dictionary<string, string[]> { ["password"] = passwordErrors });
        }

        var tenant = Tenant.Create(request.CompanyName, request.Country, request.Language);

        // User, company and membership exist together or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                return created.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName))
                    ? new SignUpResult.EmailTaken()
                    : new SignUpResult.Invalid(new Dictionary<string, string[]> { ["email"] = [.. created.Errors.Select(e => e.Description)] });
            }

            db.Tenants.Add(tenant);
            db.Memberships.Add(new TenantMembership(tenant.Id, user.Id, Role.Owner));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            // Two sign-ups with one email at the same moment: the unique index lets only one in.
            return new SignUpResult.EmailTaken();
        }

        return new SignUpResult.Created(tokens.Issue(user.Id, tenant.Id, Role.Owner));
    }

    /// <summary>Null when the email or password is wrong, the account is locked out, or the user has no company.</summary>
    public async Task<AccessToken?> SignInAsync(string email, string password, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            // Hash anyway, so an unknown email takes as long as a wrong password and the timing does not reveal accounts.
            users.PasswordHasher.VerifyHashedPassword(new AppUser(), DummyHash, password);
            logger.LogWarning("Sign-in failed: unknown email");
            return null;
        }

        if (await users.IsLockedOutAsync(user))
        {
            logger.LogWarning("Sign-in refused: user {UserId} is locked out", user.Id);
            return null;
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            logger.LogWarning("Sign-in failed: wrong password for user {UserId}", user.Id);
            if (await users.IsLockedOutAsync(user))
            {
                logger.LogWarning("User {UserId} locked out after repeated failures", user.Id);
            }

            return null;
        }

        await users.ResetAccessFailedCountAsync(user);
        var membership = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(m => m.UserId == user.Id, ct);
        return membership is null ? null : tokens.Issue(user.Id, membership.TenantId, membership.Role);
    }

    private async Task<string[]> PasswordErrorsAsync(AppUser user, string password)
    {
        var errors = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, password);
            errors.AddRange(result.Errors.Select(e => e.Description));
        }

        return [.. errors];
    }
}
