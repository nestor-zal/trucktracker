using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

public record ResendVerificationRequest([Required, MaxLength(254)] string Email);
