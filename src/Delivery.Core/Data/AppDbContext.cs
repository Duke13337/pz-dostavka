using Delivery.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Core.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Slot> Slots => Set<Slot>();

    public DbSet<Courier> Couriers => Set<Courier>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<IpAccessEntry> IpAccessEntries => Set<IpAccessEntry>();

    public DbSet<ImportRun> ImportRuns => Set<ImportRun>();

    public DbSet<ImportIssue> ImportIssues => Set<ImportIssue>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Slot>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(20);
            e.Property(x => x.Zone).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Date);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_slots_capacity_positive", "capacity > 0");
                t.HasCheckConstraint("ck_slots_time_range", "end_time > start_time");
            });
        });

        modelBuilder.Entity<Courier>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(20);
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(30).IsRequired();
            e.Property(x => x.Transport).HasMaxLength(20).IsRequired();
            e.Property(x => x.Zone).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Zone);
            e.ToTable(t => t.HasCheckConstraint("ck_couriers_capacity_positive", "capacity > 0"));
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(20);
            e.Property(x => x.ClientName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Address).HasMaxLength(300).IsRequired();
            e.Property(x => x.Zone).HasMaxLength(50).IsRequired();
            e.Property(x => x.SlotId).HasMaxLength(20).IsRequired();
            e.Property(x => x.CourierId).HasMaxLength(20);
            e.Property(x => x.WeightKg).HasPrecision(10, 2);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.SlotId);
            e.HasIndex(x => x.CourierId);
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Slot)
                .WithMany(s => s.Orders)
                .HasForeignKey(x => x.SlotId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Courier)
                .WithMany(c => c.Orders)
                .HasForeignKey(x => x.CourierId)
                .OnDelete(DeleteBehavior.SetNull);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_orders_weight_positive", "weight_kg > 0");
                t.HasCheckConstraint("ck_orders_amount_non_negative", "amount >= 0");
            });
        });

        modelBuilder.Entity<IpAccessEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.IpAddress).HasMaxLength(45).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ClientName).HasMaxLength(200);
            e.Property(x => x.Device).HasMaxLength(200);
            e.Property(x => x.Comment).HasMaxLength(500);
            e.HasIndex(x => x.IpAddress).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_ip_access_ttl_positive", "ttl_hours IS NULL OR ttl_hours > 0"));
        });

        modelBuilder.Entity<ImportRun>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.ImportedByIp).HasMaxLength(45);
            e.Property(x => x.SheetStatsJson).HasColumnType("jsonb");
            e.HasIndex(x => x.StartedAt);
        });

        modelBuilder.Entity<ImportIssue>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Sheet).HasMaxLength(100).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(50);
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Code).HasMaxLength(64).IsRequired();
            e.Property(x => x.Message).HasMaxLength(1000).IsRequired();
            e.Property(x => x.RelatedEntityId).HasMaxLength(50);
            e.HasIndex(x => x.ImportRunId);
            e.HasIndex(x => x.Severity);
            e.HasOne(x => x.ImportRun)
                .WithMany(r => r.Issues)
                .HasForeignKey(x => x.ImportRunId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.IpAddress).HasMaxLength(45).IsRequired();
            e.Property(x => x.Role).HasMaxLength(32);
            e.Property(x => x.Method).HasMaxLength(10).IsRequired();
            e.Property(x => x.Path).HasMaxLength(500).IsRequired();
            e.Property(x => x.Action).HasMaxLength(200).IsRequired();
            e.Property(x => x.Result).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Details).HasMaxLength(2000);
            e.HasIndex(x => x.Timestamp);
            e.HasIndex(x => x.IpAddress);
            e.HasIndex(x => x.Result);
        });
    }
}
