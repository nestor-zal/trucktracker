using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Users;

public record UserResponse(
    int MembershipId,
    int UserId,
    string FullName,
    string Email,
    UserRole Role,
    bool IsOwner,
    bool IsPending,
    bool IsActive,
    string? Phone = null,
    string? LicenseNumber = null);