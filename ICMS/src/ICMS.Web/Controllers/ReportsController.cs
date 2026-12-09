using System.Text;
using ICMS.Core.Data;
using ICMS.Core.Enums;
using ICMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Controllers;

[Authorize(Roles = nameof(UserRole.ClaimsAdmin))]
public class ReportsController : Controller
{
    private readonly IcmsDbContext _db;

    public ReportsController(IcmsDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index(
        ClaimStatus? status = null,
        int? policyTypeId = null,
        DateTime? fromDate = null,
        DateTime? toDate = null)
    {
        var vm = await BuildReportAsync(status, policyTypeId, fromDate, toDate);
        await PopulateFilterDropdownsAsync();
        return View(vm);
    }

    public async Task<IActionResult> ExportCsv(
        ClaimStatus? status = null,
        int? policyTypeId = null,
        DateTime? fromDate = null,
        DateTime? toDate = null)
    {
        var vm = await BuildReportAsync(status, policyTypeId, fromDate, toDate);
        var sb = new StringBuilder();
        sb.AppendLine("ClaimReference,PolicyNumber,PolicyType,Claimant,IncidentDate,ClaimAmount,ApprovedAmount,Status,ProcessingStatus,AssignedReviewer,DecisionReason");

        foreach (var c in vm.Claims)
        {
            sb.AppendLine(string.Join(",",
                EscapeCsv(c.ClaimReference),
                EscapeCsv(c.Policy?.PolicyNumber),
                EscapeCsv(c.Policy?.PolicyType?.Name),
                EscapeCsv(c.User?.FullName),
                c.IncidentDate.ToString("yyyy-MM-dd"),
                c.ClaimAmount.ToString("F2"),
                (c.ApprovedAmount ?? 0m).ToString("F2"),
                c.Status.ToString(),
                c.ProcessingStatus.ToString(),
                EscapeCsv(c.AssignedReviewer),
                EscapeCsv(c.DecisionReason)));
        }

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        return File(bytes, "text/csv", $"icms-claims-report-{DateTime.UtcNow:yyyyMMddHHmm}.csv");
    }

    private async Task<ClaimReportFilterViewModel> BuildReportAsync(
        ClaimStatus? status,
        int? policyTypeId,
        DateTime? fromDate,
        DateTime? toDate)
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

        if (policyTypeId.HasValue)
        {
            query = query.Where(c => c.Policy != null && c.Policy.PolicyTypeId == policyTypeId.Value);
        }

        if (fromDate.HasValue)
        {
            var start = fromDate.Value.Date;
            query = query.Where(c => c.IncidentDate >= start);
        }

        if (toDate.HasValue)
        {
            var end = toDate.Value.Date;
            query = query.Where(c => c.IncidentDate <= end);
        }

        var claims = await query
            .OrderByDescending(c => c.UpdatedAtUtc)
            .ToListAsync();

        var notifications = await _db.NotificationLogs
            .Include(n => n.Claim)
            .OrderByDescending(n => n.SentAtUtc)
            .Take(20)
            .ToListAsync();

        return new ClaimReportFilterViewModel
        {
            Status = status,
            PolicyTypeId = policyTypeId,
            FromDate = fromDate,
            ToDate = toDate,
            Claims = claims,
            Notifications = notifications
        };
    }

    private async Task PopulateFilterDropdownsAsync()
    {
        var types = await _db.PolicyTypes
            .OrderBy(pt => pt.Name)
            .Select(pt => new { pt.Id, Label = $"{pt.Code} - {pt.Name}" })
            .ToListAsync();

        ViewBag.PolicyTypes = new SelectList(types, "Id", "Label");
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
