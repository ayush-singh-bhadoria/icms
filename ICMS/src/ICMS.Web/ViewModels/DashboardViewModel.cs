using ICMS.Core.Entities;

namespace ICMS.Web.ViewModels;

public class DashboardViewModel
{
    public bool IsAdmin { get; set; }
    public string FullName { get; set; } = string.Empty;

    // Admin metrics
    public int TotalPolicies { get; set; }
    public int TotalPolicyTypes { get; set; }
    public int TotalPolicyholders { get; set; }
    public int PendingReviewClaims { get; set; }
    public int CorrectionRequestedClaims { get; set; }
    public int ApprovedClaimsCount { get; set; }
    public int RejectedClaimsCount { get; set; }
    public decimal TotalApprovedAmount { get; set; }

    // Policyholder metrics
    public List<Policy> ActivePolicies { get; set; } = new();
    public List<Claim> RecentClaims { get; set; } = new();
    public List<NotificationLog> RecentNotifications { get; set; } = new();
}
