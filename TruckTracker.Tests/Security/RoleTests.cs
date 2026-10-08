using System.Net;
using TruckTracker.Shared.Dtos.Deliveries;
using TruckTracker.Shared.Dtos.Locations;
using TruckTracker.Shared.Dtos.Trucks;
using TruckTracker.Shared.Dtos.Users;
using TruckTracker.Shared.Enums;
using TruckTracker.Tests.Infrastructure;

namespace TruckTracker.Tests.Security;

// What each role is not allowed to do. All of these must return 403, not 404, because the endpoint exists.
public class RoleTests
{
    [Fact]
    public async Task A_driver_cannot_manage_trucks_deliveries_users_or_read_locations()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var truck = await TestApi.CreateTruckAsync(owner);
        var driver = await TestApi.InviteAsync(owner, UserRole.Driver);
        var c = driver.Client;

        await (await c.PostJsonAsync("/trucks", new TruckRequest("D" + TestApi.Unique(), null, null, null, null, null, null)))
            .ShouldBe(HttpStatusCode.Forbidden);
        await (await c.DeleteAsync($"/trucks/{truck.Id}")).ShouldBe(HttpStatusCode.Forbidden);
        await (await c.PostJsonAsync("/deliveries", new DeliveryRequest("a", "b", null, null, null, null, null)))
            .ShouldBe(HttpStatusCode.Forbidden);
        await (await c.GetAsync("/users")).ShouldBe(HttpStatusCode.Forbidden);
        await (await c.GetAsync("/assignments")).ShouldBe(HttpStatusCode.Forbidden);
        await (await c.GetAsync("/locations/latest")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_dispatcher_cannot_manage_users_or_delete_trucks()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var truck = await TestApi.CreateTruckAsync(owner);
        var dispatcher = await TestApi.InviteAsync(owner, UserRole.Dispatcher);
        var c = dispatcher.Client;

        await (await c.GetAsync("/users")).ShouldBe(HttpStatusCode.Forbidden);
        await (await c.DeleteAsync($"/trucks/{truck.Id}")).ShouldBe(HttpStatusCode.Forbidden);

        // but a dispatcher can create trucks
        await (await c.PostJsonAsync("/trucks", new TruckRequest("DSP" + TestApi.Unique(), null, null, null, null, null, null)))
            .ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Only_the_owner_can_create_an_admin()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var secondAdmin = await TestApi.InviteAsync(owner, UserRole.Admin);

        await (await secondAdmin.Client.PostJsonAsync(
                "/users", new CreateUserRequest("Nope", $"nope-{TestApi.Unique()}@example.com", UserRole.Admin)))
            .ShouldBe(HttpStatusCode.Forbidden);

        // the second admin can still create a driver
        await (await secondAdmin.Client.PostJsonAsync(
                "/users", new CreateUserRequest("Eli", $"eli-{TestApi.Unique()}@example.com", UserRole.Driver)))
            .ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Only_a_driver_can_post_locations()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var ping = new LocationBatchRequest([new LocationPingRequest(45.5, -73.5, DateTime.UtcNow.AddSeconds(-5), null, null, null)]);

        await (await owner.Client.PostJsonAsync("/locations", ping)).ShouldBe(HttpStatusCode.Forbidden);
    }
}
