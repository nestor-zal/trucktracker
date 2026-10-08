namespace TruckTracker.Core.Entities;

// A long-lived token that swaps for a new access token. Only its SHA-256 hash is stored.
// Every use rotates it: the token is marked used and a new one in the same family replaces it.
public class RefreshToken
{
    public int Id { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    // all tokens that came from one sign-in; if a used token shows up again, the whole family is revoked
    public Guid FamilyId { get; set; }

    public int MembershipId { get; set; }
    public Membership Membership { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }      // set when it was swapped for a new token
    public DateTime? RevokedAt { get; set; }   // set by logout, by a removed user, or by reuse detection
}
