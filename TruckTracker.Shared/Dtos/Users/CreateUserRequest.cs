using System.ComponentModel.DataAnnotations;
using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Users;

public record CreateUserRequest(
    [Required, MaxLength(100)] string FullName,
    [Required, EmailAddress, MaxLength(254)] string Email,
    UserRole Role);
