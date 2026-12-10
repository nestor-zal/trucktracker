using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

public record VerifyEmailRequest([Required, MaxLength(200)] string Token);
