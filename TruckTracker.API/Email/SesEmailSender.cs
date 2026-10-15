using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using TruckTracker.Core.Email;

namespace TruckTracker.API.Email;

// Sends through Amazon SES. Credentials and region come from the standard AWS environment variables
// (AWS_ACCESS_KEY_ID, AWS_SECRET_ACCESS_KEY, AWS_REGION), never from appsettings or the repo.
// Settings: Email:From (required, on the verified SES domain), Email:ReplyTo, Email:ConfigurationSet.
public sealed class SesEmailSender : IEmailSender, IDisposable
{
    private readonly AmazonSimpleEmailServiceV2Client _client = new();
    private readonly string _from;
    private readonly string? _replyTo;
    private readonly string? _configurationSet;

    public SesEmailSender(IConfiguration configuration)
    {
        _from = configuration["Email:From"]
            ?? throw new InvalidOperationException("Email:From is not configured.");
        _replyTo = configuration["Email:ReplyTo"];
        _configurationSet = configuration["Email:ConfigurationSet"];
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var body = new Body { Text = new Content { Data = message.TextBody, Charset = "UTF-8" } };
        if (message.HtmlBody is not null)
            body.Html = new Content { Data = message.HtmlBody, Charset = "UTF-8" };

        var request = new SendEmailRequest
        {
            FromEmailAddress = _from,
            Destination = new Destination { ToAddresses = [message.To] },
            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content { Data = message.Subject, Charset = "UTF-8" },
                    Body = body
                }
            }
        };

        if (!string.IsNullOrWhiteSpace(_replyTo))
            request.ReplyToAddresses = [_replyTo];
        if (!string.IsNullOrWhiteSpace(_configurationSet))
            request.ConfigurationSetName = _configurationSet;

        await _client.SendEmailAsync(request, cancellationToken);
    }

    public void Dispose() => _client.Dispose();
}
