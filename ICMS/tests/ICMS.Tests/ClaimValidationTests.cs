using ICMS.Core.Entities;
using ICMS.Core.Services;
using Xunit;

namespace ICMS.Tests;

public class ClaimValidationTests
{
    private static Policy CreatePolicyP200(int ownerId = 10, decimal remainingLimit = 20000m) => new()
    {
        Id = 1,
        PolicyNumber = "P-200",
        UserId = ownerId,
        TotalLimit = 20000m,
        RemainingLimit = remainingLimit,
        StartDate = new DateTime(2026, 1, 1),
        EndDate = new DateTime(2026, 12, 31),
        IsActive = true
    };

    private static Claim CreateValidClaim(int userId = 10, decimal amount = 5000m) => new()
    {
        Id = 100,
        PolicyId = 1,
        UserId = userId,
        ClaimReference = "CLM-001",
        IncidentDate = new DateTime(2026, 6, 15),
        ClaimAmount = amount,
        SupportingDocumentName = "receipt.pdf",
        SupportingDocumentBlobPath = "evidence/sub1/receipt.pdf"
    };

    [Fact]
    public void SampleScenario_P200_5000WithReceipt_IsEligible()
    {
        var policy = CreatePolicyP200();
        var claim = CreateValidClaim(amount: 5000m);

        var result = ClaimBusinessValidator.ValidateForSubmission(claim, policy, 10, duplicateReferenceExists: false);

        Assert.True(result.IsEligible);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void SampleScenario_P200_25000ExceedsRemaining20000_IsRejected()
    {
        var policy = CreatePolicyP200(remainingLimit: 20000m);
        var claim = CreateValidClaim(amount: 25000m);

        var result = ClaimBusinessValidator.ValidateForSubmission(claim, policy, 10, duplicateReferenceExists: false);

        Assert.False(result.IsEligible);
        Assert.Contains("exceeds remaining coverage limit", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PolicyBelongingToAnotherUser_IsRejected()
    {
        var policy = CreatePolicyP200(ownerId: 99);
        var claim = CreateValidClaim(userId: 10);

        var result = ClaimBusinessValidator.ValidateForSubmission(claim, policy, 10, duplicateReferenceExists: false);

        Assert.False(result.IsEligible);
        Assert.Contains("does not belong to the claimant", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void IncidentDateOutsideCoverageWindow_IsRejected()
    {
        var policy = CreatePolicyP200();
        var claim = CreateValidClaim();
        claim.IncidentDate = new DateTime(2027, 2, 1);

        var result = ClaimBusinessValidator.ValidateForSubmission(claim, policy, 10, duplicateReferenceExists: false);

        Assert.False(result.IsEligible);
        Assert.Contains("outside policy coverage period", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MissingSupportingDocument_IsRejected()
    {
        var policy = CreatePolicyP200();
        var claim = CreateValidClaim();
        claim.SupportingDocumentName = null;
        claim.SupportingDocumentBlobPath = null;

        var result = ClaimBusinessValidator.ValidateForSubmission(claim, policy, 10, duplicateReferenceExists: false);

        Assert.False(result.IsEligible);
        Assert.Contains("supporting receipt or evidence document is required", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DuplicateClaimReferencePerPolicy_IsRejected()
    {
        var policy = CreatePolicyP200();
        var claim = CreateValidClaim();

        var result = ClaimBusinessValidator.ValidateForSubmission(claim, policy, 10, duplicateReferenceExists: true);

        Assert.False(result.IsEligible);
        Assert.Contains("already exists for policy", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-250)]
    public void NonPositiveClaimAmount_IsRejected(decimal invalidAmount)
    {
        var policy = CreatePolicyP200();
        var claim = CreateValidClaim(amount: invalidAmount);

        var result = ClaimBusinessValidator.ValidateForSubmission(claim, policy, 10, duplicateReferenceExists: false);

        Assert.False(result.IsEligible);
        Assert.Contains("greater than zero", result.Reason, StringComparison.OrdinalIgnoreCase);
    }
}
