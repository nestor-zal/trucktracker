using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TruckTracker.API.Security;
using TruckTracker.Core.Entities;
using TruckTracker.Data;
using TruckTracker.Shared.Dtos.Assignments;
using TruckTracker.Shared.Enums;

namespace TruckTracker.API.Endpoints;

public static class AssignmentEndpoints
{
    public static void MapAssignmentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/assignments")
            .RequireAuthorization(p => p.RequireRole("Admin", "Dispatcher"));

        group.MapGet("/", List);
        group.MapPost("/", Create);
        group.MapPost("/{id:int}/end", End);
    }

    private static async Task<IResult> List(bool? activeOnly, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var query = db.TruckAssignments
            .AsNoTracking()
            .Where(a => a.Truck.CompanyId == companyId);

        if (activeOnly ?? true)
            query = query.Where(a => a.EndedAt == null);

        var items = await query
            .OrderBy(a => a.Truck.PlateNumber)
            .ThenByDescending(a => a.IsPrimary)
            .Select(a => new AssignmentResponse(
                a.Id, a.TruckId, a.Truck.PlateNumber,
                a.MembershipId, a.Membership.User.FullName,
                a.IsPrimary, a.StartedAt, a.EndedAt))
            .ToListAsync();

        return Results.Ok(items);
    }

    private static async Task<IResult> Create(AssignmentRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var truck = await db.Trucks
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TruckId && t.CompanyId == companyId);
        if (truck is null)
            return Results.NotFound(new { error = "Truck not found." });

        var membership = await db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.Id == request.MembershipId && m.CompanyId == companyId);
        if (membership is null)
            return Results.NotFound(new { error = "Driver not found." });

        if (membership.Role != UserRole.Driver || !membership.IsActive)
            return Results.BadRequest(new { error = "Only active drivers can be assigned to a truck." });

        if (await db.TruckAssignments.AnyAsync(a => a.MembershipId == membership.Id && a.EndedAt == null))
            return Results.Conflict(new { error = "This driver already has an active truck. End that assignment first." });

        var active = await db.TruckAssignments
            .Where(a => a.TruckId == truck.Id && a.EndedAt == null)
            .ToListAsync();

        if (request.IsPrimary && active.Any(a => a.IsPrimary))
            return Results.Conflict(new { error = "This truck already has a primary driver." });

        if (!request.IsPrimary && !active.Any(a => a.IsPrimary))
            return Results.BadRequest(new { error = "Assign a primary driver first." });

        if (!request.IsPrimary && active.Any(a => !a.IsPrimary))
            return Results.Conflict(new { error = "This truck already has a co-driver." });

        var assignment = new TruckAssignment
        {
            TruckId = truck.Id,
            MembershipId = membership.Id,
            IsPrimary = request.IsPrimary
        };
        db.TruckAssignments.Add(assignment);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // two simultaneous requests: the partial unique indexes catch it
            return Results.Conflict(new { error = "The driver or the truck slot was just taken." });
        }

        return Results.Created(
            $"/assignments/{assignment.Id}",
            new AssignmentResponse(
                assignment.Id, truck.Id, truck.PlateNumber,
                membership.Id, membership.User.FullName,
                assignment.IsPrimary, assignment.StartedAt, assignment.EndedAt));
    }

    private static async Task<IResult> End(int id, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var assignment = await db.TruckAssignments
            .Include(a => a.Truck)
            .Include(a => a.Membership).ThenInclude(m => m.User)
            .FirstOrDefaultAsync(a => a.Id == id && a.Truck.CompanyId == companyId);

        if (assignment is null)
            return Results.NotFound();

        if (assignment.EndedAt is not null)
            return Results.Conflict(new { error = "This assignment has already ended." });

        await using var tx = await db.Database.BeginTransactionAsync();

        assignment.EndedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        // if the primary leaves, the co-driver becomes primary
        if (assignment.IsPrimary)
        {
            var coDriver = await db.TruckAssignments
                .FirstOrDefaultAsync(a => a.TruckId == assignment.TruckId && a.EndedAt == null && !a.IsPrimary);

            if (coDriver is not null)
            {
                coDriver.IsPrimary = true;
                await db.SaveChangesAsync();
            }
        }

        await tx.CommitAsync();

        return Results.Ok(new AssignmentResponse(
            assignment.Id, assignment.TruckId, assignment.Truck.PlateNumber,
            assignment.MembershipId, assignment.Membership.User.FullName,
            assignment.IsPrimary, assignment.StartedAt, assignment.EndedAt));
    }
}