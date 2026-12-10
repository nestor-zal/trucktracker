using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TruckTracker.Shared.Dtos.Assignments;
using TruckTracker.Shared.Dtos.Auth;
using TruckTracker.Shared.Dtos.Deliveries;
using TruckTracker.Shared.Dtos.Trucks;
using TruckTracker.Shared.Dtos.Users;
using TruckTracker.Shared.Enums;

namespace TruckTracker.Tests.Infrastructure;

// a signed-in user: the client already sends their token
public sealed class TestUser
{
    public required HttpClient Client { get; init; }
    public required int UserId { get; init; }
    public required int CompanyId { get; init; }
    public required int MembershipId { get; init; }
    public required string Email { get; init; }
    public required UserRole Role { get; init; }
    public string RefreshToken { get; init; } = string.Empty;
}

public static class TestApi
{
    public const string Password = "Passw0rd-for-tests";

    // unique names, so tests never collide in the shared database
    public static string Unique() => Guid.NewGuid().ToString("N")[..10];

    public static async Task<HttpClient> NewClientAsync()
    {
        WebApplicationFactory<Program> factory = await ApiHost.GetAsync();
        return factory.CreateClient();
    }

    // a new company with its owner (an Admin)
    public static async Task<TestUser> RegisterCompanyAsync(string? companyName = null)
    {
        var id = Unique();
        var email = $"owner-{id}@example.com";
        var client = await NewClientAsync();

        var registered = await client.PostJsonAsync(
            "/auth/register",
            new RegisterRequest(companyName ?? $"Company {id}", $"Owner {id}", email, Password));
        await registered.ShouldBe(HttpStatusCode.Accepted, "register");
        await ConfirmEmailAsync(client, email);

        var response = await client.PostJsonAsync("/auth/login", new LoginRequest(email, Password));
        await response.ShouldBe(HttpStatusCode.OK, "login");

        var auth = await response.ReadAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);

        var users = await client.GetFromJsonAsync<List<UserResponse>>("/users", Json.Options);
        var membershipId = users!.Single(u => u.UserId == auth.UserId).MembershipId;

        return new TestUser
        {
            Client = client,
            UserId = auth.UserId,
            CompanyId = auth.CompanyId,
            MembershipId = membershipId,
            Email = email,
            Role = UserRole.Admin,
            RefreshToken = auth.RefreshToken
        };
    }

    // opens the link of the newest confirmation email that was sent to this address
    public static async Task ConfirmEmailAsync(HttpClient client, string email)
    {
        var message = CapturingEmailSender.Instance.SentTo(email).Last();
        var response = await client.PostJsonAsync(
            "/auth/verify-email", new VerifyEmailRequest(CapturingEmailSender.TokenIn(message)));
        await response.ShouldBe(HttpStatusCode.NoContent, "confirm email");
    }

    // invites someone but does not accept the invite: they can't sign in yet
    public static async Task<InviteResponse> InviteRawAsync(TestUser admin, UserRole role)
    {
        var id = Unique();
        var email = $"{role}-{id}@example.com".ToLowerInvariant();

        var response = await admin.Client.PostJsonAsync("/users", new CreateUserRequest($"{role} {id}", email, role, "514-555-0100", "D1234567"));
        await response.ShouldBe(HttpStatusCode.Created, "invite user");

        return await response.ReadAsync<InviteResponse>();
    }

    // invites someone and accepts the invite, so they are signed in
    public static async Task<TestUser> InviteAsync(TestUser admin, UserRole role)
    {
        var invite = await InviteRawAsync(admin, role);
        var client = await NewClientAsync();

        var response = await client.PostJsonAsync("/auth/accept-invite", new AcceptInviteRequest(invite.InviteToken, Password));
        await response.ShouldBe(HttpStatusCode.OK, "accept invite");

        var auth = await response.ReadAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);

        return new TestUser
        {
            Client = client,
            UserId = auth.UserId,
            CompanyId = auth.CompanyId,
            MembershipId = invite.MembershipId,
            Email = invite.Email,
            Role = role,
            RefreshToken = auth.RefreshToken
        };
    }

    public static async Task<TruckResponse> CreateTruckAsync(TestUser user)
    {
        var plate = "T" + Unique();
        var response = await user.Client.PostJsonAsync("/trucks", new TruckRequest(plate, null, 10000, null, null, null, null));
        await response.ShouldBe(HttpStatusCode.Created, "create truck");
        return await response.ReadAsync<TruckResponse>();
    }

    public static async Task<DeliveryResponse> CreateDeliveryAsync(TestUser user)
    {
        var response = await user.Client.PostJsonAsync(
            "/deliveries",
            new DeliveryRequest("1 Main St, Montreal", "2 Main St, Ottawa", null, null, null, null, null));
        await response.ShouldBe(HttpStatusCode.Created, "create delivery");
        return await response.ReadAsync<DeliveryResponse>();
    }

    public static async Task<AssignmentResponse> AssignTruckAsync(TestUser user, int truckId, int membershipId)
    {
        var response = await user.Client.PostJsonAsync("/assignments", new AssignmentRequest(truckId, membershipId, true));
        await response.ShouldBe(HttpStatusCode.Created, "assign truck");
        return await response.ReadAsync<AssignmentResponse>();
    }
}
