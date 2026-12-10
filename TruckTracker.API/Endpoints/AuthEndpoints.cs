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
        group.MapPost("/invite-info", InviteInfo).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/verify-email", VerifyEmail).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth);
        group.MapPost("/resend-verification", ResendVerification).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Auth);

        // the refresh token is the credential here, so these work after the access token has expired
        group.MapPost("/refresh", Refresh).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Refresh);
        group.MapPost("/logout", Logout).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Refresh);

        group.MapPost("/switch-company", SwitchCompany).RequireAuthorization();
        group.MapGet("/me", Me).RequireAuthorization();
    }

    // creates the company and its owner, but does not sign anyone in: the new user has to open the emailed link first
    private static async Task<IResult> Register(
        RegisterRequest request,
        AppDbContext db,
        IPasswordHasher hasher,
        EmailVerificationService verification)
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
            PasswordHash = hasher.Hash(request.Password),
            EmailVerified = verification.AutoVerify
        };
        var verificationToken = user.EmailVerified ? null : verification.Prepare(user, DateTime.UtcNow);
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

        if (verificationToken is not null)
            await verification.SendAsync(user, verificationToken);

        return Results.Accepted(value: new { email, verificationRequired = verificationToken is not null });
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

        // the password is right, so it is safe to say why the sign-in is refused
        if (!user.EmailVerified)
        {
            return Results.Json(
                new { error = "Confirm your email before signing in.", code = "email_not_verified" },
                statusCode: StatusCodes.Status403Forbidden);
        }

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

        // the admin may have left details empty so the new person fills in their own
        var role = user.Memberships.OrderBy(m => m.Id).First().Role;
        var givenName = request.FullName?.Trim() ?? string.Empty;
        var givenPhone = request.Phone?.Trim() ?? string.Empty;
        var givenLicense = request.LicenseNumber?.Trim() ?? string.Empty;

        if (givenName.Length > 0) user.FullName = givenName;
        if (givenPhone.Length > 0) user.Phone = givenPhone;
        if (role == UserRole.Driver && givenLicense.Length > 0) user.LicenseNumber = givenLicense;

        if (NeedsProfile(user, role))
            return Results.BadRequest(new { error = role == UserRole.Driver
                ? "Your full name, phone number and licence number are required."
                : "Your full name and phone number are required." });

        user.PasswordHash = hasher.Hash(request.Password);
        user.InviteTokenHash = null;
        user.InviteExpiresAt = null;
        user.EmailVerified = true; // the invite link went to this address
        user.EmailVerificationTokenHash = null;
        user.EmailVerificationExpiresAt = null;
        await db.SaveChangesAsync();

        var membership = user.Memberships.OrderBy(m => m.Id).First();
        var refresh = await refreshTokens.IssueAsync(membership.Id);
        return SignedIn(http, cookie, user, membership, tokens.CreateToken(user, membership), refresh);
    }

    // lets the accept-invite page greet the person and ask for a name only when the admin did not enter one
    private static async Task<IResult> InviteInfo(InviteInfoRequest request, AppDbContext db)
    {
        var hash = InviteTokens.Hash((request.Token ?? string.Empty).Trim());

        var info = await db.Users
            .Where(u => u.InviteTokenHash == hash && u.InviteExpiresAt > DateTime.UtcNow)
            .Select(u => new
            {
                u.Email, u.FullName, u.Phone, u.LicenseNumber,
                Membership = u.Memberships.OrderBy(m => m.Id).Select(m => new { m.Company.Name, m.Role }).First()
            })
            .FirstOrDefaultAsync();

        if (info is null)
            return Results.BadRequest(new { error = "Invite is invalid or expired." });

        var needs = info.FullName.Length == 0 || string.IsNullOrEmpty(info.Phone) ||
                    (info.Membership.Role == UserRole.Driver && string.IsNullOrEmpty(info.LicenseNumber));

        return Results.Ok(new InviteInfoResponse(
            info.Email, info.FullName, info.Phone, info.LicenseNumber, info.Membership.Name, info.Membership.Role, needs));
    }

    private static bool NeedsProfile(User user, UserRole role) =>
        user.FullName.Length == 0 || string.IsNullOrEmpty(user.Phone) ||
        (role == UserRole.Driver && string.IsNullOrEmpty(user.LicenseNumber));

    // the link in the confirmation email ends here. A link works once, and only until it expires.
    private static async Task<IResult> VerifyEmail(VerifyEmailRequest request, AppDbContext db)
    {
        var hash = InviteTokens.Hash(request.Token.Trim());

        var user = await db.Users.FirstOrDefaultAsync(u => u.EmailVerificationTokenHash == hash);
        if (user is null || user.EmailVerificationExpiresAt is null || user.EmailVerificationExpiresAt < DateTime.UtcNow)
            return Results.BadRequest(new { error = "This link is invalid or has expired." });

        user.EmailVerified = true;
        user.EmailVerificationTokenHash = null;
        user.EmailVerificationExpiresAt = null;
        await db.SaveChangesAsync();

        return Results.NoContent();
    }

    // sends a new confirmation link. The answer is always 202, so it does not reveal which emails are registered.
    // An older link stops working, and the same address can only be emailed once per cooldown.
    private static async Task<IResult> ResendVerification(
        ResendVerificationRequest request,
        AppDbContext db,
        EmailVerificationService verification)
    {
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        var now = DateTime.UtcNow;

        if (user is not null &&
            !user.EmailVerified &&
            !string.IsNullOrEmpty(user.PasswordHash) &&
            (user.EmailVerificationSentAt is null || now - user.EmailVerificationSentAt.Value >= verification.ResendCooldown))
        {
            var token = verification.Prepare(user, now);
            await db.SaveChangesAsync();
            await verification.SendAsync(user, token);
        }

        return Results.Accepted();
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
