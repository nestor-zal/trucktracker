using Microsoft.EntityFrameworkCore;
using TruckTracker.Core.Entities;

namespace TruckTracker.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Truck> Trucks => Set<Truck>();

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

            // at most one owner per company
            entity.HasIndex(m => m.CompanyId)
                .IsUnique()
                .HasFilter("\"IsOwner\" = true");
        });

        modelBuilder.Entity<Truck>(entity =>
        {
            entity.Property(t => t.Status).HasConversion<string>();
            entity.Property(t => t.PlateNumber).HasMaxLength(20);
            entity.Property(t => t.Vin).HasMaxLength(17);
            entity.HasIndex(t => new { t.CompanyId, t.PlateNumber }).IsUnique();
        });
    }
}