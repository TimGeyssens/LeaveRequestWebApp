using System.Security.Claims;
using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using LeaveApp.Api.Services.Webhooks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LeaveController : ControllerBase
{
    private readonly AppDbContext _db;

    private readonly LeaveApp.Api.Services.Email.IEmailSender _email;
    private readonly LeaveApp.Api.Services.Email.IEmailTemplateRenderer _templates;

    private readonly LeaveApp.Api.Services.ActivityLog.IActivityLogger _log;
    private readonly IWebhookDispatcher _webhooks;

    public LeaveController(AppDbContext db, LeaveApp.Api.Services.Email.IEmailSender email, LeaveApp.Api.Services.Email.IEmailTemplateRenderer templates, LeaveApp.Api.Services.ActivityLog.IActivityLogger log, IWebhookDispatcher webhooks)
    {
        _db = db;
        _email = email;
        _templates = templates;
        _log = log;
        _webhooks = webhooks;
    }

    // Returns the authenticated user's leave requests (all statuses)
    [HttpGet("mine")]
    [Authorize]
    public async Task<IActionResult> GetMyLeaveRequests()
    {
        var adIdentifier = User.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(adIdentifier)) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adIdentifier);
        if (user == null)
        {
            user = new User
            {
                ADIdentifier = adIdentifier,
                DisplayName = User.Identity?.Name ?? adIdentifier,
                Email = adIdentifier
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
        }

        var requests = await _db.LeaveRequests.Where(r => r.UserID == user.UserID).ToListAsync();
        return Ok(requests);
    }

    // Returns available leave types for the dropdown in the UI
    [HttpGet("types")]
    [Authorize]
    public async Task<ActionResult<IEnumerable<LeaveType>>> GetLeaveTypes()
    {
        var types = await _db.LeaveTypes.OrderBy(t => t.Name).ToListAsync();
        return Ok(types);
    }

    // Submits a new leave request for the authenticated user
    [HttpPost("request")]
    [Authorize]
    public async Task<IActionResult> SubmitLeaveRequest([FromBody] CreateLeaveRequestDto dto)
    {
        var adIdentifier = User.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(adIdentifier)) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adIdentifier);
        if (user == null) return NotFound("User not found.");

        if (dto.StartDate.Date > dto.EndDate.Date)
        {
            return BadRequest("Start date must be on or before end date.");
        }

        // Check holiday policy
        var settings = await _db.UserPreferenceSettings.FirstOrDefaultAsync(s => s.UserID == user.UserID);
        var includeHolidays = settings?.IncludeHolidays == true;
        if (!includeHolidays)
        {
            var hasHoliday = await _db.CalendarDayTypes.AnyAsync(c => c.Type == "Holiday" && c.Date >= dto.StartDate.Date && c.Date <= dto.EndDate.Date);
            if (hasHoliday)
            {
                return BadRequest("Je kunt geen verlof aanvragen op een feestdag, tenzij je dit inschakelt bij Instellingen.");
            }
        }

        var request = new LeaveRequest
        {
            UserID = user.UserID,
            LeaveTypeID = dto.LeaveTypeID,
            StartDate = dto.StartDate.Date,
            EndDate = dto.EndDate.Date,
            Comment = dto.Comment ?? string.Empty,
            IsHalfDayStart = false,
            IsHalfDayEnd = false,
            HalfDayStartType = string.Empty,
            HalfDayEndType = string.Empty,
            Status = "Requested",
            CreatedAt = DateTime.UtcNow
        };

        _db.LeaveRequests.Add(request);
        await _db.SaveChangesAsync();

        try
        {
            await _webhooks.DispatchAsync(WebhookEventNames.LeaveRequestCreated, new
            {
                request.RequestID,
                request.UserID,
                request.LeaveTypeID,
                request.StartDate,
                request.EndDate,
                request.Status,
                request.Comment
            });
        }
        catch
        {
            // ignore webhook errors
        }

        try { await _log.LogAsync("LeaveRequest.Update", $"Request {request.RequestID} updated", new { request.RequestID, request.StartDate, request.EndDate, request.LeaveTypeID }, User.Identity?.Name); } catch { }

        await NotifyApproversAsync(user, request);
        return Ok();
    }

    // Updates an existing leave request from the authenticated user
    [HttpPut("request/{id:int}")]
    [Authorize]
    public async Task<IActionResult> UpdateLeaveRequest(int id, [FromBody] CreateLeaveRequestDto dto)
    {
        var adIdentifier = User.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(adIdentifier)) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adIdentifier);
        if (user == null) return NotFound("User not found.");

        var request = await _db.LeaveRequests.FirstOrDefaultAsync(r => r.RequestID == id && r.UserID == user.UserID);
        if (request == null) return NotFound("Request not found.");

        if (dto.StartDate.Date > dto.EndDate.Date)
        {
            return BadRequest("Start date must be on or before end date.");
        }

        // Check holiday policy
        var settings = await _db.UserPreferenceSettings.FirstOrDefaultAsync(s => s.UserID == user.UserID);
        var includeHolidays = settings?.IncludeHolidays == true;
        if (!includeHolidays)
        {
            var hasHoliday = await _db.CalendarDayTypes.AnyAsync(c => c.Type == "Holiday" && c.Date >= dto.StartDate.Date && c.Date <= dto.EndDate.Date);
            if (hasHoliday)
            {
                return BadRequest("Je kunt geen verlof aanvragen op een feestdag, tenzij je dit inschakelt bij Instellingen.");
            }
        }

        // Apply updates
        request.LeaveTypeID = dto.LeaveTypeID;
        request.StartDate = dto.StartDate.Date;
        request.EndDate = dto.EndDate.Date;
        request.Comment = dto.Comment ?? string.Empty;

        // Set back to requested and clear prior approvals
        request.Status = "Requested";
        var approvals = await _db.LeaveApprovals.Where(a => a.RequestID == request.RequestID).ToListAsync();
        if (approvals.Count > 0)
        {
            _db.LeaveApprovals.RemoveRange(approvals);
        }

        await _db.SaveChangesAsync();

        try
        {
            await _webhooks.DispatchAsync(WebhookEventNames.LeaveRequestUpdated, new
            {
                request.RequestID,
                request.UserID,
                request.LeaveTypeID,
                request.StartDate,
                request.EndDate,
                request.Status,
                request.Comment
            });
        }
        catch
        {
            // ignore webhook errors
        }

        await NotifyApproversAsync(user, request);
        return Ok();
    }

    public sealed class CreateLeaveRequestDto
    {
        public int LeaveTypeID { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string? Comment { get; set; }
    }

    private async Task NotifyApproversAsync(User user, LeaveRequest request)
    {
        try
        {
            var leaveType = await _db.LeaveTypes.FindAsync(request.LeaveTypeID) ?? new LeaveType { Name = "Onbekend" };
            var deptIds = await _db.UserDepartments.Where(ud => ud.UserID == user.UserID).Select(ud => ud.DepartmentID).ToListAsync();
            if (deptIds.Count > 0)
            {
                var approverUserIds = await (from da in _db.DepartmentApprovers
                                              join a in _db.Approvers on da.ApproverID equals a.ApproverID
                                              where deptIds.Contains(da.DepartmentID)
                                              select a.UserID).Distinct().ToListAsync();
                var approverUsers = await _db.Users.Where(u => approverUserIds.Contains(u.UserID) && u.Email != null && u.Email != "").ToListAsync();
                if (approverUsers.Count > 0)
                {
                    var map = new Dictionary<string, string>
                    {
                        ["RequestID"] = request.RequestID.ToString(),
                        ["RequesterName"] = user.DisplayName,
                        ["LeaveType"] = leaveType.Name,
                        ["StartDate"] = request.StartDate.ToString("yyyy-MM-dd"),
                        ["EndDate"] = request.EndDate.ToString("yyyy-MM-dd"),
                        ["Comment"] = request.Comment ?? string.Empty,
                        ["AdminUrl"] = "https://localhost:7006/admin/approvals"
                    };
                    var body = await _templates.RenderAsync("RequestNotification", map);
                    var subject = ExtractSubject(body, out var content);
                    await Task.WhenAll(approverUsers.Select(a => _email.SendAsync(a.Email, subject, content)));
                }
            }
        }
        catch { /* ignore email errors */ }
    }
    private static string ExtractSubject(string bodyWithSubject, out string content)
    {
        // Expect first line to be like: Subject: ...
        var lines = bodyWithSubject.Replace("\r\n", "\n").Split('\n');
        if (lines.Length > 0 && lines[0].StartsWith("Subject:", StringComparison.OrdinalIgnoreCase))
        {
            content = string.Join('\n', lines.Skip(1));
            return lines[0].Substring("Subject:".Length).Trim();
        }
        content = bodyWithSubject;
        return "Notification";
    }
}
