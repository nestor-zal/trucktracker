using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TruckTracker.API.Security;
using TruckTracker.Core.Entities;
using TruckTracker.Core.Security;
using TruckTracker.Data;
using TruckTracker.Shared.Dtos.Auth;
using TruckTracker.Shared.Enums;

namespace TruckTracker.API.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/auth");

        // the only anonymous endpoints in the API, all rate limited per IP address
        group.MapPost("/register", Register).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/login", Login).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/accept-invite", AcceptInvite).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/switch-company", SwitchCompany).RequireAuthorization();
        group.MapGet("/me", Me).RequireAuthorization();
    }

    private static async Task<IResult> Register(
        RegisterRequest request,
        AppDbContext db,
        IPasswordHasher hasher,
        ITokenService tokens)
    {
        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(request.CompanyName) ||
            string.IsNullOrWhiteSpace(request.FullName) ||
            !email.Contains('@') ||
            string.IsNullOrEmpty(request.Password) || request.Password.Length < 8)
        {
            return Results.BadRequest(new { error = "Company name, full name, a valid email and a password of at least 8 characters are required." });
        }

        if (await db.Users.AnyAsync(u => u.Email == email))
            return Results.Conflict(new { error = "Email is already registered." });

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            PasswordHash = hasher.Hash(request.Password)
        };
        var company = new Company { Name = request.CompanyName.Trim() };
        var membership = new Membership { User = user, Company = company, Role = UserRole.Admin, IsOwner = true };

        db.Memberships.Add(membership); // also inserts the user and company through the navigation properties

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { error = "Email is already registered." });
        }

        return Results.Ok(ToResponse(user, membership, tokens.CreateToken(user, membership)));
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        AppDbContext db,
        IPasswordHasher hasher,
        ITokenService tokens,
        LoginRateLimiter loginLimiter)
    {
        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;

        // too many attempts for this email, whatever the IP address
        if (!loginLimiter.TryAcquire(email))
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);

        var user = await db.Users
            .Include(u => u.Memberships)
            .FirstOrDefaultAsync(u => u.Email == email);

        var password = request.Password ?? string.Empty;

        // unknown email, pending invite or empty password: still spend the BCrypt time, so a
        // fast answer does not reveal which emails exist, and return the same 401
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || password.Length == 0)
        {
            hasher.VerifyDummy(password);
            return Results.Unauthorized();
        }

        if (!hasher.Verify(password, user.PasswordHash))
            return Results.Unauthorized();

        // only active memberships can log in
        var membership = user.Memberships.Where(m => m.IsActive).OrderBy(m => m.Id).FirstOrDefault();
        if (membership is null)
            return Results.Unauthorized();

        return Results.Ok(ToResponse(user, membership, tokens.CreateToken(user, membership)));
    }

    private static async Task<IResult> AcceptInvite(
        AcceptInviteRequest request,
        AppDbContext db,
        IPasswordHasher hasher,
        ITokenService tokens)
    {
        if (string.IsNullOrWhiteSpace(request.Token) ||
            string.IsNullOrEmpty(request.Password) || request.Password.Length < 8)
        {
            return Results.BadRequest(new { error = "A token and a password of at least 8 characters are required." });
        }

        var hash = InviteTokens.Hash(request.Token.Trim());

        var user = await db.Users
            .Include(u => u.Memberships)
            .FirstOrDefaultAsync(u => u.InviteTokenHash == hash);

        if (user is null || user.InviteExpiresAt is null || user.InviteExpiresAt < DateTime.UtcNow)
            return Results.BadRequest(new { error = "Invite is invalid or expired." });

        user.PasswordHash = hasher.Hash(request.Password);
        user.InviteTokenHash = null;
        user.InviteExpiresAt = null;
        await db.SaveChangesAsync();

        var membership = user.Memberships.OrderBy(m => m.Id).First();
        return Results.Ok(ToResponse(user, membership, tokens.CreateToken(user, membership)));
    }

    private static async Task<IResult> SwitchCompany(
        SwitchCompanyRequest request,
        ClaimsPrincipal principal,
        AppDbContext db,
        ITokenService tokens)
    {
        if (!int.TryParse(principal.FindFirstValue("sub"), out var userId))
            return Results.Unauthorized();

        // the target membership must be active
        var membership = await db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.UserId == userId && m.CompanyId == request.CompanyId && m.IsActive);

        if (membership is null)
            return Results.Forbid();

        return Results.Ok(ToResponse(membership.User, membership, tokens.CreateToken(membership.User, membership)));
    }

    private static IResult Me(ClaimsPrincipal principal) =>
        Results.Ok(new
        {
            id = principal.FindFirstValue("sub"),
            email = principal.FindFirstValue("email"),
            name = principal.FindFirstValue("name"),
            role = principal.FindFirstValue("role"),
            companyId = principal.FindFirstValue("companyId"),
            isOwner = principal.FindFirstValue("isOwner")
        });

    private static AuthResponse ToResponse(User user, Membership membership, TokenResult token) =>
        new(token.Token, token.ExpiresAt, user.Id, user.FullName, user.Email, membership.Role, membership.CompanyId);
}
