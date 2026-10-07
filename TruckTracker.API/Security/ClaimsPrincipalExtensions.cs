using System.Security.Claims;

namespace TruckTracker.API.Security;

public static class ClaimsPrincipalExtensions
{
    public static int GetCompanyId(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue("companyId"), out var id) ? id : 0;
}