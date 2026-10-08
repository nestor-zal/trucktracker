namespace TruckTracker.Shared.Dtos.Deliveries;

public record AssignDeliveryRequest(int DriverMembershipId, int? TruckId);