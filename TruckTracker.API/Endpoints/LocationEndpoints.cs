using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TruckTracker.API.Locations;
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
    private const int MaxTrailPoints = 1500;
    // no truck drives this fast: a bigger implied speed between two pings is a GPS jump
    private const double MaxPlausibleKph = 250;
    private static readonly TimeSpan MaxFuture = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
    private static readonly TimeSpan MaxHistoryRange = TimeSpan.FromDays(7);

    public static void MapLocationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/locations").RequireAuthorization();

        group.MapPost("/", Post).RequireAuthorization(p => p.RequireRole("Driver"));
        group.MapGet("/latest", Latest).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
        group.MapGet("/history", History).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
        group.MapGet("/trail", Trail).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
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

        // positions are only recorded while the driver is carrying a delivery
        var deliveryId = await db.Deliveries
            .Where(d => d.DriverMembershipId == membership.Id &&
                        (d.Status == DeliveryStatus.PickedUp || d.Status == DeliveryStatus.InTransit))
            .OrderByDescending(d => d.Id)
            .Select(d => (int?)d.Id)
            .FirstOrDefaultAsync();
        if (deliveryId is null)
            return Results.Conflict(new { error = "You have no active delivery. Location is only recorded during a delivery." });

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

        // compare each ping with the one before it: drop GPS jumps, and work out the speed when the phone sent none
        var latest = await db.TruckLocations.FirstOrDefaultAsync(l => l.TruckId == truckId);
        (double Lat, double Lon, DateTime At)? previous = latest is null
            ? null
            : (latest.Latitude, latest.Longitude, latest.RecordedAt);

        var accepted = new List<(LocationPingRequest Ping, DateTime At, double? Speed)>();
        var rejected = 0;

        foreach (var (ping, at) in fresh.OrderBy(i => i.At))
        {
            var speed = ping.SpeedKph;

            if (previous is { } prev && at > prev.At)
            {
                var km = Geo.DistanceKm(prev.Lat, prev.Lon, ping.Latitude, ping.Longitude);
                var implied = km / (at - prev.At).TotalHours;

                if (km > 0.2 && implied > MaxPlausibleKph)
                {
                    rejected++;
                    continue;
                }

                speed ??= Math.Round(implied, 1);
            }

            accepted.Add((ping, at, speed));
            if (previous is null || at > previous.Value.At)
                previous = (ping.Latitude, ping.Longitude, at);
        }

        if (accepted.Count == 0)
            return Results.Ok(new { accepted = 0, duplicates = pings.Count - fresh.Count, rejected });

        foreach (var (ping, at, speed) in accepted)
        {
            db.LocationPings.Add(new LocationPing
            {
                TruckId = truckId,
                DriverMembershipId = membership.Id,
                DeliveryId = deliveryId,
                Latitude = ping.Latitude,
                Longitude = ping.Longitude,
                SpeedKph = speed,
                HeadingDeg = ping.HeadingDeg,
                AccuracyM = ping.AccuracyM,
                RecordedAt = at,
                ReceivedAt = now
            });
        }

        // the latest-position row only moves forward, so a late batch can't drag the truck backwards
        var newest = accepted.MaxBy(i => i.At);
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
            latest.SpeedKph = newest.Speed;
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

        return Results.Ok(new { accepted = accepted.Count, duplicates = pings.Count - fresh.Count, rejected });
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

    // the whole route driven so far for one delivery, oldest first. A long delivery has thousands of pings,
    // so they are thinned evenly (the first and the last always stay) to keep the response small.
    private static async Task<IResult> Trail(int deliveryId, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        if (!await db.Deliveries.AnyAsync(d => d.Id == deliveryId && d.CompanyId == companyId))
            return Results.NotFound();

        var points = await db.LocationPings
            .AsNoTracking()
            .Where(l => l.DeliveryId == deliveryId)
            .OrderBy(l => l.RecordedAt)
            .Select(l => new LocationPointResponse(
                l.Latitude, l.Longitude, l.SpeedKph, l.HeadingDeg, l.RecordedAt, l.DeliveryId))
            .ToListAsync();

        if (points.Count > MaxTrailPoints)
        {
            var step = (int)Math.Ceiling(points.Count / (double)MaxTrailPoints);
            var last = points[^1];
            points = points.Where((_, i) => i % step == 0).ToList();
            if (points[^1] != last)
                points.Add(last);
        }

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