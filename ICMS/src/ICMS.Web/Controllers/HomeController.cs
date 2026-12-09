using ICMS.Core.Data;
using ICMS.Core.Enums;
using ICMS.Web.Extensions;
using ICMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Controllers;

public class HomeController : Controller
{
    private readonly IcmsDbContext _db;

    public HomeController(IcmsDbContext db)
    {
        _db = db;
    }

    [Authorize]
    public async Task<IActionResult> Index()
    {
        var userId = User.GetUserId();
        var isAdmin = User.IsInRole(nameof(UserRole.ClaimsAdmin));

        var vm = new DashboardViewModel
        {
            IsAdmin = isAdmin,
            FullName = User.Identity?.Name ?? "User"
        };

        if (isAdmin)
        {
            vm.TotalPolicies = await _db.Policies.CountAsync();
            vm.TotalPolicyTypes = await _db.PolicyTypes.CountAsync();
            vm.TotalPolicyholders = await _db.Users.CountAsync(u => u.Role == UserRole.Policyholder);
            vm.PendingReviewClaims = await _db.Claims.CountAsync(c => c.Status == ClaimStatus.PendingReview || c.Status == ClaimStatus.Submitted);
            vm.CorrectionRequestedClaims = await _db.Claims.CountAsync(c => c.Status == ClaimStatus.CorrectionRequested);
            vm.ApprovedClaimsCount = await _db.Claims.CountAsync(c => c.Status == ClaimStatus.Approved);
            vm.RejectedClaimsCount = await _db.Claims.CountAsync(c => c.Status == ClaimStatus.Rejected);
            vm.TotalApprovedAmount = await _db.Claims
                .Where(c => c.Status == ClaimStatus.Approved && c.ApprovedAmount.HasValue)
                .SumAsync(c => c.ApprovedAmount!.Value);

            vm.RecentClaims = await _db.Claims
                .Include(c => c.Policy)
                .Include(c => c.User)
                .OrderByDescending(c => c.UpdatedAtUtc)
                .Take(8)
                .ToListAsync();

            vm.RecentNotifications = await _db.NotificationLogs
                .OrderByDescending(n => n.SentAtUtc)
                .Take(6)
                .ToListAsync();
        }
        else
        {
            vm.ActivePolicies = await _db.Policies
                .Include(p => p.PolicyType)
                .Where(p => p.UserId == userId && p.IsActive)
                .OrderBy(p => p.PolicyNumber)
                .ToListAsync();

            vm.RecentClaims = await _db.Claims
                .Include(c => c.Policy)
                .Where(c => c.UserId == userId)
                .OrderByDescending(c => c.UpdatedAtUtc)
                .Take(8)
                .ToListAsync();

            vm.RecentNotifications = await _db.NotificationLogs
                .Include(n => n.Claim)
                .Where(n => n.Claim != null && n.Claim.UserId == userId)
                .OrderByDescending(n => n.SentAtUtc)
                .Take(6)
                .ToListAsync();
        }

        return View(vm);
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(string? traceId = null)
    {
        return View(new ErrorViewModel
        {
            TraceId = traceId ?? HttpContext.TraceIdentifier,
            Message = "An unexpected error occurred. Please try again or contact support with the reference ID below."
        });
    }

    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }
}
