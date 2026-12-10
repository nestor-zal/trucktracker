using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

public record AcceptInviteRequest(
    [Required, MaxLength(200)] string Token,
    [Required, StringLength(128, MinimumLength = 8)] string Password,
    [MaxLength(100)] string? FullName = null,
    [MaxLength(30)] string? Phone = null,
    [MaxLength(40)] string? LicenseNumber = null);
