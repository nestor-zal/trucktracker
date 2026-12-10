using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TruckTracker.Data;
using TruckTracker.Shared.Dtos.Auth;
using TruckTracker.Shared.Enums;
using TruckTracker.Tests.Infrastructure;

namespace TruckTracker.Tests.Security;

// Sign-up sends a "confirm your email" link, and nobody signs in before using it.
public class EmailVerificationTests
{
    private static readonly CapturingEmailSender Mail = CapturingEmailSender.Instance;

    [Fact]
    public async Task Register_does_not_sign_in_and_sends_a_confirmation_link()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"verify-{TestApi.Unique()}@example.com";

        var response = await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password));

        await response.ShouldBe(HttpStatusCode.Accepted);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("token", body, StringComparison.OrdinalIgnoreCase);
        Assert.Single(Mail.SentTo(email));
    }

    [Fact]
    public async Task Login_is_refused_until_the_email_is_confirmed()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"verify-{TestApi.Unique()}@example.com";
        await (await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.Accepted);

        var response = await client.PostJsonAsync("/auth/login", new LoginRequest(email, TestApi.Password));

        await response.ShouldBe(HttpStatusCode.Forbidden);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json.Options);
        Assert.Equal("email_not_verified", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_wrong_password_still_gets_401_so_nobody_can_probe_which_emails_are_unverified()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"verify-{TestApi.Unique()}@example.com";
        await (await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.Accepted);

        var response = await client.PostJsonAsync("/auth/login", new LoginRequest(email, "not-the-password-1"));

        await response.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_link_confirms_the_email_and_login_then_works()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"verify-{TestApi.Unique()}@example.com";
        await (await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.Accepted);

        var token = CapturingEmailSender.TokenIn(Mail.SentTo(email).Single());
        await (await client.PostJsonAsync("/auth/verify-email", new VerifyEmailRequest(token))).ShouldBe(HttpStatusCode.NoContent);

        await (await client.PostJsonAsync("/auth/login", new LoginRequest(email, TestApi.Password))).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_link_works_only_once()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"verify-{TestApi.Unique()}@example.com";
        await (await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.Accepted);
        var token = CapturingEmailSender.TokenIn(Mail.SentTo(email).Single());

        await (await client.PostJsonAsync("/auth/verify-email", new VerifyEmailRequest(token))).ShouldBe(HttpStatusCode.NoContent);
        await (await client.PostJsonAsync("/auth/verify-email", new VerifyEmailRequest(token))).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_unknown_token_is_rejected()
    {
        var client = await TestApi.NewClientAsync();

        var response = await client.PostJsonAsync("/auth/verify-email", new VerifyEmailRequest("not-a-real-token"));

        await response.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_expired_link_is_rejected()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"verify-{TestApi.Unique()}@example.com";
        await (await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.Accepted);
        var token = CapturingEmailSender.TokenIn(Mail.SentTo(email).Single());

        var factory = await ApiHost.GetAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = db.Users.Single(u => u.Email == email);
            user.EmailVerificationExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        await (await client.PostJsonAsync("/auth/verify-email", new VerifyEmailRequest(token))).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Resend_sends_a_new_link_and_the_old_one_stops_working()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"verify-{TestApi.Unique()}@example.com";
        await (await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.Accepted);
        var oldToken = CapturingEmailSender.TokenIn(Mail.SentTo(email).Single());

        await (await client.PostJsonAsync("/auth/resend-verification", new ResendVerificationRequest(email)))
            .ShouldBe(HttpStatusCode.Accepted);

        var sent = Mail.SentTo(email);
        Assert.Equal(2, sent.Count);
        var newToken = CapturingEmailSender.TokenIn(sent.Last());
        Assert.NotEqual(oldToken, newToken);

        await (await client.PostJsonAsync("/auth/verify-email", new VerifyEmailRequest(oldToken))).ShouldBe(HttpStatusCode.BadRequest);
        await (await client.PostJsonAsync("/auth/verify-email", new VerifyEmailRequest(newToken))).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Resend_for_an_unknown_email_looks_the_same_and_sends_nothing()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"nobody-{TestApi.Unique()}@example.com";

        var response = await client.PostJsonAsync("/auth/resend-verification", new ResendVerificationRequest(email));

        await response.ShouldBe(HttpStatusCode.Accepted);
        Assert.Empty(Mail.SentTo(email));
    }

    [Fact]
    public async Task Resend_for_a_confirmed_email_sends_nothing()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var before = Mail.SentTo(owner.Email).Count;

        var client = await TestApi.NewClientAsync();
        await (await client.PostJsonAsync("/auth/resend-verification", new ResendVerificationRequest(owner.Email)))
            .ShouldBe(HttpStatusCode.Accepted);

        Assert.Equal(before, Mail.SentTo(owner.Email).Count);
    }

    [Fact]
    public async Task Accepting_an_invite_confirms_the_email()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var invite = await TestApi.InviteRawAsync(owner, UserRole.Dispatcher);
        var client = await TestApi.NewClientAsync();

        await (await client.PostJsonAsync("/auth/accept-invite", new AcceptInviteRequest(invite.InviteToken, TestApi.Password)))
            .ShouldBe(HttpStatusCode.OK);

        await (await client.PostJsonAsync("/auth/login", new LoginRequest(invite.Email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.OK);
    }
}
