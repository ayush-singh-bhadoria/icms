using ICMS.Core.Entities;
using ICMS.Core.Models;

namespace ICMS.Web.Services;

public interface IClaimSubmissionOrchestrator
{
    Task<ClaimProcessingOutcome> SubmitClaimAsync(
        Claim claim,
        IFormFile? supportingDocument,
        string actorEmail,
        string? responseNote = null,
        CancellationToken cancellationToken = default);
}
