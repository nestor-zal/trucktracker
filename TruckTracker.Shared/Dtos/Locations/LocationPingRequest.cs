namespace TruckTracker.Shared.Dtos.Locations;

public record LocationPingRequest(
    double Latitude,
    double Longitude,
    DateTime RecordedAt,
    double? SpeedKph,
    double? HeadingDeg,
    double? AccuracyM);