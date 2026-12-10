using Microsoft.EntityFrameworkCore;
using TruckTracker.Data;

namespace TruckTracker.API.Locations;

// Deletes old GPS pings once a day. The delivery keeps its arrival summary, so only the detailed trail goes.
// Retention:LocationPingDays sets how long to keep them (default 60); 0 keeps everything.
public class LocationRetentionService(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<LocationRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var days = configuration.GetValue("Retention:LocationPingDays", 60);
        if (days <= 0 || environment.IsEnvironment("Testing"))
            return;

        try
        {
            // give the app a moment to start before the first cleanup
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                await DeleteOldPingsAsync(days, stoppingToken);
                await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // the app is shutting down
        }
    }

    private async Task DeleteOldPingsAsync(int days, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var cutoff = DateTime.UtcNow.AddDays(-days);
            var deleted = await db.LocationPings
                .Where(l => l.RecordedAt < cutoff)
                .ExecuteDeleteAsync(cancellationToken);

            logger.LogInformation("Deleted {Count} location pings older than {Days} days", deleted, days);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // try again tomorrow
            logger.LogError(ex, "Could not delete old location pings");
        }
    }
}
