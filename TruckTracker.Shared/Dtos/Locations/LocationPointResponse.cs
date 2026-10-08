namespace TruckTracker.Shared.Dtos.Locations;

public record LocationPointResponse(
    double Latitude,
    double Longitude,
    double? SpeedKph,
    double? HeadingDeg,
    DateTime RecordedAt,
    int? DeliveryId);