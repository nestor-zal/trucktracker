using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Auth;

// send the current refresh token too, so it is revoked and only the new company's token stays valid
public record SwitchCompanyRequest(int CompanyId, [MaxLength(200)] string? RefreshToken = null);
