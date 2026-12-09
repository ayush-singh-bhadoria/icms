using System.ComponentModel.DataAnnotations;

namespace ICMS.Core.Entities;

public class ClaimAuditLog
{
    public int Id { get; set; }

    public int ClaimId { get; set; }
    public Claim? Claim { get; set; }

    [MaxLength(64)]
    public string? SubmissionId { get; set; }

    [Required, MaxLength(80)]
    public string Action { get; set; } = string.Empty;

    [MaxLength(180)]
    public string? ActorEmail { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
