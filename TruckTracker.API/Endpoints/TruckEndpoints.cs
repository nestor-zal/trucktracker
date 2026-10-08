using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TruckTracker.API.Security;
using TruckTracker.Core.Entities;
using TruckTracker.Data;
using TruckTracker.Shared.Dtos.Trucks;

namespace TruckTracker.API.Endpoints;

public static class TruckEndpoints
{
    public static void MapTruckEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/trucks").RequireAuthorization();

        group.MapGet("/", List);
        group.MapGet("/{id:int}", Get);
        group.MapPost("/", Create).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
        group.MapPut("/{id:int}", Update).RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));
        group.MapDelete("/{id:int}", Delete).RequireAuthorization(p => p.RequireRole("Admin"));
    }

    // company trucks for Admin/Dispatcher, only the assigned truck for a Driver
    private static IQueryable<Truck> VisibleTrucks(AppDbContext db, ClaimsPrincipal principal)
    {
        var companyId = principal.GetCompanyId();
        var query = db.Trucks.AsNoTracking().Where(t => t.CompanyId == companyId);

        if (principal.IsInRole("Driver"))
        {
            var userId = principal.GetUserId();
            query = query.Where(t => db.TruckAssignments.Any(a =>
                a.TruckId == t.Id && a.EndedAt == null && a.Membership.UserId == userId));
        }

        return query;
    }

    private static async Task<IResult> List(ClaimsPrincipal principal, AppDbContext db)
    {
        var trucks = await VisibleTrucks(db, principal)
            .OrderBy(t => t.PlateNumber)
            .ToListAsync();

        return Results.Ok(trucks.Select(ToResponse));
    }

    private static async Task<IResult> Get(int id, ClaimsPrincipal principal, AppDbContext db)
    {
        var truck = await VisibleTrucks(db, principal).FirstOrDefaultAsync(t => t.Id == id);

        return truck is null ? Results.NotFound() : Results.Ok(ToResponse(truck));
    }

    private static async Task<IResult> Create(TruckRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();
        var plate = Normalize(request.PlateNumber);

        var error = Validate(request, plate);
        if (error is not null)
            return Results.BadRequest(new { error });

        if (await db.Trucks.AnyAsync(t => t.CompanyId == companyId && t.PlateNumber == plate))
            return Results.Conflict(new { error = "A truck with this plate number already exists." });

        var truck = new Truck { CompanyId = companyId };
        Apply(truck, request, plate);

        db.Trucks.Add(truck);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { error = "A truck with this plate number already exists." });
        }

        return Results.Created($"/trucks/{truck.Id}", ToResponse(truck));
    }

    private static async Task<IResult> Update(int id, TruckRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();
        var plate = Normalize(request.PlateNumber);

        var error = Validate(request, plate);
        if (error is not null)
            return Results.BadRequest(new { error });

        var truck = await db.Trucks.FirstOrDefaultAsync(t => t.Id == id && t.CompanyId == companyId);
        if (truck is null)
            return Results.NotFound();

        if (await db.Trucks.AnyAsync(t => t.CompanyId == companyId && t.PlateNumber == plate && t.Id != id))
            return Results.Conflict(new { error = "A truck with this plate number already exists." });

        Apply(truck, request, plate);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { error = "A truck with this plate number already exists." });
        }

        return Results.Ok(ToResponse(truck));
    }

    private static async Task<IResult> Delete(int id, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var truck = await db.Trucks.FirstOrDefaultAsync(t => t.Id == id && t.CompanyId == companyId);
        if (truck is null)
            return Results.NotFound();

        db.Trucks.Remove(truck);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { error = "This truck has assignment history. Set its status to OutOfService instead." });
        }

        return Results.NoContent();
    }

    private static string? Validate(TruckRequest r, string plate)
    {
        if (plate.Length == 0)
            return "Plate number is required.";

        if (r.CapacityKg is <= 0 || r.HeightCm is <= 0 || r.LengthCm is <= 0 || r.WidthCm is <= 0)
            return "Capacity and dimensions must be greater than zero.";

        if (r.CustomFields is not null)
        {
            if (r.CustomFields.Count > 20)
                return "A truck can have at most 20 custom fields.";

            foreach (var (key, value) in r.CustomFields)
            {
                if (string.IsNullOrWhiteSpace(key) || key.Trim().Length > 50)
                    return "Custom field names must be 1 to 50 characters.";
                if ((value ?? string.Empty).Length > 200)
                    return "Custom field values can be at most 200 characters.";
            }
        }

        return null;
    }

    private static void Apply(Truck truck, TruckRequest request, string plate)
    {
        truck.PlateNumber = plate;
        truck.Vin = string.IsNullOrWhiteSpace(request.Vin) ? null : request.Vin.Trim().ToUpperInvariant();
        truck.CapacityKg = request.CapacityKg;
        truck.HeightCm = request.HeightCm;
        truck.LengthCm = request.LengthCm;
        truck.WidthCm = request.WidthCm;
        truck.Status = request.Status;
        truck.CustomFields = (request.CustomFields ?? new Dictionary<string, string>())
            .ToDictionary(kv => kv.Key.Trim(), kv => (kv.Value ?? string.Empty).Trim());
    }

    private static string Normalize(string? plate) => (plate ?? string.Empty).Trim().ToUpperInvariant();

    private static TruckResponse ToResponse(Truck t) =>
        new(t.Id, t.PlateNumber, t.Vin, t.CapacityKg, t.HeightCm, t.LengthCm, t.WidthCm, t.CustomFields, t.Status);
}