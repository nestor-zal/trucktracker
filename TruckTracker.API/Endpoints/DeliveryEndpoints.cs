using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TruckTracker.API.Locations;
using TruckTracker.API.Security;
using TruckTracker.Core.Entities;
using TruckTracker.Data;
using TruckTracker.Shared.Dtos.Deliveries;
using TruckTracker.Shared.Enums;

namespace TruckTracker.API.Endpoints;

public static class DeliveryEndpoints
{
    // Pending -> Assigned happens only through /assign
    private static readonly Dictionary<DeliveryStatus, DeliveryStatus[]> Transitions = new()
    {
        [DeliveryStatus.Pending] = [DeliveryStatus.Cancelled],
        [DeliveryStatus.Assigned] = [DeliveryStatus.PickedUp, DeliveryStatus.Cancelled],
        [DeliveryStatus.PickedUp] = [DeliveryStatus.InTransit, DeliveryStatus.Delivered, DeliveryStatus.Failed, DeliveryStatus.Cancelled],
        [DeliveryStatus.InTransit] = [DeliveryStatus.Delivered, DeliveryStatus.Failed, DeliveryStatus.Cancelled],
        [DeliveryStatus.Delivered] = [],
        [DeliveryStatus.Failed] = [],
        [DeliveryStatus.Cancelled] = []
    };

    // what a driver is allowed to set on their own deliveries
    private static readonly DeliveryStatus[] DriverStatuses =
        [DeliveryStatus.PickedUp, DeliveryStatus.InTransit, DeliveryStatus.Delivered, DeliveryStatus.Failed];

    public static void MapDeliveryEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/deliveries").RequireAuthorization();

