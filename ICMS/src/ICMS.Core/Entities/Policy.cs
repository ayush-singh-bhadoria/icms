using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ICMS.Core.Entities;

public class Policy
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string PolicyNumber { get; set; } = string.Empty;

    public int PolicyTypeId { get; set; }
    public PolicyType? PolicyType { get; set; }

    public int UserId { get; set; }
    public AppUser? User { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal TotalLimit { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal RemainingLimit { get; set; }

    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<Claim> Claims { get; set; } = new List<Claim>();
}
