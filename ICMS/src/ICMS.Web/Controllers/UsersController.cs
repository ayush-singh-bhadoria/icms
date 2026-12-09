using ICMS.Core.Data;
using ICMS.Core.Entities;
using ICMS.Core.Enums;
using ICMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Controllers;

[Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
public class UsersController : Controller
{
    private readonly IcmsDbContext _db;

    public UsersController(IcmsDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var users = await _db.Users
            .Include(u => u.Policies)
            .Include(u => u.Claims)
            .OrderBy(u => u.Role)
            .ThenBy(u => u.FullName)
            .ToListAsync();
        return View(users);
    }

    public IActionResult Create()
    {
        return View("Form", new UserFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserFormViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Password) || model.Password.Length < 6)
        {
            ModelState.AddModelError(nameof(model.Password), "Password must be at least 6 characters.");
        }

        var email = model.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email.ToLower() == email))
        {
            ModelState.AddModelError(nameof(model.Email), "Email is already registered.");
        }

        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        var hasher = new PasswordHasher<AppUser>();
        var user = new AppUser
        {
            FullName = model.FullName.Trim(),
            Email = email,
            Role = model.Role,
            IsActive = model.IsActive
        };
        user.PasswordHash = hasher.HashPassword(user, model.Password!);

        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"User account '{user.Email}' created.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var user = await _db.Users.FindAsync(id);
        if (user is null)
        {
            return NotFound();
        }

        return View("Form", new UserFormViewModel
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email,
            Role = user.Role,
            IsActive = user.IsActive
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(UserFormViewModel model)
    {
        var user = await _db.Users.FindAsync(model.Id);
        if (user is null)
        {
            return NotFound();
        }

        var email = model.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email.ToLower() == email && u.Id != model.Id))
        {
            ModelState.AddModelError(nameof(model.Email), "Another user already uses this email.");
        }

        if (!string.IsNullOrWhiteSpace(model.Password) && model.Password.Length < 6)
        {
            ModelState.AddModelError(nameof(model.Password), "New password must be at least 6 characters.");
        }

        if (!ModelState.IsValid)
        {
            return View("Form", model);
        }

        user.FullName = model.FullName.Trim();
        user.Email = email;
        user.Role = model.Role;
        user.IsActive = model.IsActive;

        if (!string.IsNullOrWhiteSpace(model.Password))
        {
            var hasher = new PasswordHasher<AppUser>();
            user.PasswordHash = hasher.HashPassword(user, model.Password);
        }

        await _db.SaveChangesAsync();
        TempData["SuccessMessage"] = $"User '{user.Email}' updated.";
        return RedirectToAction(nameof(Index));
    }
}
