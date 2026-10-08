using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Auth;

public record AuthResponse(
    string Token,
    DateTime ExpiresAt,
    int UserId,
    string FullName,
    string Email,
    UserRole Role,
    int CompanyId,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt);
