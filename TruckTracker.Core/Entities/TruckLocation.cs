namespace TruckTracker.Core.Entities;

public class TruckLocation
{
    public int TruckId { get; set; }   // primary key: one row per truck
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

    public DateTime RecordedAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}