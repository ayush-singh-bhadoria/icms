using ICMS.Core.Data;
using ICMS.Core.Entities;
using ICMS.Core.Enums;
using ICMS.Core.Services;
using ICMS.Web.Extensions;
using ICMS.Web.Services;
using ICMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Controllers;

[Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
public class AdminClaimsController : Controller
{
    private readonly IcmsDbContext _db;
    private readonly ClaimProcessingService _processingService;
    private readonly IBlobStorageService _blobStorage;

    public AdminClaimsController(
        IcmsDbContext db,
        ClaimProcessingService processingService,
        IBlobStorageService blobStorage)
    {
        _db = db;
        _processingService = processingService;
        _blobStorage = blobStorage;
    }

    public async Task<IActionResult> Index(ClaimStatus? status = null)
    {
        var query = _db.Claims
            .Include(c => c.Policy)
                .ThenInclude(p => p!.PolicyType)
            .Include(c => c.User)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(c => c.Status == status.Value);
        }
        else
        {
            // Default view highlights actionable claims first
            query = query.Where(c => c.Status != ClaimStatus.Draft);
        }

        var claims = await query
            .OrderByDescending(c => c.Status == ClaimStatus.PendingReview)
            .ThenByDescending(c => c.UpdatedAtUtc)
            .ToListAsync();

        ViewBag.SelectedStatus = status;
        return View(claims);
    }

    public async Task<IActionResult> Review(int id)
    {
        var claim = await _db.Claims
            .Include(c => c.Policy)
                .ThenInclude(p => p!.PolicyType)
            .Include(c => c.User)
            .Include(c => c.AuditLogs.OrderByDescending(a => a.CreatedAtUtc))
            .Include(c => c.Notifications.OrderByDescending(n => n.SentAtUtc))
            .FirstOrDefaultAsync(c => c.Id == id);

        if (claim is null)
        {
            return NotFound();
        }

        return View(new AdminClaimReviewViewModel
        {
            Claim = claim,
            AssignedReviewer = claim.AssignedReviewer ?? User.Identity?.Name,
            ApprovedAmount = claim.ApprovedAmount ?? Math.Min(claim.ClaimAmount, claim.Policy?.RemainingLimit ?? claim.ClaimAmount),
            DecisionReason = claim.DecisionReason
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignReviewer(int id, string? assignedReviewer)
    {
        var claim = await _db.Claims.FindAsync(id);
        if (claim is null)
        {
            return NotFound();
        }

        claim.AssignedReviewer = string.IsNullOrWhiteSpace(assignedReviewer) ? null : assignedReviewer.Trim();
        claim.UpdatedAtUtc = DateTime.UtcNow;

        _db.ClaimAuditLogs.Add(new ClaimAuditLog
        {
            ClaimId = claim.Id,
            SubmissionId = claim.SubmissionId,
            Action = "ReviewerAssigned",
            ActorEmail = User.GetUserEmail(),
            Notes = $"Assigned reviewer: {claim.AssignedReviewer ?? "Unassigned"}"
        });

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Reviewer assignment updated for {claim.ClaimReference}.";
        return RedirectToAction(nameof(Review), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, decimal approvedAmount, string? decisionReason)
    {
        var outcome = await _processingService.ApproveClaimAsync(
            id,
            approvedAmount,
            decisionReason,
            User.GetUserEmail());

        TempData[outcome.Succeeded ? "SuccessMessage" : "ErrorMessage"] = outcome.Message;
        return RedirectToAction(nameof(Review), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string decisionReason)
    {
        var outcome = await _processingService.RejectClaimAsync(
            id,
            decisionReason,
            User.GetUserEmail());

        TempData[outcome.Succeeded ? "SuccessMessage" : "ErrorMessage"] = outcome.Message;
        return RedirectToAction(nameof(Review), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestCorrection(int id, string correctionRequestNote)
    {
        var outcome = await _processingService.RequestCorrectionAsync(
            id,
            correctionRequestNote,
            User.GetUserEmail());

        TempData[outcome.Succeeded ? "SuccessMessage" : "ErrorMessage"] = outcome.Message;
        return RedirectToAction(nameof(Review), new { id });
    }

    public async Task<IActionResult> DownloadEvidence(int id)
    {
        var claim = await _db.Claims.FindAsync(id);
        if (claim is null || string.IsNullOrWhiteSpace(claim.SupportingDocumentBlobPath))
        {
            return NotFound();
        }

        var blob = await _blobStorage.DownloadAsync(claim.SupportingDocumentBlobPath);
        if (blob is null)
        {
            return NotFound();
        }

        return File(blob.Value.Content, blob.Value.ContentType, claim.SupportingDocumentName ?? "evidence");
    }
}
