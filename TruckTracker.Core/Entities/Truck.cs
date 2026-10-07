using TruckTracker.Shared.Enums;

namespace TruckTracker.Core.Entities;

public class Truck
{
    public int Id { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string? Vin { get; set; }
    public int? CapacityKg { get; set; }
    public TruckStatus Status { get; set; } = TruckStatus.Available;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int CompanyId { get; set; }
    public Company Company { get; set; } = null!;
}