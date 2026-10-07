using TruckTracker.Shared.Enums;

namespace TruckTracker.Core.Entities;

public class Truck
{
    public int Id { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string? Vin { get; set; }
    public int? CapacityKg { get; set; }
    public int? HeightCm { get; set; }
    public int? LengthCm { get; set; }
    public int? WidthCm { get; set; }
    public Dictionary<string, string> CustomFields { get; set; } = new();
    public TruckStatus Status { get; set; } = TruckStatus.Available;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int CompanyId { get; set; }
    public Company Company { get; set; } = null!;
}