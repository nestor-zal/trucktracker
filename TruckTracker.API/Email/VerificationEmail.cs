using System.Net;
using TruckTracker.Core.Email;

namespace TruckTracker.API.Email;

public static class VerificationEmail
{
    public static EmailMessage Build(string to, string name, string link, TimeSpan lifetime)
    {
        var hours = (int)lifetime.TotalHours;

        var text =
            $"Hi {name},\n\n" +
            "Confirm your email to finish creating your TruckTracker account:\n" +
            $"{link}\n\n" +
            $"This link expires in {hours} hours. If you didn't create an account, you can ignore this email.";

        var html =
            $"<p>Hi {WebUtility.HtmlEncode(name)},</p>" +
            "<p>Confirm your email to finish creating your TruckTracker account.</p>" +
            $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Confirm your email</a></p>" +
            $"<p>This link expires in {hours} hours. If you didn't create an account, you can ignore this email.</p>";

        return new EmailMessage(to, "Confirm your email for TruckTracker", text, html);
    }
}
