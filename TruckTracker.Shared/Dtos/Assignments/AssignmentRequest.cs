namespace TruckTracker.Shared.Dtos.Assignments;

public record AssignmentRequest(int TruckId, int MembershipId, bool IsPrimary = true);