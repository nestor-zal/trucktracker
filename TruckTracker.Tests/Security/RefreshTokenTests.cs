using System.Net;
using System.Net.Http.Headers;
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

    private static async Task<(HttpClient Client, AuthResponse Auth)> RegisterAsync()
    {
        var client = await TestApi.NewClientAsync();
        var email = $"refresh-{TestApi.Unique()}@example.com";

        var response = await client.PostJsonAsync("/auth/register", new RegisterRequest("Co", "Name", email, TestApi.Password));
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
