namespace TruckTracker.API.Security;

// The web app keeps its refresh token in an httpOnly cookie, so JavaScript (and any script injected
// into the page) can never read it. A client opts in with the header "X-Auth-Mode: cookie". In that
// mode the token travels in the cookie and the response body leaves refreshToken empty.
// The mobile app does not send the header and gets the token in the body instead.
public class RefreshCookie(IConfiguration config)
{
    public const string Name = "tt_refresh";
    public const string ModeHeader = "X-Auth-Mode";

    public bool IsRequested(HttpRequest request) =>
        string.Equals(request.Headers[ModeHeader], "cookie", StringComparison.OrdinalIgnoreCase);

    public string? Read(HttpRequest request) => request.Cookies[Name];

    public void Set(HttpResponse response, IssuedRefreshToken token) =>
        response.Cookies.Append(Name, token.Token, Options(token.ExpiresAt));

    public void Clear(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(null));

    private CookieOptions Options(DateTime? expiresAt) => new()
    {
        HttpOnly = true,
        // sent over HTTPS only; local development over http turns this off (Auth:SecureRefreshCookie)
        Secure = config.GetValue("Auth:SecureRefreshCookie", true),
        // never sent on a request that starts from another site
        SameSite = SameSiteMode.Strict,
        Path = "/",
        Expires = expiresAt is null
            ? null
            : new DateTimeOffset(DateTime.SpecifyKind(expiresAt.Value, DateTimeKind.Utc))
    };
}
