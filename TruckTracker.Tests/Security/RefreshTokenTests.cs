using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TruckTracker.API.Security;
using TruckTracker.Data;
using TruckTracker.Shared.Dtos.Auth;
using TruckTracker.Shared.Dtos.Users;
using TruckTracker.Shared.Enums;
using TruckTracker.Tests.Infrastructure;

namespace TruckTracker.Tests.Security;

public class RefreshTokenTests
{
    [Fact]
    public async Task Sign_in_returns_a_short_access_token_and_a_long_refresh_token()
    {
        var (_, auth) = await RegisterAsync();

        Assert.False(string.IsNullOrWhiteSpace(auth.RefreshToken));
        Assert.True(auth.ExpiresAt < DateTime.UtcNow.AddMinutes(16), "the access token should live about 15 minutes");
        Assert.True(auth.RefreshTokenExpiresAt > DateTime.UtcNow.AddDays(29), "the refresh token should live about 30 days");
    }

    [Fact]
    public async Task Refresh_returns_a_new_working_pair()
    {
        var (client, auth) = await RegisterAsync();

        var response = await Refresh(client, auth.RefreshToken);
        await response.ShouldBe(HttpStatusCode.OK);
        var renewed = await response.ReadAsync<AuthResponse>();

        Assert.NotEqual(auth.RefreshToken, renewed.RefreshToken);
        Assert.Equal(auth.UserId, renewed.UserId);
        Assert.Equal(auth.CompanyId, renewed.CompanyId);

        await (await Me(client, renewed.Token)).ShouldBe(HttpStatusCode.OK);
        await (await Refresh(client, renewed.RefreshToken)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Using_a_refresh_token_twice_is_refused_and_ends_the_whole_sign_in()
    {
        var (client, auth) = await RegisterAsync();

        var first = await Refresh(client, auth.RefreshToken);
        await first.ShouldBe(HttpStatusCode.OK);
        var renewed = await first.ReadAsync<AuthResponse>();

        // the old token is used again, as if someone had copied it
        await (await Refresh(client, auth.RefreshToken)).ShouldBe(HttpStatusCode.Unauthorized);

        // so the new token from that sign-in is dead too
        await (await Refresh(client, renewed.RefreshToken)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token()
    {
        var (client, auth) = await RegisterAsync();

        await (await client.PostJsonAsync("/auth/logout", new RefreshTokenRequest(auth.RefreshToken)))
            .ShouldBe(HttpStatusCode.NoContent);

        await (await Refresh(client, auth.RefreshToken)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_with_an_unknown_token_still_returns_204()
    {
        var client = await TestApi.NewClientAsync();

        await (await client.PostJsonAsync("/auth/logout", new RefreshTokenRequest("not-a-real-token")))
            .ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task An_expired_refresh_token_is_refused()
    {
        var (client, auth) = await RegisterAsync();

        var factory = await ApiHost.GetAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hash = InviteTokens.Hash(auth.RefreshToken);
            var yesterday = DateTime.UtcNow.AddDays(-1);

            await db.RefreshTokens
                .Where(t => t.TokenHash == hash)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, yesterday));
        }

        await (await Refresh(client, auth.RefreshToken)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_unknown_refresh_token_is_refused()
    {
        var client = await TestApi.NewClientAsync();

        await (await Refresh(client, "not-a-real-token")).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_missing_refresh_token_is_a_bad_request()
    {
        var client = await TestApi.NewClientAsync();

        await (await Refresh(client, "")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_removed_user_can_no_longer_refresh()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var driver = await TestApi.InviteAsync(owner, UserRole.Driver);

        var response = await Refresh(driver.Client, driver.RefreshToken);
        await response.ShouldBe(HttpStatusCode.OK);
        var renewed = await response.ReadAsync<AuthResponse>();

        // a driver who has signed in is deactivated, not deleted, and their refresh tokens are revoked
        await (await owner.Client.DeleteAsync($"/users/{driver.MembershipId}")).ShouldBe(HttpStatusCode.NoContent);

        await (await Refresh(driver.Client, renewed.RefreshToken)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_changed_role_shows_up_after_the_next_refresh()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var driver = await TestApi.InviteAsync(owner, UserRole.Driver);

        await (await owner.Client.PutJsonAsync($"/users/{driver.MembershipId}/role", new UpdateUserRoleRequest(UserRole.Dispatcher)))
            .ShouldBe(HttpStatusCode.OK);

        var response = await Refresh(driver.Client, driver.RefreshToken);
        await response.ShouldBe(HttpStatusCode.OK);
        var renewed = await response.ReadAsync<AuthResponse>();

        Assert.Equal(UserRole.Dispatcher, renewed.Role);

        var me = await (await Me(driver.Client, renewed.Token)).Content.ReadAsStringAsync();
        Assert.Equal("Dispatcher", JsonDocument.Parse(me).RootElement.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Switch_company_revokes_the_refresh_token_it_is_given_and_issues_a_new_one()
    {
        var owner = await TestApi.RegisterCompanyAsync();

        var response = await owner.Client.PostJsonAsync(
            "/auth/switch-company", new SwitchCompanyRequest(owner.CompanyId, owner.RefreshToken));
        await response.ShouldBe(HttpStatusCode.OK);
        var switched = await response.ReadAsync<AuthResponse>();

        await (await Refresh(owner.Client, owner.RefreshToken)).ShouldBe(HttpStatusCode.Unauthorized);
        await (await Refresh(owner.Client, switched.RefreshToken)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cookie_mode_sets_an_httponly_strict_cookie_and_keeps_the_token_out_of_the_body()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"cookie-{TestApi.Unique()}@example.com";

        await RegisterAndConfirmAsync(client, email);

        var response = await CookieMode(client, "/auth/login", new LoginRequest(email, TestApi.Password));
        await response.ShouldBe(HttpStatusCode.OK);

        var setCookie = string.Join("; ", response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("tt_refresh=", setCookie);
        Assert.Contains("httponly", setCookie);
        Assert.Contains("samesite=strict", setCookie);

        var auth = await response.ReadAsync<AuthResponse>();
        Assert.Equal(string.Empty, auth.RefreshToken);
        Assert.False(string.IsNullOrEmpty(auth.Token));
    }

    [Fact]
    public async Task Refresh_works_from_the_cookie_alone_and_rotates_it()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"cookie-{TestApi.Unique()}@example.com";
        await RegisterAndConfirmAsync(client, email);
        await (await CookieMode(client, "/auth/login", new LoginRequest(email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.OK);

        // no token in the body: the cookie jar of the client sends the cookie
        var first = await CookieMode(client, "/auth/refresh", new RefreshTokenRequest());
        await first.ShouldBe(HttpStatusCode.OK);
        Assert.Contains("tt_refresh=", string.Join("; ", first.Headers.GetValues("Set-Cookie")));
        Assert.Equal(string.Empty, (await first.ReadAsync<AuthResponse>()).RefreshToken);

        // the rotated cookie works again
        await (await CookieMode(client, "/auth/refresh", new RefreshTokenRequest())).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Logout_in_cookie_mode_revokes_the_token_and_clears_the_cookie()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"cookie-{TestApi.Unique()}@example.com";
        await RegisterAndConfirmAsync(client, email);
        await (await CookieMode(client, "/auth/login", new LoginRequest(email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.OK);

        await (await CookieMode(client, "/auth/logout", new RefreshTokenRequest())).ShouldBe(HttpStatusCode.NoContent);

        // the cookie is gone, so there is no token at all
        await (await CookieMode(client, "/auth/refresh", new RefreshTokenRequest())).ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task RegisterAndConfirmAsync(HttpClient client, string email)
    {
        await (await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password)))
            .ShouldBe(HttpStatusCode.Accepted);
        await TestApi.ConfirmEmailAsync(client, email);
    }

    private static Task<HttpResponseMessage> CookieMode<T>(HttpClient client, string url, T body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: Json.Options) };
        request.Headers.Add("X-Auth-Mode", "cookie");
        return client.SendAsync(request);
    }

    private static async Task<(HttpClient Client, AuthResponse Auth)> RegisterAsync()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"refresh-{TestApi.Unique()}@example.com";

        await RegisterAndConfirmAsync(client, email);

        var response = await client.PostJsonAsync("/auth/login", new LoginRequest(email, TestApi.Password));
        await response.ShouldBe(HttpStatusCode.OK);

        return (client, await response.ReadAsync<AuthResponse>());
    }

    private static Task<HttpResponseMessage> Refresh(HttpClient client, string refreshToken) =>
        client.PostJsonAsync("/auth/refresh", new RefreshTokenRequest(refreshToken));

    // /auth/me with a specific access token, whatever the client sends by default
    private static Task<HttpResponseMessage> Me(HttpClient client, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client.SendAsync(request);
    }
}
