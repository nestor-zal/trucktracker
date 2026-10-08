using TruckTracker.Core.Security;

namespace TruckTracker.Data.Security;

// "Enhanced" BCrypt pre-hashes the password with SHA-384, so passwords longer than 72 bytes
// are not silently truncated. Hashes made with the plain BCrypt methods do not verify.
public class BcryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 12;

    private static readonly string DummyHash =
        BCrypt.Net.BCrypt.EnhancedHashPassword("timing-equalizer-password", WorkFactor);

    public string Hash(string password) => BCrypt.Net.BCrypt.EnhancedHashPassword(password, WorkFactor);

    public bool Verify(string password, string hash) => BCrypt.Net.BCrypt.EnhancedVerify(password, hash);

    public void VerifyDummy(string password) => BCrypt.Net.BCrypt.EnhancedVerify(password, DummyHash);
}
