using System.Net;
using System.Net.Http.Json;
using TruckTracker.Shared.Dtos.Deliveries;
using TruckTracker.Shared.Dtos.Locations;
using TruckTracker.Shared.Enums;
using TruckTracker.Tests.Infrastructure;

namespace TruckTracker.Tests.Security;

// Rules for the GPS pings: only during a delivery, GPS jumps are dropped, speed is filled in, the delivery keeps a summary.
public class LocationTests
{
    private sealed record UploadResult(int Accepted, int Duplicates, int Rejected);

    private sealed record Setup(TestUser Owner, TestUser Driver, int TruckId, DeliveryResponse Delivery);

    // a company with one driver on one truck and a delivery assigned to that driver (not picked up yet)
    private static async Task<Setup> NewDriverWithDeliveryAsync()
    {
        var owner = await TestApi.RegisterCompanyAsync();
        var truck = await TestApi.CreateTruckAsync(owner);
        var driver = await TestApi.InviteAsync(owner, UserRole.Driver);
        await TestApi.AssignTruckAsync(owner, truck.Id, driver.MembershipId);
        var delivery = await TestApi.CreateDeliveryAsync(owner);

        var assign = await owner.Client.PostJsonAsync($"/deliveries/{delivery.Id}/assign", new AssignDeliveryRequest(driver.MembershipId, null));
        await assign.ShouldBe(HttpStatusCode.OK, "assign delivery");

        return new Setup(owner, driver, truck.Id, delivery);
    }

    private static async Task SetStatusAsync(Setup s, DeliveryStatus status)
    {
        var response = await s.Driver.Client.PostJsonAsync($"/deliveries/{s.Delivery.Id}/status", new UpdateDeliveryStatusRequest(status));
        await response.ShouldBe(HttpStatusCode.OK, $"set {status}");
    }

    private static LocationPingRequest Ping(double lat, double lon, int secondsAgo, double? speed = null) =>
        new(lat, lon, DateTime.UtcNow.AddSeconds(-secondsAgo), speed, null, null);

    private static Task<HttpResponseMessage> Upload(Setup s, params LocationPingRequest[] pings) =>
        s.Driver.Client.PostJsonAsync("/locations", new LocationBatchRequest([.. pings]));

    [Fact]
    public async Task Positions_are_refused_until_the_driver_has_picked_up_a_delivery()
    {
        var s = await NewDriverWithDeliveryAsync();

        await (await Upload(s, Ping(45.5, -73.5, 5))).ShouldBe(HttpStatusCode.Conflict);

        await SetStatusAsync(s, DeliveryStatus.PickedUp);
        await (await Upload(s, Ping(45.5, -73.5, 5))).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Positions_are_refused_again_once_the_delivery_is_delivered()
    {
        var s = await NewDriverWithDeliveryAsync();
        await SetStatusAsync(s, DeliveryStatus.PickedUp);
        await SetStatusAsync(s, DeliveryStatus.Delivered);

        await (await Upload(s, Ping(45.5, -73.5, 5))).ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Speed_is_worked_out_from_the_previous_position_when_the_phone_sends_none()
    {
        var s = await NewDriverWithDeliveryAsync();
        await SetStatusAsync(s, DeliveryStatus.PickedUp);

        // 0.009 degrees of latitude is about 1 km, covered in 60 seconds: about 60 km/h
        var response = await Upload(s, Ping(45.500, -73.5, 120), Ping(45.509, -73.5, 60));
        await response.ShouldBe(HttpStatusCode.OK);

        var latest = await s.Owner.Client.GetFromJsonAsync<List<TruckLocationResponse>>("/locations/latest", Json.Options);
        var speed = Assert.Single(latest!).SpeedKph;

        Assert.NotNull(speed);
        Assert.InRange(speed.Value, 57, 63);
    }

    [Fact]
    public async Task A_speed_sent_by_the_phone_is_kept()
    {
        var s = await NewDriverWithDeliveryAsync();
        await SetStatusAsync(s, DeliveryStatus.PickedUp);

        await (await Upload(s, Ping(45.500, -73.5, 120, 80), Ping(45.509, -73.5, 60, 80))).ShouldBe(HttpStatusCode.OK);

        var latest = await s.Owner.Client.GetFromJsonAsync<List<TruckLocationResponse>>("/locations/latest", Json.Options);
        Assert.Equal(80, Assert.Single(latest!).SpeedKph);
    }

    [Fact]
    public async Task An_impossible_jump_is_dropped_and_the_rest_of_the_batch_is_kept()
    {
        var s = await NewDriverWithDeliveryAsync();
        await SetStatusAsync(s, DeliveryStatus.PickedUp);

        // Montreal, then Toronto one minute later (about 500 km): the second ping can't be real
        var response = await Upload(s, Ping(45.5017, -73.5673, 120), Ping(43.6532, -79.3832, 60), Ping(45.5100, -73.5673, 30));
        await response.ShouldBe(HttpStatusCode.OK);

        var result = await response.ReadAsync<UploadResult>();
        Assert.Equal(2, result.Accepted);
        Assert.Equal(1, result.Rejected);

        var latest = await s.Owner.Client.GetFromJsonAsync<List<TruckLocationResponse>>("/locations/latest", Json.Options);
        Assert.InRange(Assert.Single(latest!).Latitude, 45.5, 45.6);
    }

    [Fact]
    public async Task The_trail_returns_the_route_driven_in_order_and_only_to_the_same_company()
    {
        var s = await NewDriverWithDeliveryAsync();
        await SetStatusAsync(s, DeliveryStatus.PickedUp);
        await (await Upload(s, Ping(45.518, -73.5, 60), Ping(45.500, -73.5, 180), Ping(45.509, -73.5, 120))).ShouldBe(HttpStatusCode.OK);

        var trail = await s.Owner.Client.GetFromJsonAsync<List<LocationPointResponse>>($"/locations/trail?deliveryId={s.Delivery.Id}", Json.Options);
        Assert.Equal([45.500, 45.509, 45.518], trail!.Select(p => p.Latitude));

        var other = await TestApi.RegisterCompanyAsync();
        await (await other.Client.GetAsync($"/locations/trail?deliveryId={s.Delivery.Id}")).ShouldBe(HttpStatusCode.NotFound);
        await (await s.Driver.Client.GetAsync($"/locations/trail?deliveryId={s.Delivery.Id}")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delivering_stores_the_distance_and_where_the_truck_ended_up()
    {
        var s = await NewDriverWithDeliveryAsync();
        await SetStatusAsync(s, DeliveryStatus.PickedUp);

        // three positions, each about 1 km after the last
        await (await Upload(s, Ping(45.500, -73.5, 180), Ping(45.509, -73.5, 120), Ping(45.518, -73.5, 60))).ShouldBe(HttpStatusCode.OK);
        await SetStatusAsync(s, DeliveryStatus.Delivered);

        var delivery = await s.Owner.Client.GetFromJsonAsync<DeliveryResponse>($"/deliveries/{s.Delivery.Id}", Json.Options);

        Assert.NotNull(delivery!.DistanceKm);
        Assert.InRange(delivery.DistanceKm.Value, 1.9, 2.1);
        Assert.Equal(45.518, delivery.ArrivalLatitude);
        Assert.Equal(-73.5, delivery.ArrivalLongitude);
    }
}
