using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Users;

public record CreateUserRequest(string FullName, string Email, UserRole Role);