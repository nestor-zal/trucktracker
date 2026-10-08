using Microsoft.EntityFrameworkCore;
using TruckTracker.Core.Entities;
using TruckTracker.Data;

namespace TruckTracker.API.Security;

public record IssuedRefreshToken(string Token, DateTime ExpiresAt);

public class RefreshTokenService(AppDbContext db, IConfiguration config)
{
    private TimeSpan Lifetime => TimeSpan.FromDays(config.GetValue("Jwt:RefreshTokenDays", 30));

    // a token used again within this window is treated as a double-tap from the same app, not as theft
    public TimeSpan ReuseGrace => TimeSpan.FromSeconds(config.GetValue("Jwt:RefreshReuseGraceSeconds", 10));

    // same generator and hash as the invite tokens: 32 random bytes, only the SHA-256 hash is stored
    public async Task<IssuedRefreshToken> IssueAsync(int membershipId, Guid? familyId = null)
    {
        var token = InviteTokens.Generate();

        var entity = new RefreshToken
        {
            TokenHash = InviteTokens.Hash(token),
            FamilyId = familyId ?? Guid.NewGuid(),
            MembershipId = membershipId,
            ExpiresAt = DateTime.UtcNow + Lifetime
        };

        db.RefreshTokens.Add(entity);
        await db.SaveChangesAsync();

        return new IssuedRefreshToken(token, entity.ExpiresAt);
    }

    // marks a token as used, in one atomic update. False means another request used or revoked it first.
    public async Task<bool> TryUseAsync(int id)
    {
        var now = DateTime.UtcNow;

        var updated = await db.RefreshTokens
            .Where(t => t.Id == id && t.UsedAt == null && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, (DateTime?)now));

        return updated == 1;
    }

    public async Task RevokeFamilyAsync(Guid familyId)
    {
        var now = DateTime.UtcNow;

        await db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTime?)now));
    }

    public async Task RevokeAllForMembershipAsync(int membershipId)
    {
        var now = DateTime.UtcNow;

        await db.RefreshTokens
            .Where(t => t.MembershipId == membershipId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTime?)now));
    }
}
