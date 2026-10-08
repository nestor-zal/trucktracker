namespace TruckTracker.Core.Entities;

public class TruckAssignment
{
    public int Id { get; set; }

    public int TruckId { get; set; }
    public Truck Truck { get; set; } = null!;

    public int MembershipId { get; set; }   // the driver
    public Membership Membership { get; set; } = null!;

    public bool IsPrimary { get; set; } = true;
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }   // null = currently assigned
}