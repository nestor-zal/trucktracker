using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Trucks;

public record TruckRequest(
    string PlateNumber,
    string? Vin,
    int? CapacityKg,
    int? HeightCm,
    int? LengthCm,
    int? WidthCm,
    Dictionary<string, string>? CustomFields,
    TruckStatus Status = TruckStatus.Available);