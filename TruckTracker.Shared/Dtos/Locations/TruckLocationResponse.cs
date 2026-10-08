using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Locations;

public record TruckLocationResponse(
    int TruckId,
    string PlateNumber,
    double Latitude,
    double Longitude,
    double? SpeedKph,
    double? HeadingDeg,
    double? AccuracyM,
    DateTime RecordedAt,
    int DriverMembershipId,
    string DriverName,
    int? DeliveryId,
    string? DeliveryReference,
    DeliveryStatus? DeliveryStatus);