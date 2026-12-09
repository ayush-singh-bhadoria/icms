using System.Text.Json;
using ICMS.Core.Data;
using ICMS.Core.Entities;
using ICMS.Core.Enums;
using ICMS.Core.Models;
using ICMS.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Services;

public sealed class ClaimSubmissionOrchestrator : IClaimSubmissionOrchestrator
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly IcmsDbContext _db;
    private readonly IBlobStorageService _blobStorage;
    private readonly ClaimProcessingService _processingService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ClaimSubmissionOrchestrator> _logger;

    public ClaimSubmissionOrchestrator(
        IcmsDbContext db,
        IBlobStorageService blobStorage,
        ClaimProcessingService processingService,
        IConfiguration configuration,
        ILogger<ClaimSubmissionOrchestrator> logger)
    {
        _db = db;
        _blobStorage = blobStorage;
        _processingService = processingService;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<ClaimProcessingOutcome> SubmitClaimAsync(
        Claim claim,
        IFormFile? supportingDocument,
        string actorEmail,
        string? responseNote = null,
        CancellationToken cancellationToken = default)
    {
        var policy = await _db.Policies.FirstOrDefaultAsync(p => p.Id == claim.PolicyId, cancellationToken);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == claim.UserId, cancellationToken);

        var submissionId = Guid.NewGuid().ToString("N");
        claim.SubmissionId = submissionId;
        claim.SubmittedAtUtc = DateTime.UtcNow;
        claim.UpdatedAtUtc = DateTime.UtcNow;
        claim.Status = ClaimStatus.Submitted;
        claim.ProcessingStatus = ProcessingStatus.Queued;

        if (!string.IsNullOrWhiteSpace(responseNote))
        {
            claim.PolicyholderResponseNote = responseNote.Trim();
            claim.CorrectionRequestNote = null;
        }

        if (supportingDocument is not null && supportingDocument.Length > 0)
        {
            var safeFileName = Path.GetFileName(supportingDocument.FileName);
            var evidencePath = $"evidence/{submissionId}/{safeFileName}";

            await using var stream = supportingDocument.OpenReadStream();
            await _blobStorage.UploadBytesAsync(
                evidencePath,
                stream,
                supportingDocument.ContentType,
                cancellationToken);

            claim.SupportingDocumentName = safeFileName;
            claim.SupportingDocumentBlobPath = evidencePath;
        }

        var payload = new ClaimRequestPayload
        {
            SubmissionId = submissionId,
            ClaimId = claim.Id,
            PolicyId = claim.PolicyId,
            PolicyNumber = policy?.PolicyNumber ?? string.Empty,
            UserId = claim.UserId,
            ClaimantEmail = user?.Email ?? actorEmail,
            ClaimReference = claim.ClaimReference,
            IncidentDate = claim.IncidentDate,
            ClaimAmount = claim.ClaimAmount,
            SupportingDocumentName = claim.SupportingDocumentName,
            SupportingDocumentBlobPath = claim.SupportingDocumentBlobPath,
            SubmittedAtUtc = claim.SubmittedAtUtc.Value
        };

        var requestJsonPath = $"requests/{submissionId}.json";
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        await _blobStorage.UploadJsonAsync(requestJsonPath, json, cancellationToken);

        claim.RequestJsonBlobPath = requestJsonPath;

        _db.ClaimAuditLogs.Add(new ClaimAuditLog
        {
            ClaimId = claim.Id,
            SubmissionId = submissionId,
            Action = "SubmittedToBlob",
            ActorEmail = actorEmail,
            Notes = $"Uploaded request JSON ({requestJsonPath}) and evidence ({claim.SupportingDocumentBlobPath ?? "none"})."
        });

        await _db.SaveChangesAsync(cancellationToken);

        var pipelineMode = _configuration["AzurePipeline:Mode"] ?? "LocalSimulation";
        if (string.Equals(pipelineMode, "AzureEventGrid", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation(
                "Claim {ClaimId} (Submission {SubmissionId}) uploaded to Azure Blob. Awaiting Event Grid -> Logic App -> Function processing.",
                claim.Id,
                submissionId);

            return new ClaimProcessingOutcome
            {
                ClaimId = claim.Id,
                SubmissionId = submissionId,
                IsEligible = true,
                Status = ClaimStatus.Submitted.ToString(),
                Message = $"Claim submitted (Submission ID: {submissionId}). Event Grid & Logic App validation is in progress."
            };
        }

        // Local simulation mirrors Event Grid -> Logic App -> Azure Function -> SQL + Notification
        return await _processingService.ProcessSubmittedClaimAsync(payload, cancellationToken);
    }
}
