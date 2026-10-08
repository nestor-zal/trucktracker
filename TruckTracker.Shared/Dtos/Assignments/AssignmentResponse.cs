namespace TruckTracker.Shared.Dtos.Assignments;

public record AssignmentResponse(
    int Id,
    int TruckId,
    string PlateNumber,
    int MembershipId,
    string DriverName,
    bool IsPrimary,
    DateTime StartedAt,
    DateTime? EndedAt);