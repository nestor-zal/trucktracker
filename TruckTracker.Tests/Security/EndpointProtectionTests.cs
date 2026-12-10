using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TruckTracker.Tests.Infrastructure;

namespace TruckTracker.Tests.Security;

// Catches a forgotten .RequireAuthorization() or an accidental .AllowAnonymous() on any endpoint,
// including endpoints added in the future.
public class EndpointProtectionTests
{
    // the only endpoints anyone may call without a token
    private static readonly string[] ExpectedAnonymous =
    [
        "POST /auth/accept-invite",
        "POST /auth/invite-info",
        "POST /auth/login",
        "POST /auth/logout",
        "POST /auth/refresh",
        "POST /auth/register",
        "POST /auth/resend-verification",
        "POST /auth/verify-email"
    ];

    [Fact]
    public async Task Only_the_auth_endpoints_that_need_it_allow_anonymous_access()
    {
        var anonymous = (await GetEndpointsAsync())
            .Where(IsAnonymous)
            .Select(Describe)
            .Order()
            .ToArray();

        Assert.Equal(ExpectedAnonymous, anonymous);
    }

    [Fact]
    public async Task Every_other_endpoint_returns_401_without_a_token()
    {
        var endpoints = (await GetEndpointsAsync()).Where(e => !IsAnonymous(e)).ToList();
        Assert.NotEmpty(endpoints);

        var client = await TestApi.NewClientAsync();

        foreach (var endpoint in endpoints)
        {
            var method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.First();
            var path = Regex.Replace(endpoint.RoutePattern.RawText!, @"\{[^}]+\}", "1");

            var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

            Assert.True(
                response.StatusCode == HttpStatusCode.Unauthorized,
                $"{method} {path} returned {(int)response.StatusCode} without a token, expected 401");
        }
    }

    private static async Task<List<RouteEndpoint>> GetEndpointsAsync()
    {
        var factory = await ApiHost.GetAsync();

        return factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>() is not null)
            .ToList();
    }

    private static bool IsAnonymous(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;

    private static string Describe(RouteEndpoint endpoint) =>
        $"{endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.First()} {endpoint.RoutePattern.RawText}";
}
