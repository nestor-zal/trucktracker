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

    private static async Task<IResult> List(ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var trucks = await db.Trucks
            .AsNoTracking()
            .Where(t => t.CompanyId == companyId)
            .OrderBy(t => t.PlateNumber)
            .ToListAsync();

        return Results.Ok(trucks.Select(ToResponse));
    }

    private static async Task<IResult> Get(int id, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var truck = await db.Trucks
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id && t.CompanyId == companyId);

        return truck is null ? Results.NotFound() : Results.Ok(ToResponse(truck));
    }

    private static async Task<IResult> Create(TruckRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();
        var plate = Normalize(request.PlateNumber);

        if (plate.Length == 0)
            return Results.BadRequest(new { error = "Plate number is required." });

        if (await db.Trucks.AnyAsync(t => t.CompanyId == companyId && t.PlateNumber == plate))
            return Results.Conflict(new { error = "A truck with this plate number already exists." });

        var truck = new Truck
        {
            CompanyId = companyId,
            PlateNumber = plate,
            Vin = string.IsNullOrWhiteSpace(request.Vin) ? null : request.Vin.Trim().ToUpperInvariant(),
            CapacityKg = request.CapacityKg,
            Status = request.Status
        };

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

        if (plate.Length == 0)
            return Results.BadRequest(new { error = "Plate number is required." });

        var truck = await db.Trucks.FirstOrDefaultAsync(t => t.Id == id && t.CompanyId == companyId);
        if (truck is null)
            return Results.NotFound();

        if (await db.Trucks.AnyAsync(t => t.CompanyId == companyId && t.PlateNumber == plate && t.Id != id))
            return Results.Conflict(new { error = "A truck with this plate number already exists." });

        truck.PlateNumber = plate;
        truck.Vin = string.IsNullOrWhiteSpace(request.Vin) ? null : request.Vin.Trim().ToUpperInvariant();
        truck.CapacityKg = request.CapacityKg;
        truck.Status = request.Status;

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
        await db.SaveChangesAsync();

        return Results.NoContent();
    }

    private static string Normalize(string? plate) => (plate ?? string.Empty).Trim().ToUpperInvariant();

    private static TruckResponse ToResponse(Truck t) =>
        new(t.Id, t.PlateNumber, t.Vin, t.CapacityKg, t.Status);
}