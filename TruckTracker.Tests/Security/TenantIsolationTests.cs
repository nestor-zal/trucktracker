using System.Net;
using System.Net.Http.Json;
using TruckTracker.Shared.Dtos.Assignments;
using TruckTracker.Shared.Dtos.Auth;
using TruckTracker.Shared.Dtos.Deliveries;
using TruckTracker.Shared.Dtos.Locations;
using TruckTracker.Shared.Dtos.Trucks;
using TruckTracker.Shared.Dtos.Users;
using TruckTracker.Shared.Enums;
using TruckTracker.Tests.Infrastructure;

namespace TruckTracker.Tests.Security;

// Company B signs in and tries to read or change company A's data using A's real ids.
// Every attempt must fail with 404 (the data looks like it does not exist) or 403.
public class TenantIsolationTests
{
    // two companies with trucks, drivers, a delivery and a location ping, built once for all tests in this class
    private sealed record Scenario(
        TestUser OwnerA, TestUser DriverA, TruckResponse TruckA, AssignmentResponse AssignmentA, DeliveryResponse DeliveryA,
        TestUser OwnerB, TestUser DriverB, TruckResponse TruckB, DeliveryResponse DeliveryB);

    private static readonly Lazy<Task<Scenario>> Shared = new(Build);

    private static async Task<Scenario> Build()
    {
        var ownerA = await TestApi.RegisterCompanyAsync("Company A");
        var truckA = await TestApi.CreateTruckAsync(ownerA);
        var driverA = await TestApi.InviteAsync(ownerA, UserRole.Driver);
        var assignmentA = await TestApi.AssignTruckAsync(ownerA, truckA.Id, driverA.MembershipId);
        var deliveryA = await TestApi.CreateDeliveryAsync(ownerA);

        var assign = await ownerA.Client.PostJsonAsync($"/deliveries/{deliveryA.Id}/assign", new AssignDeliveryRequest(driverA.MembershipId, null));
        await assign.ShouldBe(HttpStatusCode.OK, "assign delivery A");

        // positions are only accepted while the driver is carrying a delivery
        var pickedUp = await driverA.Client.PostJsonAsync($"/deliveries/{deliveryA.Id}/status", new UpdateDeliveryStatusRequest(DeliveryStatus.PickedUp));
        await pickedUp.ShouldBe(HttpStatusCode.OK, "pick up delivery A");

        var ping = await driverA.Client.PostJsonAsync(
            "/locations",
            new LocationBatchRequest([new LocationPingRequest(45.5, -73.5, DateTime.UtcNow.AddSeconds(-5), null, null, null)]));
        await ping.ShouldBe(HttpStatusCode.OK, "driver A ping");

        var ownerB = await TestApi.RegisterCompanyAsync("Company B");
        var truckB = await TestApi.CreateTruckAsync(ownerB);
        var driverB = await TestApi.InviteAsync(ownerB, UserRole.Driver);
        await TestApi.AssignTruckAsync(ownerB, truckB.Id, driverB.MembershipId);
        var deliveryB = await TestApi.CreateDeliveryAsync(ownerB);

        return new Scenario(ownerA, driverA, truckA, assignmentA, deliveryA, ownerB, driverB, truckB, deliveryB);
    }

    [Fact]
    public async Task Company_A_can_see_its_own_data()
    {
        // a sanity check: the 404s in the other tests mean something only if A really can see this data
        var s = await Shared.Value;

        await (await s.OwnerA.Client.GetAsync($"/trucks/{s.TruckA.Id}")).ShouldBe(HttpStatusCode.OK);
        await (await s.OwnerA.Client.GetAsync($"/deliveries/{s.DeliveryA.Id}")).ShouldBe(HttpStatusCode.OK);

        var latest = await s.OwnerA.Client.GetFromJsonAsync<List<TruckLocationResponse>>("/locations/latest", Json.Options);
        Assert.Single(latest!);
    }

    [Fact]
    public async Task Company_B_cannot_read_or_change_company_A_trucks()
    {
        var s = await Shared.Value;
        var b = s.OwnerB.Client;
        var changed = new TruckRequest("HACK" + TestApi.Unique(), null, null, null, null, null, null);

        await (await b.GetAsync($"/trucks/{s.TruckA.Id}")).ShouldBe(HttpStatusCode.NotFound);
        await (await b.PutJsonAsync($"/trucks/{s.TruckA.Id}", changed)).ShouldBe(HttpStatusCode.NotFound);
        await (await b.DeleteAsync($"/trucks/{s.TruckA.Id}")).ShouldBe(HttpStatusCode.NotFound);

        var list = await b.GetFromJsonAsync<List<TruckResponse>>("/trucks", Json.Options);
        Assert.DoesNotContain(list!, t => t.Id == s.TruckA.Id);
        Assert.Contains(list!, t => t.Id == s.TruckB.Id);
    }

