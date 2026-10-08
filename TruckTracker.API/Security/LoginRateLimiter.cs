using System.Threading.RateLimiting;

namespace TruckTracker.API.Security;

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string Refresh = "refresh";
}

// limits login attempts per email address (10 per 15 minutes by default), so one account
// cannot be hammered from many IP addresses. The per-IP limit is the "auth" policy in Program.cs.
public sealed class LoginRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter;

    public LoginRateLimiter(IConfiguration configuration)
    {
        var attempts = configuration.GetValue("RateLimiting:LoginAttemptsPerEmail", 10);

        _limiter = PartitionedRateLimiter.Create<string, string>(email =>
            RateLimitPartition.GetFixedWindowLimiter(email, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = attempts,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0
            }));
    }

    public bool TryAcquire(string email)
    {
        using var lease = _limiter.AttemptAcquire(email);
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
