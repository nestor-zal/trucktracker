using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TruckTracker.Core.Email;
using TruckTracker.Data;

namespace TruckTracker.Tests.Infrastructure;

// One API host for the whole test run, running the real app against a real PostgreSQL database.
// The database is dropped and rebuilt from the migrations once, when the first test asks for the host.
// Tests create their own companies and users with unique names, so they don't need a reset between them.
public static class ApiHost
{
    private static readonly Lazy<Task<WebApplicationFactory<Program>>> Instance = new(Start);

    public static Task<WebApplicationFactory<Program>> GetAsync() => Instance.Value;

    private static async Task<WebApplicationFactory<Program>> Start()
    {
        var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                // emails stay in memory, so a test can read the links in them
                builder.ConfigureTestServices(services =>
                    services.AddSingleton<IEmailSender>(CapturingEmailSender.Instance));
            });

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var database = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).Database;
        if (database is null || !database.EndsWith("_test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Refusing to reset the database '{database}': the test database name must end with '_test'.");

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        return factory;
    }
}
