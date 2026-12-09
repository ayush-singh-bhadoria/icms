using System.ComponentModel.DataAnnotations;

namespace ICMS.Core.Entities;

public class NotificationLog
{
    public int Id { get; set; }

    public int ClaimId { get; set; }
    public Claim? Claim { get; set; }

    [Required, MaxLength(180)]
    public string RecipientEmail { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Subject { get; set; } = string.Empty;

    [Required, MaxLength(1500)]
    public string Message { get; set; } = string.Empty;

    [Required, MaxLength(60)]
    public string Channel { get; set; } = "LogicApp";

    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
}
