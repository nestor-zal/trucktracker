namespace TruckTracker.Core.Security;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);

    // spends the same time as Verify, for logins where the user does not exist
    void VerifyDummy(string password);
}
