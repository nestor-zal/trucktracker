using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

public record InviteInfoRequest([Required, MaxLength(200)] string Token);
