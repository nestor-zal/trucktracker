using TruckTracker.Shared.Enums;

namespace TruckTracker.Core.Entities;

public class Membership
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int CompanyId { get; set; }
    public Company Company { get; set; } = null!;

    public UserRole Role { get; set; }
    public bool IsOwner { get; set; }
    public bool IsActive { get; set; } = true;
}