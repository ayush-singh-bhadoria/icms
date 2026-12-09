using ICMS.Core.Data;
using ICMS.Core.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ICMS.Web.Controllers;

[ApiController]
[Route("api/notifications")]
public class NotificationsApiController : ControllerBase
{
    private readonly IcmsDbContext _db;

    public NotificationsApiController(IcmsDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Endpoint invoked by Azure Logic App after Azure Function persists claim validation outcome.
    /// </summary>
    [HttpPost("webhook")]
    [AllowAnonymous]
    public async Task<IActionResult> RecordWebhookNotification([FromBody] LogicAppNotificationDto dto)
    {
        var claim = await _db.Claims
            .Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == dto.ClaimId);

        if (claim is null)
        {
            return NotFound(new { error = $"Claim #{dto.ClaimId} not found." });
        }

        _db.NotificationLogs.Add(new NotificationLog
        {
            ClaimId = claim.Id,
            RecipientEmail = claim.User?.Email ?? "claimant@icms.local",
            Subject = $"Claim {claim.ClaimReference} — {dto.Status}",
            Message = dto.Message ?? $"Status updated to {dto.Status}",
            Channel = "LogicAppWebhook"
        });

        await _db.SaveChangesAsync();
        return Ok(new { recorded = true, claimId = claim.Id });
    }
}

public sealed class LogicAppNotificationDto
{
    public int ClaimId { get; set; }
    public string? SubmissionId { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Message { get; set; }
}
