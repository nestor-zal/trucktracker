using System.Security.Claims;

namespace TruckTracker.API.Security;

public static class ClaimsPrincipalExtensions
{
    public static int GetCompanyId(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue("companyId"), out var id) ? id : 0;

    public static int GetUserId(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue("sub"), out var id) ? id : 0;

    public static bool IsOwner(this ClaimsPrincipal principal) =>
        principal.FindFirstValue("isOwner") == "true";
}