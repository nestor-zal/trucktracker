using TruckTracker.Core.Entities;

namespace TruckTracker.Core.Security;

public record TokenResult(string Token, DateTime ExpiresAt);

public interface ITokenService
{
    TokenResult CreateToken(User user, Membership membership);
}