using TruckTracker.API.Email;
using TruckTracker.Core.Email;
using TruckTracker.Core.Entities;

namespace TruckTracker.API.Security;

// Creates and sends the "confirm your email" link. Settings: App:BaseUrl (where the web app lives),
// Auth:VerificationResendSeconds (wait between two emails to the same address, default 60) and
// Auth:AutoVerifyEmails (development only: new accounts count as verified, Program.cs refuses it in Production).
public class EmailVerificationService(
    IEmailSender emailSender,
    IConfiguration configuration,
    ILogger<EmailVerificationService> logger)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public bool AutoVerify => configuration.GetValue<bool>("Auth:AutoVerifyEmails");

    public TimeSpan ResendCooldown =>
        TimeSpan.FromSeconds(configuration.GetValue("Auth:VerificationResendSeconds", 60));

    // puts a new token on the user (the caller saves) and returns the raw token for the email.
    // Only the hash is stored, and an older link stops working.
    public string Prepare(User user, DateTime now)
    {
        var token = InviteTokens.Generate();
        user.EmailVerificationTokenHash = InviteTokens.Hash(token);
        user.EmailVerificationExpiresAt = now.Add(Lifetime);
        user.EmailVerificationSentAt = now;
        return token;
    }

    // a failed send is logged, not thrown: the account exists and the user can ask for another email
    public async Task SendAsync(User user, string token)
    {
        try
        {
            var baseUrl = (configuration["App:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
            var link = $"{baseUrl}/verify-email?token={Uri.EscapeDataString(token)}";

            await emailSender.SendAsync(VerificationEmail.Build(user.Email, user.FullName, link, Lifetime));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not send the verification email for user {UserId}", user.Id);
        }
    }
}
