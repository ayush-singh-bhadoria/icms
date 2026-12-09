using System.ComponentModel.DataAnnotations;
using ICMS.Core.Enums;

namespace ICMS.Web.ViewModels;

public class PolicyTypeFormViewModel
{
    public int Id { get; set; }

    [Required, MaxLength(30)]
    [Display(Name = "Policy Type Code")]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(120)]
    [Display(Name = "Policy Type Name")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [Required, Range(1, 100000000)]
    [Display(Name = "Default Coverage Limit (₹)")]
    public decimal DefaultCoverageLimit { get; set; }

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;
}

public class PolicyFormViewModel
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    [Display(Name = "Policy Number")]
    public string PolicyNumber { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Policy Type")]
    public int PolicyTypeId { get; set; }

    [Required]
    [Display(Name = "Assigned Policyholder")]
    public int UserId { get; set; }

    [Required, Range(1, 100000000)]
    [Display(Name = "Total Coverage Limit (₹)")]
    public decimal TotalLimit { get; set; }

    [Required, Range(0, 100000000)]
    [Display(Name = "Remaining Coverage Limit (₹)")]
    public decimal RemainingLimit { get; set; }

    [Required, DataType(DataType.Date)]
    [Display(Name = "Coverage Start Date")]
    public DateTime StartDate { get; set; } = DateTime.UtcNow.Date;

    [Required, DataType(DataType.Date)]
    [Display(Name = "Coverage End Date")]
    public DateTime EndDate { get; set; } = DateTime.UtcNow.Date.AddYears(1);

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;
}

public class UserFormViewModel
{
    public int Id { get; set; }

    [Required, MaxLength(120)]
    [Display(Name = "Full Name")]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(180)]
    public string Email { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [Display(Name = "Password (leave blank to keep existing on edit)")]
    public string? Password { get; set; }

    [Required]
    public UserRole Role { get; set; } = UserRole.Policyholder;

    [Display(Name = "Account Active")]
    public bool IsActive { get; set; } = true;
}
