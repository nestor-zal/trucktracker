using System.ComponentModel.DataAnnotations;

namespace TruckTracker.Shared.Dtos.Deliveries;

public record DeliveryRequest(
    [Required, MaxLength(300)] string PickupAddress,
    [Required, MaxLength(300)] string DropoffAddress,
    DateTime? PickupAt,
    DateTime? DropoffAt,
    [MaxLength(50)] string? Reference,
    [MaxLength(1000)] string? Notes,
    int? WeightKg);
