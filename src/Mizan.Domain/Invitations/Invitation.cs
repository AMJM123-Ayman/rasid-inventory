using Mizan.Domain.Tenancy;

namespace Mizan.Domain.Invitations;

public sealed class Invitation : ITenantOwned
{
    public const int EmailMaxLength = 256;
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private Invitation()
    {
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Email { get; private set; } = "";
    public Role Role { get; private set; }
    public string TokenHash { get; private set; } = "";
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? AcceptedAtUtc { get; private set; }

    public static Invitation Create(string email, Role role, string tokenHash, DateTimeOffset now)
    {
        if (role is Role.Owner)
        {
            // Ownership is handed over, not invited: an invitation link could otherwise make a stranger an owner.
            throw new ArgumentException("The Owner role cannot be given by invitation.", nameof(role));
        }

        return new Invitation
        {
            Id = Guid.CreateVersion7(),
            Email = Text.Required(email, EmailMaxLength, nameof(email)),
            Role = role,
            TokenHash = tokenHash,
            ExpiresAtUtc = now + Lifetime,
        };
    }

    public bool CanBeAccepted(DateTimeOffset now) => AcceptedAtUtc is null && now < ExpiresAtUtc;

    public void Accept(DateTimeOffset now)
    {
        if (!CanBeAccepted(now))
        {
            throw new InvalidOperationException("This invitation was used or has expired.");
        }

        AcceptedAtUtc = now;
    }
}
