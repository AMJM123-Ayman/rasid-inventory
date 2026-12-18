using Rasid.Infrastructure.Identity;

namespace Rasid.Web.Infrastructure;

public static class InvitationLinks
{
    /// <summary>The accept page, in the company's own language; the person can switch from there.</summary>
    public static string AcceptPath(IssuedInvitation invitation) =>
        $"/{invitation.Language}/invitations/accept?token={Uri.EscapeDataString(invitation.Token)}";
}
