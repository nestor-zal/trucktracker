namespace TruckTracker.Core.Entities;

public class User
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? LicenseNumber { get; set; } // drivers only
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string? InviteTokenHash { get; set; }
    public DateTime? InviteExpiresAt { get; set; }

    // false until the user opens the link we email them (invited users are verified when they accept the invite)
    public bool EmailVerified { get; set; }
    public string? EmailVerificationTokenHash { get; set; }
    public DateTime? EmailVerificationExpiresAt { get; set; }
    public DateTime? EmailVerificationSentAt { get; set; }

    public List<Membership> Memberships { get; set; } = new();
}