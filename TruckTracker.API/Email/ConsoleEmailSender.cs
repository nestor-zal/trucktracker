using TruckTracker.Core.Email;

namespace TruckTracker.API.Email;

// Development and tests: prints the email to the log instead of sending it.
// Program.cs refuses to start in Production with this sender, because the log would contain invite links.
public class ConsoleEmailSender(ILogger<ConsoleEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Email (not sent) to {To}\nSubject: {Subject}\n{Body}",
            message.To, message.Subject, message.TextBody);
        return Task.CompletedTask;
    }
}
