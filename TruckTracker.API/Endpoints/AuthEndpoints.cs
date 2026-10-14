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

        // the refresh token is the credential here, so these work after the access token has expired
        group.MapPost("/refresh", Refresh).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Refresh);
        group.MapPost("/logout", Logout).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Refresh);

        group.MapPost("/switch-company", SwitchCompany).RequireAuthorization();
        group.MapGet("/me", Me).RequireAuthorization();
    }

    private static async Task<IResult> Register(
        RegisterRequest request,
        HttpContext http,
        AppDbContext db,
        IPasswordHasher hasher,
        ITokenService tokens,
        RefreshTokenService refreshTokens,
        RefreshCookie cookie)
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

        var refresh = await refreshTokens.IssueAsync(membership.Id);
        return SignedIn(http, cookie, user, membership, tokens.CreateToken(user, membership), refresh);
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        HttpContext http,
        AppDbContext db,
        IPasswordHasher hasher,
        ITokenService tokens,
        LoginRateLimiter loginLimiter,
        RefreshTokenService refreshTokens,
        RefreshCookie cookie)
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

        var refresh = await refreshTokens.IssueAsync(membership.Id);
        return SignedIn(http, cookie, user, membership, tokens.CreateToken(user, membership), refresh);
    }

    private static async Task<IResult> AcceptInvite(
        AcceptInviteRequest request,
        HttpContext http,
        AppDbContext db,
        IPasswordHasher hasher,
        ITokenService tokens,
        RefreshTokenService refreshTokens,
        RefreshCookie cookie)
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
        var refresh = await refreshTokens.IssueAsync(membership.Id);
        return SignedIn(http, cookie, user, membership, tokens.CreateToken(user, membership), refresh);
    }

    // swaps a refresh token for a new access token and a new refresh token (rotation).
    // The membership is read again, so a changed role shows up here and a deactivated user is refused.
    // The token comes from the body (mobile) or, when the body has none, from the cookie (web).
    private static async Task<IResult> Refresh(
        RefreshTokenRequest request,
        HttpContext http,
        AppDbContext db,
        ITokenService tokens,
        RefreshTokenService refreshTokens,
        RefreshCookie cookie)
    {
        var presented = request.RefreshToken?.Trim();
        var fromCookie = string.IsNullOrEmpty(presented);
        if (fromCookie)
            presented = cookie.Read(http.Request);

        if (string.IsNullOrEmpty(presented))
            return Results.BadRequest(new { error = "A refresh token is required." });

        var cookieMode = fromCookie || cookie.IsRequested(http.Request);

        // a token that can never work again also removes the dead cookie from the browser
        IResult Reject()
        {
            if (cookieMode)
                cookie.Clear(http.Response);
            return Results.Unauthorized();
        }

        var hash = InviteTokens.Hash(presented);

        var stored = await db.RefreshTokens
            .Include(t => t.Membership).ThenInclude(m => m.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash);

        var now = DateTime.UtcNow;

        if (stored is null || stored.RevokedAt is not null || stored.ExpiresAt <= now)
            return Reject();

        // a token that was already swapped is being used again: probably copied, so end the whole sign-in.
        // Within the grace window it is more likely the app sending the same request twice, and the
        // cookie is left alone because the first request has already set the new one.
        if (stored.UsedAt is not null)
        {
            if (now - stored.UsedAt.Value <= refreshTokens.ReuseGrace)
                return Results.Unauthorized();

            await refreshTokens.RevokeFamilyAsync(stored.FamilyId);
            return Reject();
        }

        var membership = stored.Membership;
        if (!membership.IsActive)
        {
            await refreshTokens.RevokeFamilyAsync(stored.FamilyId);
            return Reject();
        }

        // two requests with the same token at the same moment: only one of them wins
        if (!await refreshTokens.TryUseAsync(stored.Id))
            return Results.Unauthorized();

        var refresh = await refreshTokens.IssueAsync(membership.Id, stored.FamilyId);
        return SignedIn(
            http, cookie, membership.User, membership, tokens.CreateToken(membership.User, membership), refresh, cookieMode);
    }

    // ends the sign-in that this refresh token belongs to. Always 204, so it reveals nothing about tokens.
    private static async Task<IResult> Logout(
        RefreshTokenRequest request,
        HttpContext http,
        AppDbContext db,
        RefreshTokenService refreshTokens,
        RefreshCookie cookie)
    {
        var cookieValue = cookie.Read(http.Request);
        var presented = string.IsNullOrWhiteSpace(request.RefreshToken) ? cookieValue : request.RefreshToken.Trim();

        if (!string.IsNullOrEmpty(presented))
        {
            var hash = InviteTokens.Hash(presented);
            var stored = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash);
            if (stored is not null)
                await refreshTokens.RevokeFamilyAsync(stored.FamilyId);
        }

        if (cookieValue is not null || cookie.IsRequested(http.Request))
            cookie.Clear(http.Response);

        return Results.NoContent();
    }

    private static async Task<IResult> SwitchCompany(
        SwitchCompanyRequest request,
        HttpContext http,
        ClaimsPrincipal principal,
        AppDbContext db,
        ITokenService tokens,
        RefreshTokenService refreshTokens,
        RefreshCookie cookie)
    {
        if (!int.TryParse(principal.FindFirstValue("sub"), out var userId))
            return Results.Unauthorized();

        // the target membership must be active
        var membership = await db.Memberships
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.UserId == userId && m.CompanyId == request.CompanyId && m.IsActive);

        if (membership is null)
            return Results.Forbid();

        // end the sign-in of the refresh token the app sends (or the cookie holds), but only if it is this user's
        var oldToken = string.IsNullOrWhiteSpace(request.RefreshToken) ? cookie.Read(http.Request) : request.RefreshToken.Trim();
        if (!string.IsNullOrEmpty(oldToken))
        {
            var oldHash = InviteTokens.Hash(oldToken);
            var old = await db.RefreshTokens
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TokenHash == oldHash && t.Membership.UserId == userId);

            if (old is not null)
                await refreshTokens.RevokeFamilyAsync(old.FamilyId);
        }

        var refresh = await refreshTokens.IssueAsync(membership.Id);
        return SignedIn(http, cookie, membership.User, membership, tokens.CreateToken(membership.User, membership), refresh);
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

    // The response for every sign-in. In cookie mode the refresh token goes into the httpOnly cookie
    // and is left out of the body; otherwise it is in the body.
    private static IResult SignedIn(
        HttpContext http,
        RefreshCookie cookie,
        User user,
        Membership membership,
        TokenResult token,
        IssuedRefreshToken refresh,
        bool? cookieMode = null)
    {
        if (cookieMode ?? cookie.IsRequested(http.Request))
        {
            cookie.Set(http.Response, refresh);
            refresh = refresh with { Token = string.Empty };
        }

        return Results.Ok(new AuthResponse(
            token.Token, token.ExpiresAt, user.Id, user.FullName, user.Email, membership.Role, membership.CompanyId,
            refresh.Token, refresh.ExpiresAt));
    }
}
