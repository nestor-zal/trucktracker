using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

// the token is in the body for the mobile app; the web app leaves it out and the cookie carries it
public record RefreshTokenRequest([MaxLength(200)] string? RefreshToken = null);
