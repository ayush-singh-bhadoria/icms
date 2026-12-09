using ICMS.Core.Data;
using ICMS.Core.Entities;
using ICMS.Core.Enums;
using ICMS.Core.Services;
using ICMS.Web.Extensions;
using ICMS.Web.Services;
using ICMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Controllers;

[Authorize(Roles = nameof(UserRole.Policyholder))]
public class ClaimsController : Controller
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".png", ".jpg", ".jpeg"
    };

    private const long MaxFileSizeBytes = 5 * 1024 * 1024;

    private readonly IcmsDbContext _db;
    private readonly IBlobStorageService _blobStorage;
    private readonly IClaimSubmissionOrchestrator _orchestrator;

    public ClaimsController(
        IcmsDbContext db,
        IBlobStorageService blobStorage,
        IClaimSubmissionOrchestrator orchestrator)
    {
        _db = db;
        _blobStorage = blobStorage;
        _orchestrator = orchestrator;
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.GetUserId();
        var claims = await _db.Claims
            .Include(c => c.Policy)
                .ThenInclude(p => p!.PolicyType)
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAtUtc)
            .ToListAsync();
        return View(claims);
    }

    public async Task<IActionResult> Details(int id)
    {
        var userId = User.GetUserId();
        var claim = await _db.Claims
            .Include(c => c.Policy)
                .ThenInclude(p => p!.PolicyType)
            .Include(c => c.AuditLogs.OrderByDescending(a => a.CreatedAtUtc))
            .Include(c => c.Notifications.OrderByDescending(n => n.SentAtUtc))
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId);

        if (claim is null)
        {
            return NotFound();
        }

        return View(claim);
    }

    public async Task<IActionResult> Create(int? policyId = null)
    {
        await PopulatePoliciesDropdownAsync();
        return View("Form", new ClaimFormViewModel
        {
            PolicyId = policyId ?? 0,
            ClaimReference = $"CLM-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(100, 999)}"
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ClaimFormViewModel model)
    {
        var userId = User.GetUserId();
        var isSubmitting = string.Equals(model.ActionType, "Submit", StringComparison.OrdinalIgnoreCase);

        await ValidateClaimFormAsync(model, userId, isSubmitting, existingClaimId: null);
        if (!ModelState.IsValid)
        {
            await PopulatePoliciesDropdownAsync();
            return View("Form", model);
        }

        var claim = new Claim
        {
            PolicyId = model.PolicyId,
            UserId = userId,
            ClaimReference = model.ClaimReference.Trim().ToUpperInvariant(),
            IncidentDate = model.IncidentDate.Date,
            ClaimAmount = model.ClaimAmount,
            Description = model.Description?.Trim(),
            Status = ClaimStatus.Draft,
            ProcessingStatus = ProcessingStatus.NotSubmitted
        };

        // Upload draft attachment if provided now
        if (!isSubmitting && model.SupportingDocument is not null && model.SupportingDocument.Length > 0)
        {
            var safeName = Path.GetFileName(model.SupportingDocument.FileName);
            var draftPath = $"drafts/{userId}/{Guid.NewGuid():N}_{safeName}";
            await using var stream = model.SupportingDocument.OpenReadStream();
            await _blobStorage.UploadBytesAsync(draftPath, stream, model.SupportingDocument.ContentType);
            claim.SupportingDocumentName = safeName;
            claim.SupportingDocumentBlobPath = draftPath;
        }

        _db.Claims.Add(claim);
        await _db.SaveChangesAsync();

        _db.ClaimAuditLogs.Add(new ClaimAuditLog
        {
            ClaimId = claim.Id,
            Action = "DraftCreated",
            ActorEmail = User.GetUserEmail(),
            Notes = $"Draft created for amount ₹{claim.ClaimAmount:N2}."
        });
        await _db.SaveChangesAsync();

        if (isSubmitting)
        {
            var outcome = await _orchestrator.SubmitClaimAsync(claim, model.SupportingDocument, User.GetUserEmail());
            TempData[outcome.IsEligible ? "SuccessMessage" : "ErrorMessage"] = outcome.Message;
            return RedirectToAction(nameof(Details), new { id = claim.Id });
        }

        TempData["SuccessMessage"] = $"Draft claim '{claim.ClaimReference}' saved.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var userId = User.GetUserId();
        var claim = await _db.Claims.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId);
        if (claim is null)
        {
            return NotFound();
        }

        if (claim.Status != ClaimStatus.Draft)
        {
            TempData["ErrorMessage"] = "Only Draft claims can be edited.";
            return RedirectToAction(nameof(Details), new { id });
        }

        await PopulatePoliciesDropdownAsync();
        return View("Form", new ClaimFormViewModel
        {
            Id = claim.Id,
            PolicyId = claim.PolicyId,
            ClaimReference = claim.ClaimReference,
            IncidentDate = claim.IncidentDate,
            ClaimAmount = claim.ClaimAmount,
            Description = claim.Description,
            ExistingDocumentName = claim.SupportingDocumentName
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(ClaimFormViewModel model)
    {
        var userId = User.GetUserId();
        var claim = await _db.Claims.FirstOrDefaultAsync(c => c.Id == model.Id && c.UserId == userId);
        if (claim is null)
        {
            return NotFound();
        }

        if (claim.Status != ClaimStatus.Draft)
        {
            TempData["ErrorMessage"] = "Only Draft claims can be updated.";
            return RedirectToAction(nameof(Details), new { id = claim.Id });
        }

        var isSubmitting = string.Equals(model.ActionType, "Submit", StringComparison.OrdinalIgnoreCase);
        model.ExistingDocumentName = claim.SupportingDocumentName;

        await ValidateClaimFormAsync(model, userId, isSubmitting, existingClaimId: claim.Id, existingBlobPath: claim.SupportingDocumentBlobPath);
        if (!ModelState.IsValid)
        {
            await PopulatePoliciesDropdownAsync();
            return View("Form", model);
        }

        claim.PolicyId = model.PolicyId;
        claim.ClaimReference = model.ClaimReference.Trim().ToUpperInvariant();
        claim.IncidentDate = model.IncidentDate.Date;
        claim.ClaimAmount = model.ClaimAmount;
        claim.Description = model.Description?.Trim();
        claim.UpdatedAtUtc = DateTime.UtcNow;

        if (!isSubmitting && model.SupportingDocument is not null && model.SupportingDocument.Length > 0)
        {
            var safeName = Path.GetFileName(model.SupportingDocument.FileName);
            var draftPath = $"drafts/{userId}/{Guid.NewGuid():N}_{safeName}";
            await using var stream = model.SupportingDocument.OpenReadStream();
            await _blobStorage.UploadBytesAsync(draftPath, stream, model.SupportingDocument.ContentType);
            claim.SupportingDocumentName = safeName;
            claim.SupportingDocumentBlobPath = draftPath;
        }

        await _db.SaveChangesAsync();

        if (isSubmitting)
        {
            var outcome = await _orchestrator.SubmitClaimAsync(claim, model.SupportingDocument, User.GetUserEmail());
            TempData[outcome.IsEligible ? "SuccessMessage" : "ErrorMessage"] = outcome.Message;
            return RedirectToAction(nameof(Details), new { id = claim.Id });
        }

        TempData["SuccessMessage"] = $"Draft claim '{claim.ClaimReference}' updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id)
    {
        var userId = User.GetUserId();
        var claim = await _db.Claims
            .Include(c => c.Policy)
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId);

        if (claim is null)
        {
            return NotFound();
        }

        if (claim.Status != ClaimStatus.Draft)
        {
            TempData["ErrorMessage"] = "Only Draft claims can be submitted from this action.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var duplicateExists = await _db.Claims.AnyAsync(
            c => c.PolicyId == claim.PolicyId && c.Id != claim.Id && c.ClaimReference == claim.ClaimReference);

        var validation = ClaimBusinessValidator.ValidateForSubmission(claim, claim.Policy, userId, duplicateExists);
        if (!validation.IsEligible)
        {
            TempData["ErrorMessage"] = validation.Reason;
            return RedirectToAction(nameof(Edit), new { id });
        }

        var outcome = await _orchestrator.SubmitClaimAsync(claim, null, User.GetUserEmail());
        TempData[outcome.IsEligible ? "SuccessMessage" : "ErrorMessage"] = outcome.Message;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var userId = User.GetUserId();
        var claim = await _db.Claims.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId);
        if (claim is null)
        {
            return NotFound();
        }

        if (claim.Status != ClaimStatus.Draft)
        {
            TempData["ErrorMessage"] = "Only Draft claims can be deleted.";
            return RedirectToAction(nameof(Index));
        }

        _db.Claims.Remove(claim);
        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Draft claim '{claim.ClaimReference}' deleted.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> RespondCorrection(int id)
    {
        var userId = User.GetUserId();
        var claim = await _db.Claims
            .Include(c => c.Policy)
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId);

        if (claim is null)
        {
            return NotFound();
        }

        if (claim.Status != ClaimStatus.CorrectionRequested)
        {
            TempData["ErrorMessage"] = "This claim does not currently have a correction request.";
            return RedirectToAction(nameof(Details), new { id });
        }

        return View(new ClaimCorrectionResponseViewModel
        {
            ClaimId = claim.Id,
            ClaimReference = claim.ClaimReference,
            PolicyNumber = claim.Policy?.PolicyNumber ?? string.Empty,
            CorrectionRequestNote = claim.CorrectionRequestNote
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RespondCorrection(ClaimCorrectionResponseViewModel model)
    {
        var userId = User.GetUserId();
        var claim = await _db.Claims
            .Include(c => c.Policy)
            .FirstOrDefaultAsync(c => c.Id == model.ClaimId && c.UserId == userId);

        if (claim is null)
        {
            return NotFound();
        }

        if (claim.Status != ClaimStatus.CorrectionRequested)
        {
            TempData["ErrorMessage"] = "Correction response is no longer applicable.";
            return RedirectToAction(nameof(Details), new { id = claim.Id });
        }

        ValidateUploadedFile(model.CorrectedDocument, nameof(model.CorrectedDocument), required: true);
        if (!ModelState.IsValid)
        {
            model.ClaimReference = claim.ClaimReference;
            model.PolicyNumber = claim.Policy?.PolicyNumber ?? string.Empty;
            model.CorrectionRequestNote = claim.CorrectionRequestNote;
            return View(model);
        }

        var outcome = await _orchestrator.SubmitClaimAsync(
            claim,
            model.CorrectedDocument,
            User.GetUserEmail(),
            model.ResponseNote);

        TempData[outcome.IsEligible ? "SuccessMessage" : "ErrorMessage"] = outcome.Message;
        return RedirectToAction(nameof(Details), new { id = claim.Id });
    }

    public async Task<IActionResult> DownloadEvidence(int id)
    {
        var userId = User.GetUserId();
        var claim = await _db.Claims.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId);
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

    private async Task ValidateClaimFormAsync(
        ClaimFormViewModel model,
        int userId,
        bool isSubmitting,
        int? existingClaimId,
        string? existingBlobPath = null)
    {
        var policy = await _db.Policies.FirstOrDefaultAsync(p => p.Id == model.PolicyId && p.UserId == userId);
        if (policy is null || !policy.IsActive)
        {
            ModelState.AddModelError(nameof(model.PolicyId), "Selected active policy does not belong to your account.");
        }
        else
        {
            if (model.IncidentDate.Date < policy.StartDate.Date || model.IncidentDate.Date > policy.EndDate.Date)
            {
                ModelState.AddModelError(
                    nameof(model.IncidentDate),
                    $"Incident date must be within policy coverage ({policy.StartDate:yyyy-MM-dd} to {policy.EndDate:yyyy-MM-dd}).");
            }

            if (isSubmitting && model.ClaimAmount > policy.RemainingLimit)
            {
                ModelState.AddModelError(
                    nameof(model.ClaimAmount),
                    $"Claim amount (₹{model.ClaimAmount:N2}) exceeds remaining coverage (₹{policy.RemainingLimit:N2}).");
            }
        }

        var normalizedRef = model.ClaimReference.Trim().ToUpperInvariant();
        var duplicateExists = await _db.Claims.AnyAsync(
            c => c.PolicyId == model.PolicyId &&
                 c.ClaimReference == normalizedRef &&
                 (!existingClaimId.HasValue || c.Id != existingClaimId.Value));

        if (duplicateExists)
        {
            ModelState.AddModelError(nameof(model.ClaimReference), "Claim reference must be unique for the selected policy.");
        }

        var hasExistingDoc = !string.IsNullOrWhiteSpace(existingBlobPath);
        ValidateUploadedFile(model.SupportingDocument, nameof(model.SupportingDocument), required: isSubmitting && !hasExistingDoc);
    }

    private void ValidateUploadedFile(IFormFile? file, string fieldName, bool required)
    {
        if (file is null || file.Length == 0)
        {
            if (required)
            {
                ModelState.AddModelError(fieldName, "Supporting receipt or document is required for submission.");
            }
            return;
        }

        if (file.Length > MaxFileSizeBytes)
        {
            ModelState.AddModelError(fieldName, "Supporting document cannot exceed 5 MB.");
        }

        var ext = Path.GetExtension(file.FileName);
        if (!AllowedExtensions.Contains(ext))
        {
            ModelState.AddModelError(fieldName, "Only .pdf, .png, .jpg, or .jpeg files are permitted.");
        }
    }

    private async Task PopulatePoliciesDropdownAsync()
    {
        var userId = User.GetUserId();
        var policies = await _db.Policies
            .Include(p => p.PolicyType)
            .Where(p => p.UserId == userId && p.IsActive)
            .OrderBy(p => p.PolicyNumber)
            .Select(p => new
            {
                p.Id,
                Label = $"{p.PolicyNumber} — {p.PolicyType!.Name} (Remaining: ₹{p.RemainingLimit:N2})"
            })
            .ToListAsync();

        ViewBag.Policies = new SelectList(policies, "Id", "Label");
    }
}
