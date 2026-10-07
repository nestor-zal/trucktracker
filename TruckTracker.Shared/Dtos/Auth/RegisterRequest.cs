namespace TruckTracker.Shared.Dtos.Auth;

public record RegisterRequest(string CompanyName, string FullName, string Email, string Password);