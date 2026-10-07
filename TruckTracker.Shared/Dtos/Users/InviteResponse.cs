using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Users;

public record InviteResponse(
    int MembershipId,
    int UserId,
    string Email,
    UserRole Role,
    string InviteToken,
    DateTime ExpiresAt);