using System.Net;
using TruckTracker.Shared.Dtos.Auth;
using TruckTracker.Shared.Dtos.Users;
using TruckTracker.Shared.Enums;
using TruckTracker.Tests.Infrastructure;

namespace TruckTracker.Tests.Security;

// An admin can add someone with just a name, email and role; the new person then enters the rest of their details.
public class InviteNameTests
{
    private static async Task<InviteResponse> InviteWithoutNameAsync(TestUser admin)
    {
        var email = $"noname-{TestApi.Unique()}@example.com";
        var response = await admin.Client.PostJsonAsync("/users", new CreateUserRequest("Dana", email, UserRole.Driver));
        await response.ShouldBe(HttpStatusCode.Created, "invite without a name");
        return await response.ReadAsync<InviteResponse>();
    }

    [Fact]
    public async Task Accepting_an_invite_without_details_needs_the_person_to_give_them()
    {
        var admin = await TestApi.RegisterCompanyAsync();
        var invite = await InviteWithoutNameAsync(admin);
        var client = await TestApi.NewClientAsync();

        var info = await client.PostJsonAsync("/auth/invite-info", new InviteInfoRequest(invite.InviteToken));
        await info.ShouldBe(HttpStatusCode.OK);
        Assert.True((await info.ReadAsync<InviteInfoResponse>()).NeedsProfile);

        await (await client.PostJsonAsync("/auth/accept-invite", new AcceptInviteRequest(invite.InviteToken, TestApi.Password)))
            .ShouldBe(HttpStatusCode.BadRequest);

        var accepted = await client.PostJsonAsync(
            "/auth/accept-invite", new AcceptInviteRequest(invite.InviteToken, TestApi.Password, "Dana Driver", "514-555-0111", "D7654321"));
        await accepted.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_invite_with_every_detail_only_needs_a_password()
    {
        var admin = await TestApi.RegisterCompanyAsync();
        var invite = await TestApi.InviteRawAsync(admin, UserRole.Driver);
        var client = await TestApi.NewClientAsync();

        var info = await client.PostJsonAsync("/auth/invite-info", new InviteInfoRequest(invite.InviteToken));
        Assert.False((await info.ReadAsync<InviteInfoResponse>()).NeedsProfile);

        await (await client.PostJsonAsync("/auth/accept-invite", new AcceptInviteRequest(invite.InviteToken, TestApi.Password)))
            .ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Invite_info_rejects_an_unknown_token()
    {
        var client = await TestApi.NewClientAsync();

        await (await client.PostJsonAsync("/auth/invite-info", new InviteInfoRequest("not-a-real-token")))
            .ShouldBe(HttpStatusCode.BadRequest);
    }
}
