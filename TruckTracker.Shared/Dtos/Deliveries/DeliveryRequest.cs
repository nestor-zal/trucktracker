namespace TruckTracker.Shared.Dtos.Deliveries;

public record DeliveryRequest(
    string PickupAddress,
    string DropoffAddress,
    DateTime? PickupAt,
    DateTime? DropoffAt,
    string? Reference,
    string? Notes,
    int? WeightKg);