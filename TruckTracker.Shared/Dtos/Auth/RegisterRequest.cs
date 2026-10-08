using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

public record RegisterRequest(
    [Required, MaxLength(100)] string CompanyName,
    [Required, MaxLength(100)] string FullName,
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 8)] string Password);
