using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Deliveries;

public record DeliveryResponse(
    int Id,
    string? Reference,
    string PickupAddress,
    string DropoffAddress,
    DateTime? PickupAt,
    DateTime? DropoffAt,
    string? Notes,
    int? WeightKg,
    DeliveryStatus Status,
    int? TruckId,
    string? PlateNumber,
    int? DriverMembershipId,
    string? DriverName,
    DateTime CreatedAt,
    DateTime? PickedUpAt,
    DateTime? DeliveredAt,
    double? DistanceKm = null,
    double? ArrivalLatitude = null,
    double? ArrivalLongitude = null);