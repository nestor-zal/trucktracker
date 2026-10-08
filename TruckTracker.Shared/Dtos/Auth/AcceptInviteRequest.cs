using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

public record AcceptInviteRequest(
    [Required, MaxLength(200)] string Token,
    [Required, StringLength(128, MinimumLength = 8)] string Password);
