using System.Data;
using ICMS.Core.Data;
using ICMS.Core.Entities;
using ICMS.Core.Enums;
using ICMS.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Core.Services;

/// <summary>
/// Shared transactional & idempotent claim processing service used by both ICMS.Web and ICMS.Functions.
/// </summary>
public class ClaimProcessingService
{
    private readonly IcmsDbContext _db;

    public ClaimProcessingService(IcmsDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Validates a submitted claim request payload against Azure SQL master data idempotently.
    /// Routes valid requests to PendingReview and invalid requests to Rejected with reason.
    /// </summary>
    public async Task<ClaimProcessingOutcome> ProcessSubmittedClaimAsync(
        ClaimRequestPayload payload,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(payload.SubmissionId))
        {
            return new ClaimProcessingOutcome
            {
                ClaimId = payload.ClaimId,
                IsEligible = false,
                Status = ClaimStatus.Rejected.ToString(),
                Reason = "SubmissionId is required for idempotent claim processing.",
                Message = "Missing submission identifier."
            };
        }

        await using var tx = await BeginSerializableTransactionIfRelationalAsync(cancellationToken);

        // Idempotency guard: if this exact SubmissionId was already validated by the pipeline, return stored result.
        var existingAudit = await _db.ClaimAuditLogs
            .AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.SubmissionId == payload.SubmissionId &&
                     (a.Action == "PipelineValidated" || a.Action == "PipelineRejected"),
                cancellationToken);

