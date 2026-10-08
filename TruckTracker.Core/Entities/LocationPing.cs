namespace TruckTracker.Core.Entities;

public class LocationPing
{
    public long Id { get; set; }

    public int TruckId { get; set; }
    public Truck Truck { get; set; } = null!;

    public int DriverMembershipId { get; set; }
    public Membership DriverMembership { get; set; } = null!;

    public int? DeliveryId { get; set; }
    public Delivery? Delivery { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double? SpeedKph { get; set; }
    public double? HeadingDeg { get; set; }
    public double? AccuracyM { get; set; }

    public DateTime RecordedAt { get; set; }   // when the phone took the reading
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
}