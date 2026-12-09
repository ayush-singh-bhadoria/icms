using System.ComponentModel.DataAnnotations;
using ICMS.Core.Entities;
using ICMS.Core.Enums;

namespace ICMS.Web.ViewModels;

public class ClaimFormViewModel
{
    public int Id { get; set; }

    [Required]
    [Display(Name = "Policy")]
    public int PolicyId { get; set; }

    [Required, MaxLength(60)]
    [Display(Name = "Claim Reference (Unique per Policy)")]
    public string ClaimReference { get; set; } = string.Empty;

    [Required, DataType(DataType.Date)]
    [Display(Name = "Incident Date")]
    public DateTime IncidentDate { get; set; } = DateTime.UtcNow.Date;

    [Required, Range(0.01, 100000000, ErrorMessage = "Claim amount must be greater than zero.")]
    [Display(Name = "Claim Amount (₹)")]
    public decimal ClaimAmount { get; set; }

    [MaxLength(1000)]
    [Display(Name = "Incident Description")]
    public string? Description { get; set; }

    [Display(Name = "Supporting Receipt / Document (.pdf, .png, .jpg)")]
    public IFormFile? SupportingDocument { get; set; }

    public string? ExistingDocumentName { get; set; }
    public string ActionType { get; set; } = "Draft"; // "Draft" or "Submit"
}

public class ClaimCorrectionResponseViewModel
{
    public int ClaimId { get; set; }
    public string ClaimReference { get; set; } = string.Empty;
    public string PolicyNumber { get; set; } = string.Empty;
    public string? CorrectionRequestNote { get; set; }

    [Required, MaxLength(500)]
    [Display(Name = "Response Note to Claims Admin")]
    public string ResponseNote { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please upload the corrected supporting document.")]
    [Display(Name = "Corrected Supporting Document (.pdf, .png, .jpg)")]
    public IFormFile? CorrectedDocument { get; set; }
}

public class AdminClaimReviewViewModel
{
    public Claim Claim { get; set; } = null!;

    [MaxLength(120)]
    [Display(Name = "Assigned Reviewer")]
    public string? AssignedReviewer { get; set; }

    [Range(0.01, 100000000)]
    [Display(Name = "Approved Amount (₹)")]
    public decimal ApprovedAmount { get; set; }

    [MaxLength(500)]
    [Display(Name = "Decision / Review Reason")]
    public string? DecisionReason { get; set; }

    [MaxLength(500)]
    [Display(Name = "Correction Request Note")]
    public string? CorrectionRequestNote { get; set; }
}

public class ClaimReportFilterViewModel
{
    public ClaimStatus? Status { get; set; }
    public int? PolicyTypeId { get; set; }

    [DataType(DataType.Date)]
    public DateTime? FromDate { get; set; }

    [DataType(DataType.Date)]
    public DateTime? ToDate { get; set; }

    public List<Claim> Claims { get; set; } = new();
    public List<NotificationLog> Notifications { get; set; } = new();

    public decimal TotalClaimedAmount => Claims.Sum(c => c.ClaimAmount);
    public decimal TotalApprovedAmount => Claims.Where(c => c.ApprovedAmount.HasValue).Sum(c => c.ApprovedAmount!.Value);
}