        var claim = await _db.Claims
            .Include(c => c.Policy)
            .Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == payload.ClaimId, cancellationToken);

        if (claim is null)
        {
            return new ClaimProcessingOutcome
            {
                ClaimId = payload.ClaimId,
                SubmissionId = payload.SubmissionId,
                IsEligible = false,
                Status = ClaimStatus.Rejected.ToString(),
                Reason = $"Claim #{payload.ClaimId} was not found.",
                Message = "Claim record missing."
            };
        }

        if (existingAudit is not null)
        {
            return new ClaimProcessingOutcome
            {
                ClaimId = claim.Id,
                SubmissionId = payload.SubmissionId,
                AlreadyProcessed = true,
                IsEligible = claim.ProcessingStatus == ProcessingStatus.ValidatedEligible ||
                             claim.ProcessingStatus == ProcessingStatus.Completed,
                Status = claim.Status.ToString(),
                Reason = claim.DecisionReason ?? string.Empty,
                Message = "Duplicate delivery ignored (idempotent processing)."
            };
        }

        var duplicateRefExists = await _db.Claims.AnyAsync(
            c => c.PolicyId == claim.PolicyId &&
                 c.Id != claim.Id &&
                 c.ClaimReference == claim.ClaimReference,
            cancellationToken);

        var validation = ClaimBusinessValidator.ValidateForSubmission(
            claim,
            claim.Policy,
            claim.UserId,
            duplicateRefExists);

        var recipientEmail = claim.User?.Email ?? payload.ClaimantEmail;

        if (validation.IsEligible)
        {
            claim.Status = ClaimStatus.PendingReview;
            claim.ProcessingStatus = ProcessingStatus.ValidatedEligible;
            claim.DecisionReason = validation.Reason;
            claim.UpdatedAtUtc = DateTime.UtcNow;

            _db.ClaimAuditLogs.Add(new ClaimAuditLog
            {
                ClaimId = claim.Id,
                SubmissionId = payload.SubmissionId,
                Action = "PipelineValidated",
                ActorEmail = "azure-pipeline@icms.local",
                Notes = validation.Reason
            });

            _db.NotificationLogs.Add(new NotificationLog
            {
                ClaimId = claim.Id,
                RecipientEmail = recipientEmail,
                Subject = $"Claim {claim.ClaimReference} Passed Automated Validation",
                Message = $"Your claim of {claim.ClaimAmount:N2} under policy {claim.Policy?.PolicyNumber} passed validation and is now Pending Review.",
                Channel = "LogicApp"
            });
        }
        else
        {
            claim.Status = ClaimStatus.Rejected;
            claim.ProcessingStatus = ProcessingStatus.ValidationRejected;
            claim.DecisionReason = validation.Reason;
            claim.ApprovedAmount = 0m;
            claim.ReviewedAtUtc = DateTime.UtcNow;
            claim.UpdatedAtUtc = DateTime.UtcNow;

            _db.ClaimAuditLogs.Add(new ClaimAuditLog
            {
                ClaimId = claim.Id,
                SubmissionId = payload.SubmissionId,
                Action = "PipelineRejected",
                ActorEmail = "azure-pipeline@icms.local",
                Notes = validation.Reason
            });

            _db.NotificationLogs.Add(new NotificationLog
            {
                ClaimId = claim.Id,
                RecipientEmail = recipientEmail,
                Subject = $"Claim {claim.ClaimReference} Rejected During Validation",
                Message = $"Your claim under policy {claim.Policy?.PolicyNumber} was rejected: {validation.Reason}",
                Channel = "LogicApp"
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        if (tx is not null)
        {
            await tx.CommitAsync(cancellationToken);
        }

        return new ClaimProcessingOutcome
        {
            ClaimId = claim.Id,
            SubmissionId = payload.SubmissionId,
            IsEligible = validation.IsEligible,
            AlreadyProcessed = false,
            Status = claim.Status.ToString(),
            Reason = validation.Reason,
            Message = validation.IsEligible
                ? $"Claim {claim.ClaimReference} validated and moved to Pending Review."
                : $"Claim {claim.ClaimReference} rejected: {validation.Reason}"
        };
    }

    /// <summary>
    /// Atomically rechecks available policy coverage and deducts approved amount in one transaction.
    /// </summary>
    public async Task<ClaimDecisionOutcome> ApproveClaimAsync(
        int claimId,
        decimal approvedAmount,
        string? reason,
        string actorEmail,
        CancellationToken cancellationToken = default)
    {
        if (approvedAmount <= 0)
        {
            return ClaimDecisionOutcome.Fail("Approved amount must be greater than zero.");
        }

        await using var tx = await BeginSerializableTransactionIfRelationalAsync(cancellationToken);

        var claim = await _db.Claims
            .Include(c => c.Policy)
            .Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == claimId, cancellationToken);

        if (claim is null)
        {
            return ClaimDecisionOutcome.Fail("Claim not found.");
        }

        if (claim.Status is not (ClaimStatus.PendingReview or ClaimStatus.Submitted))
        {
            return ClaimDecisionOutcome.Fail($"Claim cannot be approved from current status '{claim.Status}'.");
        }

        if (approvedAmount > claim.ClaimAmount)
        {
            return ClaimDecisionOutcome.Fail($"Approved amount ({approvedAmount:N2}) cannot exceed claimed amount ({claim.ClaimAmount:N2}).");
        }

        var policy = claim.Policy;
        if (policy is null || !policy.IsActive)
        {
            return ClaimDecisionOutcome.Fail("Associated policy is missing or inactive.");
        }

        // Recheck remaining coverage inside the transaction before deducting
        if (approvedAmount > policy.RemainingLimit)
        {
            return ClaimDecisionOutcome.Fail(
                $"Insufficient remaining coverage. Requested approval {approvedAmount:N2}, remaining limit {policy.RemainingLimit:N2}.");
        }

        policy.RemainingLimit -= approvedAmount;
        claim.ApprovedAmount = approvedAmount;
        claim.Status = ClaimStatus.Approved;
        claim.ProcessingStatus = ProcessingStatus.Completed;
        claim.DecisionReason = string.IsNullOrWhiteSpace(reason) ? "Approved by Claims Admin." : reason.Trim();
        claim.ReviewedAtUtc = DateTime.UtcNow;
        claim.UpdatedAtUtc = DateTime.UtcNow;

        _db.ClaimAuditLogs.Add(new ClaimAuditLog
        {
            ClaimId = claim.Id,
            SubmissionId = claim.SubmissionId,
            Action = "Approved",
            ActorEmail = actorEmail,
            Notes = $"Approved {approvedAmount:N2}. Remaining limit on {policy.PolicyNumber}: {policy.RemainingLimit:N2}. {claim.DecisionReason}"
        });

        _db.NotificationLogs.Add(new NotificationLog
        {
            ClaimId = claim.Id,
            RecipientEmail = claim.User?.Email ?? "claimant@icms.local",
            Subject = $"Claim {claim.ClaimReference} Approved ({approvedAmount:N2})",
            Message = $"Your claim under policy {policy.PolicyNumber} has been approved for {approvedAmount:N2}. Remaining coverage: {policy.RemainingLimit:N2}.",
            Channel = "Portal"
        });

        await _db.SaveChangesAsync(cancellationToken);
        if (tx is not null)
        {
            await tx.CommitAsync(cancellationToken);
        }

        return ClaimDecisionOutcome.Ok(
            $"Claim {claim.ClaimReference} approved for {approvedAmount:N2}. Remaining limit on {policy.PolicyNumber} is now {policy.RemainingLimit:N2}.");
    }

    public async Task<ClaimDecisionOutcome> RejectClaimAsync(
        int claimId,
        string reason,
        string actorEmail,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return ClaimDecisionOutcome.Fail("A rejection reason is required.");
        }

        var claim = await _db.Claims
            .Include(c => c.Policy)
            .Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == claimId, cancellationToken);

        if (claim is null)
        {
            return ClaimDecisionOutcome.Fail("Claim not found.");
        }

        if (claim.Status is not (ClaimStatus.PendingReview or ClaimStatus.Submitted or ClaimStatus.CorrectionRequested))
        {
            return ClaimDecisionOutcome.Fail($"Claim cannot be rejected from status '{claim.Status}'.");
        }

        claim.Status = ClaimStatus.Rejected;
        claim.ProcessingStatus = ProcessingStatus.Completed;
        claim.ApprovedAmount = 0m;
        claim.DecisionReason = reason.Trim();
        claim.ReviewedAtUtc = DateTime.UtcNow;
        claim.UpdatedAtUtc = DateTime.UtcNow;

        _db.ClaimAuditLogs.Add(new ClaimAuditLog
        {
            ClaimId = claim.Id,
            SubmissionId = claim.SubmissionId,
            Action = "Rejected",
            ActorEmail = actorEmail,
            Notes = claim.DecisionReason
        });

        _db.NotificationLogs.Add(new NotificationLog
        {
            ClaimId = claim.Id,
            RecipientEmail = claim.User?.Email ?? "claimant@icms.local",
            Subject = $"Claim {claim.ClaimReference} Rejected",
            Message = $"Your claim under policy {claim.Policy?.PolicyNumber} was rejected. Reason: {claim.DecisionReason}",
            Channel = "Portal"
        });

        await _db.SaveChangesAsync(cancellationToken);
        return ClaimDecisionOutcome.Ok($"Claim {claim.ClaimReference} rejected.");
    }

    public async Task<ClaimDecisionOutcome> RequestCorrectionAsync(
        int claimId,
        string correctionNote,
        string actorEmail,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(correctionNote))
        {
            return ClaimDecisionOutcome.Fail("Please specify what needs to be corrected.");
        }

        var claim = await _db.Claims
            .Include(c => c.Policy)
            .Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == claimId, cancellationToken);

        if (claim is null)
        {
            return ClaimDecisionOutcome.Fail("Claim not found.");
        }

        if (claim.Status is not (ClaimStatus.PendingReview or ClaimStatus.Submitted))
        {
            return ClaimDecisionOutcome.Fail($"Cannot request corrections from status '{claim.Status}'.");
        }

        claim.Status = ClaimStatus.CorrectionRequested;
        claim.CorrectionRequestNote = correctionNote.Trim();
        claim.UpdatedAtUtc = DateTime.UtcNow;

        _db.ClaimAuditLogs.Add(new ClaimAuditLog
        {
            ClaimId = claim.Id,
            SubmissionId = claim.SubmissionId,
            Action = "CorrectionRequested",
            ActorEmail = actorEmail,
            Notes = claim.CorrectionRequestNote
        });

        _db.NotificationLogs.Add(new NotificationLog
        {
            ClaimId = claim.Id,
            RecipientEmail = claim.User?.Email ?? "claimant@icms.local",
            Subject = $"Action Required: Corrected Document Requested for {claim.ClaimReference}",
            Message = $"Claims Admin requested a corrected document for claim {claim.ClaimReference}: {claim.CorrectionRequestNote}",
            Channel = "Portal"
        });

        await _db.SaveChangesAsync(cancellationToken);
        return ClaimDecisionOutcome.Ok($"Requested corrected documents for claim {claim.ClaimReference}.");
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginSerializableTransactionIfRelationalAsync(
        CancellationToken cancellationToken)
    {
        if (_db.Database.IsRelational())
        {
            return await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        }

        return null;
    }
}
