using ICMS.Core.Data;
using ICMS.Core.Entities;
using ICMS.Core.Enums;
using ICMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Controllers;

[Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
public class PolicyTypesController : Controller
{
    private readonly IcmsDbContext _db;

    public PolicyTypesController(IcmsDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var list = await _db.PolicyTypes
            .Include(pt => pt.Policies)
            .OrderBy(pt => pt.Code)
            .ToListAsync();
        return View(list);
    }

    public IActionResult Create()
    {
        return View("Form", new PolicyTypeFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PolicyTypeFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var code = model.Code.Trim().ToUpperInvariant();
        if (await _db.PolicyTypes.AnyAsync(pt => pt.Code == code))
        {
            ModelState.AddModelError(nameof(model.Code), "Policy type code already exists.");
            return View("Form", model);
        }

        _db.PolicyTypes.Add(new PolicyType
        {
            Code = code,
            Name = model.Name.Trim(),
            Description = model.Description?.Trim(),
            DefaultCoverageLimit = model.DefaultCoverageLimit,
            IsActive = model.IsActive
        });

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Policy Type '{code}' created.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var pt = await _db.PolicyTypes.FindAsync(id);
        if (pt is null)
        {
            return NotFound();
        }

        return View("Form", new PolicyTypeFormViewModel
        {
            Id = pt.Id,
            Code = pt.Code,
            Name = pt.Name,
            Description = pt.Description,
            DefaultCoverageLimit = pt.DefaultCoverageLimit,
            IsActive = pt.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(PolicyTypeFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var pt = await _db.PolicyTypes.FindAsync(model.Id);
        if (pt is null)
        {
            return NotFound();
        }

        var code = model.Code.Trim().ToUpperInvariant();
        if (await _db.PolicyTypes.AnyAsync(x => x.Code == code && x.Id != model.Id))
        {
            ModelState.AddModelError(nameof(model.Code), "Another policy type uses this code.");
            return View("Form", model);
        }

        pt.Code = code;
        pt.Name = model.Name.Trim();
        pt.Description = model.Description?.Trim();
        pt.DefaultCoverageLimit = model.DefaultCoverageLimit;
        pt.IsActive = model.IsActive;

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Policy Type '{pt.Code}' updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var pt = await _db.PolicyTypes
            .Include(x => x.Policies)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (pt is null)
        {
            return NotFound();
        }

        if (pt.Policies.Count > 0)
        {
            TempData["ErrorMessage"] = $"Cannot delete '{pt.Code}' because {pt.Policies.Count} policy record(s) reference it.";
            return RedirectToAction(nameof(Index));
        }

        _db.PolicyTypes.Remove(pt);
        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"Policy Type '{pt.Code}' deleted.";
        return RedirectToAction(nameof(Index));
    }
}
