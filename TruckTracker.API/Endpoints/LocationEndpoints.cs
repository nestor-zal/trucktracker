using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TruckTracker.API.Security;
using TruckTracker.Core.Entities;
using TruckTracker.Data;
using TruckTracker.Shared.Dtos.Locations;
using TruckTracker.Shared.Enums;

namespace TruckTracker.API.Endpoints;

public static class LocationEndpoints
{
    private const int MaxBatch = 100;
    private const int MaxHistoryRows = 1000;
    private static readonly TimeSpan MaxFuture = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    private static readonly TimeSpan MaxHistoryRange = TimeSpan.FromDays(7);

    public static void MapLocationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/locations").RequireAuthorization();

        group.MapPost("/", Post).RequireAuthorization(p => p.RequireRole("Driver"));
        group.MapGet("/latest", Latest).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
        group.MapGet("/history", History).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
    }

    private static async Task<IResult> Post(LocationBatchRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var pings = request.Pings;
        // the null check matters at runtime: JSON can leave these null even though the types say otherwise
        if (pings is null || pings.Count == 0 || pings.Count > MaxBatch || pings.Any(p => p is null))
            return Results.BadRequest(new { error = $"Send between 1 and {MaxBatch} pings." });

        var now = DateTime.UtcNow;

        foreach (var p in pings)
        {
            var error = Validate(p, now);
            if (error is not null)
                return Results.BadRequest(new { error });
        }

        var companyId = principal.GetCompanyId();
        var userId = principal.GetUserId();

        // checked in the database on every upload, so a deactivated driver is rejected immediately
        var membership = await db.Memberships
            .AsNoTracking()
            .FirstOrDefaultAsync(m =>
                m.UserId == userId && m.CompanyId == companyId && m.IsActive && m.Role == UserRole.Driver);
        if (membership is null)
            return Results.Forbid();

        var activeTruckId = await db.TruckAssignments
            .Where(a => a.MembershipId == membership.Id && a.EndedAt == null)
            .Select(a => (int?)a.TruckId)
            .FirstOrDefaultAsync();
        if (activeTruckId is null)
            return Results.Conflict(new { error = "You have no active truck assignment." });
        var truckId = activeTruckId.Value;

        // two pings with the same timestamp count once
        var items = pings
            .Select(p => (Ping: p, At: Normalize(p.RecordedAt)))
            .GroupBy(x => x.At)
            .Select(g => g.First())
            .ToList();

        // skip pings we already have, so the app can safely resend a batch
        var times = items.Select(i => i.At).ToList();
        var known = (await db.LocationPings
                .Where(l => l.TruckId == truckId && times.Contains(l.RecordedAt))
                .Select(l => l.RecordedAt)
                .ToListAsync())
            .ToHashSet();

        var fresh = items.Where(i => !known.Contains(i.At)).ToList();
        if (fresh.Count == 0)
            return Results.Ok(new { accepted = 0, duplicates = pings.Count });

        // attach the delivery the driver is currently carrying, if any
        var deliveryId = await db.Deliveries
            .Where(d => d.DriverMembershipId == membership.Id &&
                        (d.Status == DeliveryStatus.PickedUp || d.Status == DeliveryStatus.InTransit))
            .OrderByDescending(d => d.Id)
            .Select(d => (int?)d.Id)
            .FirstOrDefaultAsync();

        foreach (var (ping, at) in fresh)
        {
            db.LocationPings.Add(new LocationPing
            {
                TruckId = truckId,
                DriverMembershipId = membership.Id,
                DeliveryId = deliveryId,
                Latitude = ping.Latitude,
                Longitude = ping.Longitude,
                SpeedKph = ping.SpeedKph,
                HeadingDeg = ping.HeadingDeg,
                AccuracyM = ping.AccuracyM,
                RecordedAt = at,
                ReceivedAt = now
            });
        }

        // the latest-position row only moves forward, so a late batch can't drag the truck backwards
        var newest = fresh.MaxBy(i => i.At);
        var latest = await db.TruckLocations.FirstOrDefaultAsync(l => l.TruckId == truckId);
        if (latest is null)
        {
            latest = new TruckLocation { TruckId = truckId };
            db.TruckLocations.Add(latest);
        }

        if (latest.RecordedAt < newest.At)
        {
            latest.DriverMembershipId = membership.Id;
            latest.DeliveryId = deliveryId;
            latest.Latitude = newest.Ping.Latitude;
            latest.Longitude = newest.Ping.Longitude;
            latest.SpeedKph = newest.Ping.SpeedKph;
            latest.HeadingDeg = newest.Ping.HeadingDeg;
            latest.AccuracyM = newest.Ping.AccuracyM;
            latest.RecordedAt = newest.At;
            latest.UpdatedAt = now;
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // two uploads for the same truck at the same moment: the unique index caught it
            return Results.Conflict(new { error = "Another upload was in progress. Try again." });
        }

        return Results.Ok(new { accepted = fresh.Count, duplicates = pings.Count - fresh.Count });
    }

    private static async Task<IResult> Latest(ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var items = await db.TruckLocations
            .AsNoTracking()
            .Where(l => l.Truck.CompanyId == companyId)
            .OrderBy(l => l.Truck.PlateNumber)
            .Select(l => new TruckLocationResponse(
                l.TruckId,
                l.Truck.PlateNumber,
                l.Latitude,
                l.Longitude,
                l.SpeedKph,
                l.HeadingDeg,
                l.AccuracyM,
                l.RecordedAt,
                l.DriverMembershipId,
                l.DriverMembership.User.FullName,
                l.DeliveryId,
                l.Delivery == null ? null : l.Delivery.Reference,
                l.Delivery == null ? (DeliveryStatus?)null : l.Delivery.Status))
            .ToListAsync();

        return Results.Ok(items);
    }

    private static async Task<IResult> History(
        int truckId, DateTime? from, DateTime? to, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        if (!await db.Trucks.AnyAsync(t => t.Id == truckId && t.CompanyId == companyId))
            return Results.NotFound();

        var toUtc = to is null ? DateTime.UtcNow : Normalize(to.Value);
        var fromUtc = from is null ? toUtc.AddHours(-24) : Normalize(from.Value);

        if (fromUtc > toUtc)
            return Results.BadRequest(new { error = "'from' must be before 'to'." });

        if (toUtc - fromUtc > MaxHistoryRange)
            return Results.BadRequest(new { error = "The range can be at most 7 days." });

        var points = await db.LocationPings
            .AsNoTracking()
            .Where(l => l.TruckId == truckId && l.RecordedAt >= fromUtc && l.RecordedAt <= toUtc)
            .OrderBy(l => l.RecordedAt)
            .Take(MaxHistoryRows)
            .Select(l => new LocationPointResponse(
                l.Latitude, l.Longitude, l.SpeedKph, l.HeadingDeg, l.RecordedAt, l.DeliveryId))
            .ToListAsync();

        return Results.Ok(points);
    }

    private static string? Validate(LocationPingRequest p, DateTime now)
    {
        if (!double.IsFinite(p.Latitude) || p.Latitude is < -90 or > 90)
            return "Latitude must be between -90 and 90.";

        if (!double.IsFinite(p.Longitude) || p.Longitude is < -180 or > 180)
            return "Longitude must be between -180 and 180.";

        if (OutOfRange(p.SpeedKph, 0, 300))
            return "Speed must be between 0 and 300 km/h.";

        if (OutOfRange(p.HeadingDeg, 0, 360))
            return "Heading must be between 0 and 360 degrees.";

        if (OutOfRange(p.AccuracyM, 0, 100_000))
            return "Accuracy must be zero or more metres.";

        var at = Normalize(p.RecordedAt);
        if (at > now + MaxFuture)
            return "A ping can't be recorded in the future.";

        if (at < now - MaxAge)
            return "A ping can be at most 24 hours old.";

        return null;
    }

    private static bool OutOfRange(double? value, double min, double max) =>
        value is not null && (!double.IsFinite(value.Value) || value < min || value > max);

    // UTC, cut to milliseconds so the same ping always matches itself when it is resent
    private static DateTime Normalize(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();

        return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
    }
}