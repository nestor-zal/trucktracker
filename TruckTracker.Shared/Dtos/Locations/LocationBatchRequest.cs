namespace TruckTracker.Shared.Dtos.Locations;

public record LocationBatchRequest(List<LocationPingRequest> Pings);