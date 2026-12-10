using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Auth;

// NeedsProfile is true when the admin left details empty, so the person fills in their own when they set a password
public record InviteInfoResponse(
    string Email,
    string FullName,
    string? Phone,
    string? LicenseNumber,
    string CompanyName,
    UserRole Role,
    bool NeedsProfile);
