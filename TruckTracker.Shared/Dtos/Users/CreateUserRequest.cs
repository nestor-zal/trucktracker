using System.ComponentModel.DataAnnotations;
using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Users;

public record CreateUserRequest(
    // optional: when left empty the invited person types their own name when they accept the invite
    [MaxLength(100)] string? FullName,
    [Required, EmailAddress, MaxLength(254)] string Email,
    UserRole Role,
    // filled in by the admin, or left empty so the new person enters them when they set up their account
    [MaxLength(30)] string? Phone = null,
    [MaxLength(40)] string? LicenseNumber = null);
