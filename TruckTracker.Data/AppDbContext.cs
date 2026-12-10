using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using TruckTracker.Core.Entities;

namespace TruckTracker.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Truck> Trucks => Set<Truck>();
    public DbSet<TruckAssignment> TruckAssignments => Set<TruckAssignment>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<LocationPing> LocationPings => Set<LocationPing>();
    public DbSet<TruckLocation> TruckLocations => Set<TruckLocation>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
            entity.HasIndex(u => u.InviteTokenHash).IsUnique();
            entity.HasIndex(u => u.EmailVerificationTokenHash).IsUnique();

            // the database default only matters once: users that exist when the column is added count as verified.
            // New users are always saved with an explicit value.
            entity.Property(u => u.EmailVerified).HasDefaultValue(true).ValueGeneratedNever();
        });

        modelBuilder.Entity<Membership>(entity =>
        {
            entity.Property(m => m.Role).HasConversion<string>();
            entity.HasIndex(m => new { m.UserId, m.CompanyId }).IsUnique();

            entity.Property(m => m.IsActive).HasDefaultValue(true).ValueGeneratedNever();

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

            entity.Property(t => t.CustomFields)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null)
                         ?? new Dictionary<string, string>())
                .HasColumnType("jsonb")
                .HasDefaultValueSql("'{}'::jsonb")
                .Metadata.SetValueComparer(new ValueComparer<Dictionary<string, string>>(
                    (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null).GetHashCode(),
                    v => new Dictionary<string, string>(v)));
        });

        modelBuilder.Entity<TruckAssignment>(entity =>
        {
            entity.HasOne(a => a.Truck).WithMany()
                .HasForeignKey(a => a.TruckId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(a => a.Membership).WithMany()
                .HasForeignKey(a => a.MembershipId).OnDelete(DeleteBehavior.Restrict);

            // a driver has at most one active truck
            entity.HasIndex(a => a.MembershipId)
                .HasDatabaseName("IX_TruckAssignments_ActiveDriver")
                .IsUnique()
                .HasFilter("\"EndedAt\" IS NULL");

            // a truck has at most one active primary driver...
            entity.HasIndex(a => a.TruckId)
                .HasDatabaseName("IX_TruckAssignments_ActivePrimary")
                .IsUnique()
                .HasFilter("\"EndedAt\" IS NULL AND \"IsPrimary\" = true");

            // ...and at most one active co-driver
            entity.HasIndex(a => a.TruckId)
                .HasDatabaseName("IX_TruckAssignments_ActiveCoDriver")
                .IsUnique()
                .HasFilter("\"EndedAt\" IS NULL AND \"IsPrimary\" = false");
        });

        modelBuilder.Entity<Delivery>(entity =>
        {
            entity.Property(d => d.Status).HasConversion<string>();
            entity.Property(d => d.Reference).HasMaxLength(50);
            entity.Property(d => d.PickupAddress).HasMaxLength(300);
            entity.Property(d => d.DropoffAddress).HasMaxLength(300);
            entity.Property(d => d.Notes).HasMaxLength(1000);

            // deliveries are history: nothing they point to can be hard-deleted
            entity.HasOne(d => d.Company).WithMany()
                .HasForeignKey(d => d.CompanyId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(d => d.Truck).WithMany()
                .HasForeignKey(d => d.TruckId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(d => d.DriverMembership).WithMany()
                .HasForeignKey(d => d.DriverMembershipId).OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(d => new { d.CompanyId, d.Status });
            entity.HasIndex(d => d.DriverMembershipId);
        });
        
        modelBuilder.Entity<LocationPing>(entity =>
        {
            entity.HasOne(l => l.Truck).WithMany()
                .HasForeignKey(l => l.TruckId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(l => l.DriverMembership).WithMany()
                .HasForeignKey(l => l.DriverMembershipId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(l => l.Delivery).WithMany()
                .HasForeignKey(l => l.DeliveryId).OnDelete(DeleteBehavior.Restrict);

            // one ping per truck per timestamp, which makes a retried upload safe
            entity.HasIndex(l => new { l.TruckId, l.RecordedAt }).IsUnique();
            entity.HasIndex(l => l.DeliveryId);
        });

        modelBuilder.Entity<TruckLocation>(entity =>
        {
            entity.HasKey(l => l.TruckId);
            entity.Property(l => l.TruckId).ValueGeneratedNever();

            entity.HasOne(l => l.Truck).WithOne()
                .HasForeignKey<TruckLocation>(l => l.TruckId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(l => l.DriverMembership).WithMany()
                .HasForeignKey(l => l.DriverMembershipId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(l => l.Delivery).WithMany()
                .HasForeignKey(l => l.DeliveryId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            // SHA-256 as hex is 64 characters
            entity.Property(t => t.TokenHash).HasMaxLength(64);
            entity.HasIndex(t => t.TokenHash).IsUnique();
            entity.HasIndex(t => t.FamilyId);
            entity.HasIndex(t => t.MembershipId);

            // a membership with sign-ins is deactivated, never deleted
            entity.HasOne(t => t.Membership).WithMany()
                .HasForeignKey(t => t.MembershipId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}