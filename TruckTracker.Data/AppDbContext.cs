using Microsoft.EntityFrameworkCore;
using TruckTracker.Core.Entities;

namespace TruckTracker.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Membership> Memberships => Set<Membership>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<Membership>(entity =>
        {
            entity.Property(m => m.Role).HasConversion<string>();
            entity.HasIndex(m => new { m.UserId, m.CompanyId }).IsUnique();
        });
    }
}