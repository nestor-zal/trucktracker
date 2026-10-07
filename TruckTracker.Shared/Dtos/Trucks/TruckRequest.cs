using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Trucks;

public record TruckRequest(
    string PlateNumber,
    string? Vin,
    int? CapacityKg,
    TruckStatus Status = TruckStatus.Available);