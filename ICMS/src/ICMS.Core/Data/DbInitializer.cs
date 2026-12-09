using ICMS.Core.Entities;
using ICMS.Core.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Core.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IcmsDbContext db, CancellationToken cancellationToken = default)
    {
        if (await db.Users.AnyAsync(cancellationToken))
        {
            return;
        }

        var hasher = new PasswordHasher<AppUser>();

        var admin = new AppUser
        {
            FullName = "Priya Sharma (Claims Admin)",
            Email = "admin@icms.local",
            Role = UserRole.ClaimsAdmin,
            IsActive = true
        };
        admin.PasswordHash = hasher.HashPassword(admin, "Admin@123");

        var policyholder = new AppUser
        {
            FullName = "Arjun Verma",
            Email = "arjun@icms.local",
            Role = UserRole.Policyholder,
            IsActive = true
        };
        policyholder.PasswordHash = hasher.HashPassword(policyholder, "Policy@123");

        var secondHolder = new AppUser
        {
            FullName = "Neha Kulkarni",
            Email = "neha@icms.local",
            Role = UserRole.Policyholder,
            IsActive = true
        };
        secondHolder.PasswordHash = hasher.HashPassword(secondHolder, "Policy@123");

        db.Users.AddRange(admin, policyholder, secondHolder);
        await db.SaveChangesAsync(cancellationToken);

        var healthType = new PolicyType
        {
            Code = "HLT-STD",
            Name = "Health Reimbursement Plan",
            Description = "Covers outpatient consultations, diagnostics, and hospitalization receipts.",
            DefaultCoverageLimit = 20000m,
            IsActive = true
        };

        var travelType = new PolicyType
        {
            Code = "TRV-PRO",
            Name = "Travel Medical & Baggage Plan",
            Description = "Covers medical emergencies and baggage delay reimbursements.",
            DefaultCoverageLimit = 15000m,
            IsActive = true
        };

        db.PolicyTypes.AddRange(healthType, travelType);
        await db.SaveChangesAsync(cancellationToken);

        // Sample test scenario from requirements:
        // Policy P-200, remaining limit 20,000 -> claim 5,000 eligible; claim 25,000 rejected.
        var p200 = new Policy
        {
            PolicyNumber = "P-200",
            PolicyTypeId = healthType.Id,
            UserId = policyholder.Id,
            TotalLimit = 20000m,
            RemainingLimit = 20000m,
            StartDate = DateTime.UtcNow.Date.AddMonths(-6),
            EndDate = DateTime.UtcNow.Date.AddMonths(6),
            IsActive = true
        };

        var p201 = new Policy
        {
            PolicyNumber = "P-201",
            PolicyTypeId = travelType.Id,
            UserId = policyholder.Id,
            TotalLimit = 15000m,
            RemainingLimit = 15000m,
            StartDate = DateTime.UtcNow.Date.AddMonths(-2),
            EndDate = DateTime.UtcNow.Date.AddMonths(10),
            IsActive = true
        };

        var p300 = new Policy
        {
            PolicyNumber = "P-300",
            PolicyTypeId = healthType.Id,
            UserId = secondHolder.Id,
            TotalLimit = 50000m,
            RemainingLimit = 50000m,
            StartDate = DateTime.UtcNow.Date.AddMonths(-3),
            EndDate = DateTime.UtcNow.Date.AddMonths(9),
            IsActive = true
        };

        db.Policies.AddRange(p200, p201, p300);
        await db.SaveChangesAsync(cancellationToken);
    }
}
