using System.Runtime.CompilerServices;

namespace TruckTracker.Tests.Infrastructure;

internal static class TestEnvironment
{
    // Runs once when the test assembly loads, before the API host is created.
    // The tests never read appsettings.Development.json: they have their own database and keys.
    //
    // To use another database, set TRUCKTRACKER_TEST_CONNECTION. Its database name must end with "_test",
    // because the tests drop and recreate it on every run.
    [ModuleInitializer]
    internal static void Configure()
    {
        var connection = Environment.GetEnvironmentVariable("TRUCKTRACKER_TEST_CONNECTION")
            ?? $"Host=localhost;Database=trucktracker_test;Username={Environment.UserName};Password=";

        Set("ConnectionStrings__DefaultConnection", connection);
        Set("Jwt__Key", "TruckTracker-integration-tests-only-signing-key-0123456789");
        Set("Jwt__Issuer", "TruckTracker.Tests");
        Set("Jwt__Audience", "TruckTracker.Tests.Users");
        // the default lifetimes apply: 15 minutes for access tokens, 30 days for refresh tokens.
        // No grace window, so using a refresh token twice is always treated as reuse.
        Set("Jwt__RefreshReuseGraceSeconds", "0");

        // the test client talks plain http, and a Secure cookie would never be sent back
        Set("Auth__SecureRefreshCookie", "false");

        // no wait between two confirmation emails to the same address
        Set("Auth__VerificationResendSeconds", "0");

        // all tests share one IP address, so the per-IP limit is switched off. The per-email login limit
        // stays at its default (10 attempts), and AuthHardeningTests checks it.
        Set("RateLimiting__AuthRequestsPerMinute", "100000");
        Set("RateLimiting__RefreshRequestsPerMinute", "100000");
    }

    private static void Set(string name, string value) => Environment.SetEnvironmentVariable(name, value);
}
