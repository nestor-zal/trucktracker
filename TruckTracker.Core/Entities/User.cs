namespace TruckTracker.Core.Entities;

public class User
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string? InviteTokenHash { get; set; }
    public DateTime? InviteExpiresAt { get; set; }

    public List<Membership> Memberships { get; set; } = new();
}