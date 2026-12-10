using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TruckTracker.API.Email;
using TruckTracker.API.Security;
using TruckTracker.Core.Email;
using TruckTracker.Core.Entities;
using TruckTracker.Data;
using TruckTracker.Shared.Dtos.Users;
using TruckTracker.Shared.Enums;

namespace TruckTracker.API.Endpoints;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/users").RequireAuthorization(p => p.RequireRole("Admin"));

        group.MapGet("/", List);
        group.MapPost("/", Create);
        group.MapPut("/{membershipId:int}/role", ChangeRole);
        group.MapPost("/{membershipId:int}/reactivate", Reactivate);
        group.MapDelete("/{membershipId:int}", Remove);
    }

    private static async Task<IResult> List(ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var members = await db.Memberships
            .AsNoTracking()
            .Include(m => m.User)
            .Where(m => m.CompanyId == companyId)
            .OrderBy(m => m.Id)
            .ToListAsync();

        return Results.Ok(members.Select(ToResponse));
    }

    private static async Task<IResult> Create(
        CreateUserRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        IEmailSender emailSender,
        IConfiguration configuration,
        ILogger<Program> logger)
    {
        var companyId = principal.GetCompanyId();
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var name = (request.FullName ?? string.Empty).Trim();

        if (!email.Contains('@') || !Enum.IsDefined(request.Role))
            return Results.BadRequest(new { error = "A valid email and a valid role are required." });

        // only the owner can create other Admins
        if (request.Role == UserRole.Admin && !principal.IsOwner())
            return Results.Forbid();

        if (await db.Users.AnyAsync(u => u.Email == email))
            return Results.Conflict(new { error = "Email is already registered." });

        var token = InviteTokens.Generate();
        var expiresAt = DateTime.UtcNow.AddDays(7);

        var user = new User
        {
            FullName = name,
            Email = email,
            Phone = Clean(request.Phone),
            LicenseNumber = request.Role == UserRole.Driver ? Clean(request.LicenseNumber) : null,
            InviteTokenHash = InviteTokens.Hash(token),
            InviteExpiresAt = expiresAt
        };
        var membership = new Membership { User = user, CompanyId = companyId, Role = request.Role, IsOwner = false };

        db.Memberships.Add(membership);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { error = "Email is already registered." });
        }

        // the invite is already saved; if the email fails the admin can still share the token from the response
        try
        {
            var companyName = await db.Companies
                .Where(c => c.Id == companyId)
                .Select(c => c.Name)
                .FirstAsync();
            var baseUrl = (configuration["App:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
            var link = $"{baseUrl}/accept-invite?token={Uri.EscapeDataString(token)}";

            await emailSender.SendAsync(InviteEmail.Build(
                user.Email, user.FullName.Length > 0 ? user.FullName : "there", principal.Identity?.Name ?? "Your administrator", companyName, link, expiresAt));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not send the invite email for membership {MembershipId}", membership.Id);
        }

        return Results.Created(
            $"/users/{membership.Id}",
            new InviteResponse(membership.Id, user.Id, user.Email, membership.Role, token, expiresAt));
    }

    private static async Task<IResult> ChangeRole(
        int membershipId, UpdateUserRoleRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        if (!Enum.IsDefined(request.Role))
            return Results.BadRequest(new { error = "Invalid role." });

        var membership = await db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.Id == membershipId && m.CompanyId == companyId);

        if (membership is null)
            return Results.NotFound();

        if (!membership.IsActive)
            return Results.Conflict(new { error = "This user is deactivated. Reactivate them first." });

        if (membership.IsOwner)
            return Results.Conflict(new { error = "The owner's role can't be changed." });

        if (membership.UserId == principal.GetUserId())
            return Results.Conflict(new { error = "You can't change your own role." });

        // granting or removing Admin is owner-only
        if ((membership.Role == UserRole.Admin || request.Role == UserRole.Admin) && !principal.IsOwner())
            return Results.Forbid();

        membership.Role = request.Role;
        await db.SaveChangesAsync();

        return Results.Ok(ToResponse(membership));
    }

    private static async Task<IResult> Reactivate(int membershipId, ClaimsPrincipal principal, AppDbContext db)
    {
        var companyId = principal.GetCompanyId();

        var membership = await db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.Id == membershipId && m.CompanyId == companyId);

        if (membership is null)
            return Results.NotFound();

        if (membership.IsActive)
            return Results.Conflict(new { error = "This user is already active." });

        if (membership.Role == UserRole.Admin && !principal.IsOwner())
            return Results.Forbid();

        membership.IsActive = true;
        await db.SaveChangesAsync();

        return Results.Ok(ToResponse(membership));
    }

    private static async Task<IResult> Remove(
        int membershipId, ClaimsPrincipal principal, AppDbContext db, RefreshTokenService refreshTokens)
    {
        var companyId = principal.GetCompanyId();

        var membership = await db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.Id == membershipId && m.CompanyId == companyId);

        if (membership is null)
            return Results.NotFound();

        if (membership.IsOwner)
            return Results.Conflict(new { error = "The owner can't be removed." });

        if (membership.UserId == principal.GetUserId())
            return Results.Conflict(new { error = "You can't remove yourself." });

        if (membership.Role == UserRole.Admin && !principal.IsOwner())
            return Results.Forbid();
        
        var hasOpenDeliveries = await db.Deliveries.AnyAsync(d =>
            d.DriverMembershipId == membership.Id &&
            d.Status != DeliveryStatus.Delivered &&
            d.Status != DeliveryStatus.Failed &&
            d.Status != DeliveryStatus.Cancelled);
        
        if (hasOpenDeliveries)
            return Results.Conflict(new { error = "This driver has open deliveries. Reassign or cancel them first." });

        // deliveries count as history too
        var hasHistory =
            await db.TruckAssignments.AnyAsync(a => a.MembershipId == membership.Id) ||
            await db.Deliveries.AnyAsync(d => d.DriverMembershipId == membership.Id);
        var isPending = membership.User.PasswordHash.Length == 0;

        if (isPending && !hasHistory)
        {
            // never logged in and nothing attached: delete outright, which frees the email
            db.Memberships.Remove(membership);
            db.Users.Remove(membership.User);
        }
        else
        {
            // keep the row so history still points to a person
            membership.IsActive = false;

            // sign them out everywhere: their refresh tokens stop working now
            await refreshTokens.RevokeAllForMembershipAsync(membership.Id);

            var active = await db.TruckAssignments
                .Where(a => a.MembershipId == membership.Id && a.EndedAt == null)
                .ToListAsync();
            foreach (var assignment in active)
                assignment.EndedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();

        return Results.NoContent();
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static UserResponse ToResponse(Membership m) =>
        new(m.Id, m.UserId, m.User.FullName, m.User.Email, m.Role, m.IsOwner,
            m.User.PasswordHash.Length == 0, m.IsActive, m.User.Phone, m.User.LicenseNumber);
}