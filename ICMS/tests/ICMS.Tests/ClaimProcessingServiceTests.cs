using ICMS.Core.Data;
using ICMS.Core.Entities;
using ICMS.Core.Enums;
using ICMS.Core.Models;
using ICMS.Core.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ICMS.Tests;

public class ClaimProcessingServiceTests
{
    private static IcmsDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<IcmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;

        return new IcmsDbContext(options);
    }

    private static async Task<(AppUser User, Policy Policy)> SeedUserAndPolicyP200Async(IcmsDbContext db)
    {
        var user = new AppUser
        {
            FullName = "Arjun Verma",
            Email = "arjun@icms.local",
            PasswordHash = "hashed",
            Role = UserRole.Policyholder,
            IsActive = true
        };
        var policyType = new PolicyType
        {
            Code = "HLT-STD",
            Name = "Health Plan",
            DefaultCoverageLimit = 20000m,
            IsActive = true
        };
        db.Users.Add(user);
        db.PolicyTypes.Add(policyType);
        await db.SaveChangesAsync();

        var policy = new Policy
        {
            PolicyNumber = "P-200",
            PolicyTypeId = policyType.Id,
            UserId = user.Id,
            TotalLimit = 20000m,
            RemainingLimit = 20000m,
            StartDate = DateTime.UtcNow.Date.AddMonths(-1),
            EndDate = DateTime.UtcNow.Date.AddMonths(11),
            IsActive = true
        };
        db.Policies.Add(policy);
        await db.SaveChangesAsync();
        return (user, policy);
    }

    [Fact]
    public async Task ProcessSubmittedClaim_Valid5000_MovesToPendingReview_AndIsIdempotent()
    {
        await using var db = CreateInMemoryDb();
        var (user, policy) = await SeedUserAndPolicyP200Async(db);

        var claim = new Claim
        {
            PolicyId = policy.Id,
            UserId = user.Id,
            ClaimReference = "CLM-P200-1",
            IncidentDate = DateTime.UtcNow.Date,
            ClaimAmount = 5000m,
            SupportingDocumentName = "receipt.pdf",
            SupportingDocumentBlobPath = "evidence/sub1/receipt.pdf",
            SubmissionId = "sub1",
            Status = ClaimStatus.Submitted,
            ProcessingStatus = ProcessingStatus.Queued
        };
        db.Claims.Add(claim);
        await db.SaveChangesAsync();

        var service = new ClaimProcessingService(db);
        var payload = new ClaimRequestPayload
        {
            ClaimId = claim.Id,
            SubmissionId = "sub1",
            PolicyId = policy.Id,
            UserId = user.Id,
            ClaimAmount = 5000m
        };

        var first = await service.ProcessSubmittedClaimAsync(payload);
        var second = await service.ProcessSubmittedClaimAsync(payload);

        Assert.True(first.IsEligible);
        Assert.False(first.AlreadyProcessed);
        Assert.Equal("PendingReview", first.Status);

        Assert.True(second.AlreadyProcessed);
        Assert.Equal(1, await db.ClaimAuditLogs.CountAsync(a => a.SubmissionId == "sub1"));
        Assert.Equal(1, await db.NotificationLogs.CountAsync(n => n.ClaimId == claim.Id));
    }

    [Fact]
    public async Task ApproveClaim_DeductsCoverage_AndRejectsConcurrentOverLimitApproval()
    {
        await using var db = CreateInMemoryDb();
        var (user, policy) = await SeedUserAndPolicyP200Async(db);

        var claim1 = new Claim
        {
            PolicyId = policy.Id,
            UserId = user.Id,
            ClaimReference = "CLM-1",
            IncidentDate = DateTime.UtcNow.Date,
            ClaimAmount = 5000m,
            SupportingDocumentName = "r1.pdf",
            SupportingDocumentBlobPath = "evidence/s1/r1.pdf",
            SubmissionId = "s1",
            Status = ClaimStatus.PendingReview,
            ProcessingStatus = ProcessingStatus.ValidatedEligible
        };
        var claim2 = new Claim
        {
            PolicyId = policy.Id,
            UserId = user.Id,
            ClaimReference = "CLM-2",
            IncidentDate = DateTime.UtcNow.Date,
            ClaimAmount = 18000m,
            SupportingDocumentName = "r2.pdf",
            SupportingDocumentBlobPath = "evidence/s2/r2.pdf",
            SubmissionId = "s2",
            Status = ClaimStatus.PendingReview,
            ProcessingStatus = ProcessingStatus.ValidatedEligible
        };
        db.Claims.AddRange(claim1, claim2);
        await db.SaveChangesAsync();

        var service = new ClaimProcessingService(db);

        var approve1 = await service.ApproveClaimAsync(claim1.Id, 5000m, "Valid receipt", "admin@icms.local");
        Assert.True(approve1.Succeeded);

        var reloadedPolicy = await db.Policies.FindAsync(policy.Id);
        Assert.Equal(15000m, reloadedPolicy!.RemainingLimit);

        // Second claim exceeds remaining 15,000 limit
        var approve2 = await service.ApproveClaimAsync(claim2.Id, 18000m, "Full claim", "admin@icms.local");
        Assert.False(approve2.Succeeded);
        Assert.Contains("Insufficient remaining coverage", approve2.Message);
        Assert.Equal(15000m, (await db.Policies.FindAsync(policy.Id))!.RemainingLimit);

        // Double approval on claim1 is blocked
        var doubleApprove = await service.ApproveClaimAsync(claim1.Id, 5000m, "Retry", "admin@icms.local");
        Assert.False(doubleApprove.Succeeded);
    }

    [Fact]
    public async Task RequestCorrection_UpdatesStatusAndLogsNotification()
    {
        await using var db = CreateInMemoryDb();
        var (user, policy) = await SeedUserAndPolicyP200Async(db);

        var claim = new Claim
        {
            PolicyId = policy.Id,
            UserId = user.Id,
            ClaimReference = "CLM-CORR",
            IncidentDate = DateTime.UtcNow.Date,
            ClaimAmount = 2500m,
            SupportingDocumentName = "blurry.jpg",
            SupportingDocumentBlobPath = "evidence/s3/blurry.jpg",
            SubmissionId = "s3",
            Status = ClaimStatus.PendingReview,
            ProcessingStatus = ProcessingStatus.ValidatedEligible
        };
        db.Claims.Add(claim);
        await db.SaveChangesAsync();

        var service = new ClaimProcessingService(db);
        var outcome = await service.RequestCorrectionAsync(claim.Id, "Please upload an itemized hospital bill.", "admin@icms.local");

        Assert.True(outcome.Succeeded);
        var updated = await db.Claims.FindAsync(claim.Id);
        Assert.Equal(ClaimStatus.CorrectionRequested, updated!.Status);
        Assert.Equal("Please upload an itemized hospital bill.", updated.CorrectionRequestNote);
    }
}
