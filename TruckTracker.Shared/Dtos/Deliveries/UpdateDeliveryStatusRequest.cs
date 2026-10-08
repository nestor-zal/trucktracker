using TruckTracker.Shared.Enums;

namespace TruckTracker.Shared.Dtos.Deliveries;

public record UpdateDeliveryStatusRequest(DeliveryStatus Status);