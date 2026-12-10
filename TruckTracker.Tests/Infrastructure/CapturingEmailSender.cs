using System.Text.RegularExpressions;
using TruckTracker.Core.Email;

namespace TruckTracker.Tests.Infrastructure;

// Replaces the real email sender in tests and keeps every message, so a test can read the link from it.
public sealed class CapturingEmailSender : IEmailSender
{
    public static readonly CapturingEmailSender Instance = new();

    private readonly List<EmailMessage> _sent = [];

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        lock (_sent)
            _sent.Add(message);
        return Task.CompletedTask;
    }

    // everything sent to this address, oldest first
    public List<EmailMessage> SentTo(string email)
    {
        lock (_sent)
            return _sent.Where(m => string.Equals(m.To, email, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    // the token in the link of an email: https://.../verify-email?token=XYZ
    public static string TokenIn(EmailMessage message)
    {
        var match = Regex.Match(message.TextBody, @"token=([^\s&]+)");
        Assert.True(match.Success, "The email has no link with a token.");
        return Uri.UnescapeDataString(match.Groups[1].Value);
    }
}