        group.MapGet("/", List);
        group.MapGet("/{id:int}", Get);
        group.MapPost("/", Create).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
        group.MapPut("/{id:int}", Update).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
        group.MapPost("/{id:int}/assign", Assign).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
        group.MapPost("/{id:int}/status", ChangeStatus);
    }

    // company deliveries for Admin/Dispatcher, only the driver's own for a Driver
    private static IQueryable<Delivery> Visible(AppDbContext db, ClaimsPrincipal principal)
    {
        var companyId = principal.GetCompanyId();

        var query = db.Deliveries
            .Include(d => d.Truck)
            .Include(d => d.DriverMembership).ThenInclude(m => m!.User)
            .Where(d => d.CompanyId == companyId);

        if (principal.IsInRole("Driver"))
        {
            var userId = principal.GetUserId();
            query = query.Where(d => d.DriverMembership != null && d.DriverMembership.UserId == userId);
        }

        return query;
    }

    private static async Task<IResult> List(DeliveryStatus? status, ClaimsPrincipal principal, AppDbContext db)
    {
        var query = Visible(db, principal).AsNoTracking();

        if (status is not null)
            query = query.Where(d => d.Status == status);

        var items = await query.OrderByDescending(d => d.Id).ToListAsync();

        return Results.Ok(items.Select(ToResponse));
    }

    private static async Task<IResult> Get(int id, ClaimsPrincipal principal, AppDbContext db)
    {
        var delivery = await Visible(db, principal).AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);

        return delivery is null ? Results.NotFound() : Results.Ok(ToResponse(delivery));
    }

    private static async Task<IResult> Create(DeliveryRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var error = Validate(request);
        if (error is not null)
            return Results.BadRequest(new { error });

        var delivery = new Delivery
        {
            CompanyId = principal.GetCompanyId(),
            Status = DeliveryStatus.Pending
        };
        Apply(delivery, request);

        db.Deliveries.Add(delivery);
        await db.SaveChangesAsync();

        return Results.Created($"/deliveries/{delivery.Id}", ToResponse(delivery));
    }

    private static async Task<IResult> Update(int id, DeliveryRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var error = Validate(request);
        if (error is not null)
            return Results.BadRequest(new { error });

        var delivery = await Visible(db, principal).FirstOrDefaultAsync(d => d.Id == id);
        if (delivery is null)
            return Results.NotFound();
        
        if (delivery.Status is DeliveryStatus.Delivered or DeliveryStatus.Failed or DeliveryStatus.Cancelled)
            return Results.Conflict(new { error = "A finished delivery can't be edited." });

        Apply(delivery, request);
        await db.SaveChangesAsync();

        return Results.Ok(ToResponse(delivery));
    }

    private static async Task<IResult> Assign(int id, AssignDeliveryRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var delivery = await Visible(db, principal).FirstOrDefaultAsync(d => d.Id == id);
        if (delivery is null)
            return Results.NotFound();

        if (delivery.Status is not (DeliveryStatus.Pending or DeliveryStatus.Assigned))
            return Results.Conflict(new { error = "Only pending or assigned deliveries can be assigned." });

        var driver = await db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.Id == request.DriverMembershipId && m.CompanyId == companyId);
        if (driver is null)
            return Results.NotFound(new { error = "Driver not found." });

        if (driver.Role != UserRole.Driver || !driver.IsActive)
            return Results.BadRequest(new { error = "Only active drivers can be assigned to a delivery." });

        // no truck given: use the driver's current truck
        var truckId = request.TruckId;
        if (truckId is null)
        {
            truckId = await db.TruckAssignments
                .Where(a => a.MembershipId == driver.Id && a.EndedAt == null)
                .Select(a => (int?)a.TruckId)
                .FirstOrDefaultAsync();

            if (truckId is null)
                return Results.BadRequest(new { error = "This driver has no active truck. Pass a truckId." });
        }

        var truck = await db.Trucks.FirstOrDefaultAsync(t => t.Id == truckId && t.CompanyId == companyId);
        if (truck is null)
            return Results.NotFound(new { error = "Truck not found." });

        if (truck.Status is TruckStatus.Maintenance or TruckStatus.OutOfService)
            return Results.Conflict(new { error = $"This truck is {truck.Status} and can't take deliveries." });

        delivery.Truck = truck;
        delivery.DriverMembership = driver;
        delivery.Status = DeliveryStatus.Assigned;
        await db.SaveChangesAsync();

        return Results.Ok(ToResponse(delivery));
    }

    private static async Task<IResult> ChangeStatus(
        int id, UpdateDeliveryStatusRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        if (!Enum.IsDefined(request.Status))
            return Results.BadRequest(new { error = "Invalid status." });

        // a driver only finds their own deliveries here; others are 404
        var delivery = await Visible(db, principal).FirstOrDefaultAsync(d => d.Id == id);
        if (delivery is null)
            return Results.NotFound();

        if (principal.IsInRole("Driver") && !DriverStatuses.Contains(request.Status))
            return Results.Forbid();

        if (!Transitions[delivery.Status].Contains(request.Status))
            return Results.Conflict(new { error = $"A {delivery.Status} delivery can't change to {request.Status}." });

        var now = DateTime.UtcNow;
        delivery.Status = request.Status;

        if (request.Status == DeliveryStatus.PickedUp)
            delivery.PickedUpAt = now;

        if (request.Status == DeliveryStatus.Delivered)
        {
            delivery.DeliveredAt = now;
            delivery.PickedUpAt ??= now;

            // sum the straight lines between the recorded positions and remember where the truck ended up
            var track = await db.LocationPings
                .AsNoTracking()
                .Where(l => l.DeliveryId == delivery.Id)
                .OrderBy(l => l.RecordedAt)
                .Select(l => new { l.Latitude, l.Longitude })
                .ToListAsync();

            if (track.Count > 0)
            {
                var km = 0.0;
                for (var i = 1; i < track.Count; i++)
                    km += Geo.DistanceKm(track[i - 1].Latitude, track[i - 1].Longitude, track[i].Latitude, track[i].Longitude);

                delivery.DistanceKm = Math.Round(km, 1);
                delivery.ArrivalLatitude = track[^1].Latitude;
                delivery.ArrivalLongitude = track[^1].Longitude;
            }
        }

        await db.SaveChangesAsync();

        return Results.Ok(ToResponse(delivery));
    }

    private static string? Validate(DeliveryRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.PickupAddress) || string.IsNullOrWhiteSpace(r.DropoffAddress))
            return "Pickup and drop-off addresses are required.";

        if (r.PickupAddress.Trim().Length > 300 || r.DropoffAddress.Trim().Length > 300)
            return "Addresses can be at most 300 characters.";

        if ((r.Reference?.Trim().Length ?? 0) > 50)
            return "Reference can be at most 50 characters.";

        if ((r.Notes?.Trim().Length ?? 0) > 1000)
            return "Notes can be at most 1000 characters.";

        if (r.WeightKg is <= 0)
            return "Weight must be greater than zero.";

        var pickup = ToUtc(r.PickupAt);
        var dropoff = ToUtc(r.DropoffAt);
        if (pickup is not null && dropoff is not null && dropoff < pickup)
            return "Drop-off can't be before pickup.";

        return null;
    }

    private static void Apply(Delivery d, DeliveryRequest r)
    {
        d.Reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim();
        d.PickupAddress = r.PickupAddress.Trim();
        d.DropoffAddress = r.DropoffAddress.Trim();
        d.PickupAt = ToUtc(r.PickupAt);
        d.DropoffAt = ToUtc(r.DropoffAt);
        d.Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim();
        d.WeightKg = r.WeightKg;
    }

    // PostgreSQL timestamptz needs UTC values; a time sent without a "Z" is treated as UTC
    private static DateTime? ToUtc(DateTime? value)
    {
        if (value is null)
            return null;

        var v = value.Value;
        return v.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(v, DateTimeKind.Utc)
            : v.ToUniversalTime();
    }

    private static DeliveryResponse ToResponse(Delivery d) =>
        new(d.Id, d.Reference, d.PickupAddress, d.DropoffAddress, d.PickupAt, d.DropoffAt,
            d.Notes, d.WeightKg, d.Status, d.TruckId, d.Truck?.PlateNumber,
            d.DriverMembershipId, d.DriverMembership?.User.FullName,
            d.CreatedAt, d.PickedUpAt, d.DeliveredAt, d.DistanceKm, d.ArrivalLatitude, d.ArrivalLongitude);
}