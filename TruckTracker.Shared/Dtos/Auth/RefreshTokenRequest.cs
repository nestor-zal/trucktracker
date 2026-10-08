using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

public record RefreshTokenRequest([Required, MaxLength(200)] string RefreshToken);
