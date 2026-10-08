using TruckTracker.Shared.Enums;

namespace TruckTracker.Core.Entities;

public class Delivery
{
    public int Id { get; set; }
    public string? Reference { get; set; }
    public string PickupAddress { get; set; } = string.Empty;
    public string DropoffAddress { get; set; } = string.Empty;
    public DateTime? PickupAt { get; set; }
    public DateTime? DropoffAt { get; set; }
    public string? Notes { get; set; }
    public int? WeightKg { get; set; }
    public DeliveryStatus Status { get; set; } = DeliveryStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PickedUpAt { get; set; }
    public DateTime? DeliveredAt { get; set; }

    public int CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    // the delivery stores its own truck and driver, so history survives later assignment changes
    public int? TruckId { get; set; }
    public Truck? Truck { get; set; }

    public int? DriverMembershipId { get; set; }
    public Membership? DriverMembership { get; set; }
}