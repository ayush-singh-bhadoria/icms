namespace ICMS.Core.Models;

public sealed class ClaimRequestPayload
{
    public string SubmissionId { get; set; } = string.Empty;
    public int ClaimId { get; set; }
    public int PolicyId { get; set; }
    public string PolicyNumber { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string ClaimantEmail { get; set; } = string.Empty;
    public string ClaimReference { get; set; } = string.Empty;
    public DateTime IncidentDate { get; set; }
    public decimal ClaimAmount { get; set; }
    public string? SupportingDocumentName { get; set; }
    public string? SupportingDocumentBlobPath { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
}
