using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TruckTracker.Core.Entities;
using TruckTracker.Core.Security;

namespace TruckTracker.API.Security;

public class JwtTokenService(IConfiguration config) : ITokenService
{
    public TokenResult CreateToken(User user, Membership membership)
    {
        var key = config["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var expiryMinutes = config.GetValue("Jwt:ExpiryMinutes", 15);
        var expiresAt = DateTime.UtcNow.AddMinutes(expiryMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", user.Id.ToString()),
                new Claim("email", user.Email),
                new Claim("name", user.FullName),
                new Claim("role", membership.Role.ToString()),
                new Claim("companyId", membership.CompanyId.ToString()),
                new Claim("isOwner", membership.IsOwner ? "true" : "false")
            ]),
            Expires = expiresAt,
            Issuer = config["Jwt:Issuer"],
            Audience = config["Jwt:Audience"],
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                SecurityAlgorithms.HmacSha256)
        };

        var token = new JsonWebTokenHandler().CreateToken(descriptor);
        return new TokenResult(token, expiresAt);
    }
}