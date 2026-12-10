using System.Net;
using System.Text;
using TruckTracker.Shared.Dtos.Auth;
using TruckTracker.Shared.Enums;
using TruckTracker.Tests.Infrastructure;

namespace TruckTracker.Tests.Security;

// The step 1 hardening: input limits, strict enums, passwords and login rate limiting.
public class AuthHardeningTests
{
    [Fact]
    public async Task Register_rejects_an_email_over_254_characters()
    {
        var client = await TestApi.NewClientAsync();
        var email = new string('a', 250) + "@example.com";

        var response = await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password));

        await response.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_rejects_a_password_over_128_characters()
    {
        var client = await TestApi.NewClientAsync();

        var response = await client.PostJsonAsync(
            "/auth/register",
            new RegisterRequest("Co", "Name", $"long-{TestApi.Unique()}@example.com", new string('a', 129)));

        await response.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_rejects_a_password_under_8_characters()
    {
        var client = await TestApi.NewClientAsync();

        var response = await client.PostJsonAsync(
            "/auth/register",
            new RegisterRequest("Co", "Name", $"short-{TestApi.Unique()}@example.com", "short"));

        await response.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_long_password_counts_in_full_not_just_the_first_72_bytes()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"passphrase-{TestApi.Unique()}@example.com";
        var password = new string('a', 100);

        await (await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, password)))
            .ShouldBe(HttpStatusCode.Accepted);
        await TestApi.ConfirmEmailAsync(client, email);

        // only the last character differs, plain BCrypt would accept this
        var wrong = new string('a', 99) + "b";
        await (await client.PostJsonAsync("/auth/login", new LoginRequest(email, wrong))).ShouldBe(HttpStatusCode.Unauthorized);

        await (await client.PostJsonAsync("/auth/login", new LoginRequest(email, password))).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Login_with_an_unknown_email_returns_401()
    {
        var client = await TestApi.NewClientAsync();

        var response = await client.PostJsonAsync("/auth/login", new LoginRequest($"nobody-{TestApi.Unique()}@example.com", TestApi.Password));

        await response.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_pending_invite_cannot_log_in()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var invite = await TestApi.InviteRawAsync(owner, UserRole.Driver);
        var client = await TestApi.NewClientAsync();

        var response = await client.PostJsonAsync("/auth/login", new LoginRequest(invite.Email, TestApi.Password));

        await response.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_invite_can_only_be_accepted_once()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var invite = await TestApi.InviteRawAsync(owner, UserRole.Driver);
        var client = await TestApi.NewClientAsync();
        var accept = new AcceptInviteRequest(invite.InviteToken, TestApi.Password);

        await (await client.PostJsonAsync("/auth/accept-invite", accept)).ShouldBe(HttpStatusCode.OK);
        await (await client.PostJsonAsync("/auth/accept-invite", accept)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_is_rate_limited_per_email_after_10_attempts()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"hammered-{TestApi.Unique()}@example.com";

        var codes = new List<int>();
        for (var i = 0; i < 11; i++)
        {
            var response = await client.PostJsonAsync("/auth/login", new LoginRequest(email, "wrong-password-123"));
            codes.Add((int)response.StatusCode);
        }

        Assert.Equal(Enumerable.Repeat(401, 10).Append(429), codes);
    }

    [Theory]
    [InlineData("{\"plateNumber\":\"NUM1\",\"status\":99}")]
    [InlineData("{\"plateNumber\":\"NUM2\",\"status\":\"Bogus\"}")]
    public async Task A_truck_with_a_number_or_unknown_name_as_status_is_rejected(string json)
    {
        var owner = await TestApi.RegisterCompanyAsync();

        var response = await owner.Client.PostAsync("/trucks", new StringContent(json, Encoding.UTF8, "application/json"));

        await response.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_truck_plate_over_20_characters_is_rejected()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var json = $"{{\"plateNumber\":\"{new string('X', 21)}\"}}";

        var response = await owner.Client.PostAsync("/trucks", new StringContent(json, Encoding.UTF8, "application/json"));

        await response.ShouldBe(HttpStatusCode.BadRequest);
    }
}