    [Fact]
    public async Task Company_B_cannot_read_or_change_company_A_deliveries()
    {
        var s = await Shared.Value;
        var b = s.OwnerB.Client;
        var changed = new DeliveryRequest("Hacked pickup", "Hacked drop-off", null, null, null, null, null);

        await (await b.GetAsync($"/deliveries/{s.DeliveryA.Id}")).ShouldBe(HttpStatusCode.NotFound);
        await (await b.PutJsonAsync($"/deliveries/{s.DeliveryA.Id}", changed)).ShouldBe(HttpStatusCode.NotFound);
        await (await b.PostJsonAsync($"/deliveries/{s.DeliveryA.Id}/status", new UpdateDeliveryStatusRequest(DeliveryStatus.Cancelled)))
            .ShouldBe(HttpStatusCode.NotFound);
        await (await b.PostJsonAsync($"/deliveries/{s.DeliveryA.Id}/assign", new AssignDeliveryRequest(s.DriverB.MembershipId, s.TruckB.Id)))
            .ShouldBe(HttpStatusCode.NotFound);

        var list = await b.GetFromJsonAsync<List<DeliveryResponse>>("/deliveries", Json.Options);
        Assert.DoesNotContain(list!, d => d.Id == s.DeliveryA.Id);
        Assert.Contains(list!, d => d.Id == s.DeliveryB.Id);
    }

    [Fact]
    public async Task Company_B_cannot_mix_its_own_delivery_with_company_A_drivers_or_trucks()
    {
        var s = await Shared.Value;
        var b = s.OwnerB.Client;

        // B's delivery, A's driver
        await (await b.PostJsonAsync($"/deliveries/{s.DeliveryB.Id}/assign", new AssignDeliveryRequest(s.DriverA.MembershipId, null)))
            .ShouldBe(HttpStatusCode.NotFound);

        // B's delivery, B's driver, A's truck
        await (await b.PostJsonAsync($"/deliveries/{s.DeliveryB.Id}/assign", new AssignDeliveryRequest(s.DriverB.MembershipId, s.TruckA.Id)))
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Company_B_cannot_use_or_end_company_A_assignments()
    {
        var s = await Shared.Value;
        var b = s.OwnerB.Client;

        // A's truck with B's driver, and B's truck with A's driver
        await (await b.PostJsonAsync("/assignments", new AssignmentRequest(s.TruckA.Id, s.DriverB.MembershipId, true)))
            .ShouldBe(HttpStatusCode.NotFound);
        await (await b.PostJsonAsync("/assignments", new AssignmentRequest(s.TruckB.Id, s.DriverA.MembershipId, true)))
            .ShouldBe(HttpStatusCode.NotFound);

        await (await b.PostAsync($"/assignments/{s.AssignmentA.Id}/end", null)).ShouldBe(HttpStatusCode.NotFound);

        var list = await b.GetFromJsonAsync<List<AssignmentResponse>>("/assignments?activeOnly=false", Json.Options);
        Assert.DoesNotContain(list!, a => a.Id == s.AssignmentA.Id);
    }

    [Fact]
    public async Task Company_B_cannot_see_or_manage_company_A_users()
    {
        var s = await Shared.Value;
        var b = s.OwnerB.Client;

        await (await b.PutJsonAsync($"/users/{s.DriverA.MembershipId}/role", new UpdateUserRoleRequest(UserRole.Dispatcher)))
            .ShouldBe(HttpStatusCode.NotFound);
        await (await b.PostAsync($"/users/{s.DriverA.MembershipId}/reactivate", null)).ShouldBe(HttpStatusCode.NotFound);
        await (await b.DeleteAsync($"/users/{s.DriverA.MembershipId}")).ShouldBe(HttpStatusCode.NotFound);

        var list = await b.GetFromJsonAsync<List<UserResponse>>("/users", Json.Options);
        Assert.DoesNotContain(list!, u => u.UserId == s.DriverA.UserId || u.UserId == s.OwnerA.UserId);
        Assert.Contains(list!, u => u.UserId == s.DriverB.UserId);
    }

    [Fact]
    public async Task Company_B_cannot_see_company_A_locations()
    {
        var s = await Shared.Value;
        var b = s.OwnerB.Client;

        var latest = await b.GetFromJsonAsync<List<TruckLocationResponse>>("/locations/latest", Json.Options);
        Assert.DoesNotContain(latest!, l => l.TruckId == s.TruckA.Id);

        await (await b.GetAsync($"/locations/history?truckId={s.TruckA.Id}")).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Company_B_cannot_switch_into_company_A()
    {
        var s = await Shared.Value;

        await (await s.OwnerB.Client.PostJsonAsync("/auth/switch-company", new SwitchCompanyRequest(s.OwnerA.CompanyId)))
            .ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_driver_only_sees_their_own_truck_and_deliveries()
    {
        var s = await Shared.Value;

        var trucks = await s.DriverA.Client.GetFromJsonAsync<List<TruckResponse>>("/trucks", Json.Options);
        Assert.Equal(new[] { s.TruckA.Id }, trucks!.Select(t => t.Id).ToArray());

        var deliveries = await s.DriverA.Client.GetFromJsonAsync<List<DeliveryResponse>>("/deliveries", Json.Options);
        Assert.Equal(new[] { s.DeliveryA.Id }, deliveries!.Select(d => d.Id).ToArray());

        await (await s.DriverA.Client.GetAsync($"/trucks/{s.TruckB.Id}")).ShouldBe(HttpStatusCode.NotFound);
        await (await s.DriverA.Client.GetAsync($"/deliveries/{s.DeliveryB.Id}")).ShouldBe(HttpStatusCode.NotFound);
    }
}
