using ICMS.Core.Data;
using ICMS.Core.Entities;
using ICMS.Core.Enums;
using ICMS.Web.Extensions;
using ICMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Controllers;

[Authorize]
public class PoliciesController : Controller
{
    private readonly IcmsDbContext _db;

    public PoliciesController(IcmsDbContext db)
    {
        _db = db;
    }

    [Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
    public async Task<IActionResult> Index()
    {
        var policies = await _db.Policies
            .Include(p => p.PolicyType)
            .Include(p => p.User)
            .OrderBy(p => p.PolicyNumber)
            .ToListAsync();
        return View(policies);
    }

    [Authorize(Roles = nameof(UserRole.Policyholder))]
    public async Task<IActionResult> MyPolicies()
    {
        var userId = User.GetUserId();
        var policies = await _db.Policies
            .Include(p => p.PolicyType)
            .Where(p => p.UserId == userId)
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.PolicyNumber)
            .ToListAsync();
        return View(policies);
    }

    [Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
    public async Task<IActionResult> Create()
    {
        await PopulateSelectListsAsync();
        return View("Form", new PolicyFormViewModel
        {
            TotalLimit = 20000m,
            RemainingLimit = 20000m
        });
    }

    [HttpPost]
    [Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PolicyFormViewModel model)
    {
        if (model.EndDate < model.StartDate)
        {
            ModelState.AddModelError(nameof(model.EndDate), "End date must be on or after start date.");
        }

        if (model.RemainingLimit > model.TotalLimit)
        {
            ModelState.AddModelError(nameof(model.RemainingLimit), "Remaining limit cannot exceed total limit.");
        }

        var policyNum = model.PolicyNumber.Trim().ToUpperInvariant();
        if (await _db.Policies.AnyAsync(p => p.PolicyNumber == policyNum))
        {
            ModelState.AddModelError(nameof(model.PolicyNumber), "Policy number already exists.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync();
            return View("Form", model);
        }

        _db.Policies.Add(new Policy
        {
            PolicyNumber = policyNum,
            PolicyTypeId = model.PolicyTypeId,
            UserId = model.UserId,
            TotalLimit = model.TotalLimit,
            RemainingLimit = model.RemainingLimit,
            StartDate = model.StartDate.Date,
            EndDate = model.EndDate.Date,
            IsActive = model.IsActive
        });

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Policy '{policyNum}' created and assigned.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
    public async Task<IActionResult> Edit(int id)
    {
        var policy = await _db.Policies.FindAsync(id);
        if (policy is null)
        {
            return NotFound();
        }

        await PopulateSelectListsAsync();
        return View("Form", new PolicyFormViewModel
        {
            Id = policy.Id,
            PolicyNumber = policy.PolicyNumber,
            PolicyTypeId = policy.PolicyTypeId,
            UserId = policy.UserId,
            TotalLimit = policy.TotalLimit,
            RemainingLimit = policy.RemainingLimit,
            StartDate = policy.StartDate,
            EndDate = policy.EndDate,
            IsActive = policy.IsActive
        });
    }

    [HttpPost]
    [Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(PolicyFormViewModel model)
    {
        if (model.EndDate < model.StartDate)
        {
            ModelState.AddModelError(nameof(model.EndDate), "End date must be on or after start date.");
        }

        if (model.RemainingLimit > model.TotalLimit)
        {
            ModelState.AddModelError(nameof(model.RemainingLimit), "Remaining limit cannot exceed total limit.");
        }

        var policy = await _db.Policies.FindAsync(model.Id);
        if (policy is null)
        {
            return NotFound();
        }

        var policyNum = model.PolicyNumber.Trim().ToUpperInvariant();
        if (await _db.Policies.AnyAsync(p => p.PolicyNumber == policyNum && p.Id != model.Id))
        {
            ModelState.AddModelError(nameof(model.PolicyNumber), "Another policy already uses this number.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateSelectListsAsync();
            return View("Form", model);
        }

        policy.PolicyNumber = policyNum;
        policy.PolicyTypeId = model.PolicyTypeId;
        policy.UserId = model.UserId;
        policy.TotalLimit = model.TotalLimit;
        policy.RemainingLimit = model.RemainingLimit;
        policy.StartDate = model.StartDate.Date;
        policy.EndDate = model.EndDate.Date;
        policy.IsActive = model.IsActive;

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Policy '{policy.PolicyNumber}' updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var policy = await _db.Policies
            .Include(p => p.Claims)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (policy is null)
        {
            return NotFound();
        }

        if (policy.Claims.Count > 0)
        {
            TempData["ErrorMessage"] = $"Cannot delete policy '{policy.PolicyNumber}' because it has {policy.Claims.Count} claim(s).";
            return RedirectToAction(nameof(Index));
        }

        _db.Policies.Remove(policy);
        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Policy '{policy.PolicyNumber}' deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateSelectListsAsync()
    {
        var types = await _db.PolicyTypes
            .Where(pt => pt.IsActive)
            .OrderBy(pt => pt.Name)
            .Select(pt => new { pt.Id, Label = $"{pt.Code} - {pt.Name} (₹{pt.DefaultCoverageLimit:N0})" })
            .ToListAsync();

        var holders = await _db.Users
            .Where(u => u.Role == UserRole.Policyholder && u.IsActive)
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, Label = $"{u.FullName} ({u.Email})" })
            .ToListAsync();

        ViewBag.PolicyTypes = new SelectList(types, "Id", "Label");
        ViewBag.Policyholders = new SelectList(holders, "Id", "Label");
    }
}
