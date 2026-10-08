using System.ComponentModel.DataAnnotations;
using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Trucks;

public record TruckRequest(
    [Required, MaxLength(20)] string PlateNumber,
    [MaxLength(17)] string? Vin,
    int? CapacityKg,
    int? HeightCm,
    int? LengthCm,
    int? WidthCm,
    Dictionary<string, string>? CustomFields,
    TruckStatus Status = TruckStatus.Available);
