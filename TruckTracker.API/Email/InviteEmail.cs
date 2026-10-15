using System.Net;
using TruckTracker.Core.Email;

namespace TruckTracker.API.Email;

public static class InviteEmail
{
    public static EmailMessage Build(
        string to, string inviteeName, string inviterName, string companyName, string link, DateTime expiresAtUtc)
    {
        var subject = $"{inviterName} invited you to {companyName} on TruckTracker";
        var expires = expiresAtUtc.ToString("MMMM d, yyyy") + " (UTC)";

        var text =
            $"Hi {inviteeName},\n\n" +
            $"{inviterName} invited you to join {companyName} on TruckTracker.\n\n" +
            $"Set your password and sign in:\n{link}\n\n" +
            $"This link expires on {expires}. If you weren't expecting this invitation, you can ignore this email.";

        var html =
            $"<p>Hi {WebUtility.HtmlEncode(inviteeName)},</p>" +
            $"<p>{WebUtility.HtmlEncode(inviterName)} invited you to join <strong>{WebUtility.HtmlEncode(companyName)}</strong> on TruckTracker.</p>" +
            $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Set your password and sign in</a></p>" +
            $"<p>This link expires on {WebUtility.HtmlEncode(expires)}. If you weren't expecting this invitation, you can ignore this email.</p>";

        return new EmailMessage(to, subject, text, html);
    }
}
