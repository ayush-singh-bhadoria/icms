using ICMS.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Core.Data;

public class IcmsDbContext : DbContext
{
    public IcmsDbContext(DbContextOptions<IcmsDbContext> options) : base(options)
    {
    }

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<PolicyType> PolicyTypes => Set<PolicyType>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<ClaimAuditLog> ClaimAuditLogs => Set<ClaimAuditLog>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.Role).HasConversion<string>().HasMaxLength(30);
        });

        modelBuilder.Entity<PolicyType>(entity =>
        {
            entity.HasIndex(pt => pt.Code).IsUnique();
            entity.Property(pt => pt.DefaultCoverageLimit).HasPrecision(18, 2);
        });

        modelBuilder.Entity<Policy>(entity =>
        {
            entity.HasIndex(p => p.PolicyNumber).IsUnique();
            entity.Property(p => p.TotalLimit).HasPrecision(18, 2);
            entity.Property(p => p.RemainingLimit).HasPrecision(18, 2);
            entity.Property(p => p.RowVersion).IsRowVersion();

            entity.HasOne(p => p.PolicyType)
                .WithMany(pt => pt.Policies)
                .HasForeignKey(p => p.PolicyTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(p => p.User)
                .WithMany(u => u.Policies)
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Claim>(entity =>
        {
            entity.HasIndex(c => new { c.PolicyId, c.ClaimReference }).IsUnique();
            entity.HasIndex(c => c.SubmissionId);
            entity.Property(c => c.ClaimAmount).HasPrecision(18, 2);
            entity.Property(c => c.ApprovedAmount).HasPrecision(18, 2);
            entity.Property(c => c.Status).HasConversion<string>().HasMaxLength(30);
            entity.Property(c => c.ProcessingStatus).HasConversion<string>().HasMaxLength(30);
            entity.Property(c => c.RowVersion).IsRowVersion();

            entity.HasOne(c => c.Policy)
                .WithMany(p => p.Claims)
                .HasForeignKey(c => c.PolicyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.User)
                .WithMany(u => u.Claims)
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClaimAuditLog>(entity =>
        {
            entity.HasIndex(a => a.SubmissionId);
            entity.HasOne(a => a.Claim)
                .WithMany(c => c.AuditLogs)
                .HasForeignKey(a => a.ClaimId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NotificationLog>(entity =>
        {
            entity.HasOne(n => n.Claim)
                .WithMany(c => c.Notifications)
                .HasForeignKey(n => n.ClaimId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
