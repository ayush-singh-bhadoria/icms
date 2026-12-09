using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ICMS.Core.Enums;

namespace ICMS.Core.Entities;

public class Claim
{
    public int Id { get; set; }

    public int PolicyId { get; set; }
    public Policy? Policy { get; set; }

    public int UserId { get; set; }
    public AppUser? User { get; set; }

    [Required, MaxLength(60)]
    public string ClaimReference { get; set; } = string.Empty;

    public DateTime IncidentDate { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal ClaimAmount { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal? ApprovedAmount { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    [MaxLength(260)]
    public string? SupportingDocumentName { get; set; }

    [MaxLength(500)]
    public string? SupportingDocumentBlobPath { get; set; }

    [MaxLength(500)]
    public string? RequestJsonBlobPath { get; set; }

    [MaxLength(64)]
    public string? SubmissionId { get; set; }

    public ClaimStatus Status { get; set; } = ClaimStatus.Draft;

    public ProcessingStatus ProcessingStatus { get; set; } = ProcessingStatus.NotSubmitted;

    [MaxLength(120)]
    public string? AssignedReviewer { get; set; }

    [MaxLength(500)]
    public string? DecisionReason { get; set; }

    [MaxLength(500)]
    public string? CorrectionRequestNote { get; set; }

    [MaxLength(500)]
    public string? PolicyholderResponseNote { get; set; }

    public DateTime? SubmittedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<ClaimAuditLog> AuditLogs { get; set; } = new List<ClaimAuditLog>();
    public ICollection<NotificationLog> Notifications { get; set; } = new List<NotificationLog>();
}
