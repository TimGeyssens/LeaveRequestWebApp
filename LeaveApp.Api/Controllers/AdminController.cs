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
public class AdminController : ControllerBase
{

    private readonly AppDbContext _db;

    private readonly LeaveApp.Api.Services.Email.IEmailSender _email;
    private readonly LeaveApp.Api.Services.Email.IEmailTemplateRenderer _templates;

    private readonly LeaveApp.Api.Services.ActivityLog.IActivityLogger _log;
    private readonly IWebhookDispatcher _webhooks;

    public AdminController(AppDbContext db, LeaveApp.Api.Services.Email.IEmailSender email, LeaveApp.Api.Services.Email.IEmailTemplateRenderer templates, LeaveApp.Api.Services.ActivityLog.IActivityLogger log, IWebhookDispatcher webhooks)
    {
        _db = db;
        _email = email;
        _templates = templates;
        _log = log;
        _webhooks = webhooks;
    }

    [HttpGet("requests")]
    [Authorize]
    public async Task<IActionResult> GetDepartmentRequests()
    {
        var adId = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(adId)) return Unauthorized();

        var approver = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adId);
        if (approver == null) return NotFound("Approver not found.");

        // Base query: which requests belong to departments this approver is responsible for
        var baseQuery = from lr in _db.LeaveRequests
                        join u in _db.Users on lr.UserID equals u.UserID
                        join lt in _db.LeaveTypes on lr.LeaveTypeID equals lt.LeaveTypeID
                        join ud in _db.UserDepartments on u.UserID equals ud.UserID
                        join da in _db.DepartmentApprovers on ud.DepartmentID equals da.DepartmentID
                        join a in _db.Approvers on da.ApproverID equals a.ApproverID
                        where a.UserID == approver.UserID
                        select new
                        {
                            lr.RequestID,
                            lr.UserID,
                            lr.StartDate,
                            lr.EndDate,
                            lr.Status,
                            lr.Comment,
                            RequesterName = u.DisplayName,
                            LeaveTypeName = lt.Name
                        };

        var raw = await baseQuery.Distinct().ToListAsync();
        if (raw.Count == 0)
        {
            return Ok(new List<RequestForApprovalDto>());
        }

        // Collect user ids and the overall date range for these requests
        var userIds = raw.Select(r => r.UserID).Distinct().ToList();
        var minDate = raw.Min(r => r.StartDate).Date;
        var maxDate = raw.Max(r => r.EndDate).Date;

        // Load work preferences (all departments) for these users
        var prefs = await _db.UserWorkPreferences
            .Where(p => userIds.Contains(p.UserID) && p.IsAvailable)
            .ToListAsync();
        var prefsByUser = prefs
            .GroupBy(p => p.UserID)
            .ToDictionary(g => g.Key, g => g.Select(x => x.DayOfWeek).Distinct().ToHashSet()); // 1=Mon..7=Sun

        // Load holiday settings per user
        var settingsList = await _db.UserPreferenceSettings
            .Where(s => userIds.Contains(s.UserID))
            .ToListAsync();
        var settingsByUser = settingsList.ToDictionary(s => s.UserID, s => s.IncludeHolidays);

        // Load holidays in the relevant date range
        var holidayDates = await _db.CalendarDayTypes
            .Where(c => c.Type == "Holiday" && c.Date >= minDate && c.Date <= maxDate)
            .Select(c => c.Date)
            .ToListAsync();
        var holidaySet = holidayDates.Select(d => d.Date).ToHashSet();

        // Compute effective days per request using the same rules as the requester view
        var result = new List<RequestForApprovalDto>(raw.Count);
        foreach (var r in raw)
        {
            var start = r.StartDate.Date;
            var end = r.EndDate.Date;
            if (end < start)
            {
                end = start;
            }

            prefsByUser.TryGetValue(r.UserID, out var workingDays);
            var hasWorking = workingDays != null && workingDays.Count > 0;
            var includeHolidays = settingsByUser.TryGetValue(r.UserID, out var inc) && inc;

            int effectiveDays;
            if (!hasWorking)
            {
                // No recorded work preferences for this user -> fall back to simple inclusive count
                effectiveDays = (end - start).Days + 1;
            }
            else
            {
                var count = 0;
                for (var d = start; d <= end; d = d.AddDays(1))
                {
                    if (!includeHolidays && holidaySet.Contains(d))
                    {
                        continue; // skip holidays if user does not work on holidays
                    }

                    var dow = (int)d.DayOfWeek;
                    if (dow == 0) dow = 7; // Sunday -> 7; Monday=1..Saturday=6

                    if (workingDays!.Contains(dow))
                    {
                        count++;
                    }
                }
                effectiveDays = count;
            }

            result.Add(new RequestForApprovalDto
            {
                RequestID = r.RequestID,
                StartDate = r.StartDate,
                EndDate = r.EndDate,
                Status = r.Status,
                Comment = r.Comment,
                RequesterName = r.RequesterName,
                LeaveTypeName = r.LeaveTypeName,
                EffectiveDays = effectiveDays
            });
        }

        return Ok(result);
    }

    public class RequestForApprovalDto
    {
        public int RequestID { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? Comment { get; set; }
        public string RequesterName { get; set; } = string.Empty;
        public string LeaveTypeName { get; set; } = string.Empty;
        public int EffectiveDays { get; set; }
    }

    // Monthly overview for departments the current user approves
    [HttpGet("overview")]
    [Authorize]
    public async Task<IActionResult> GetMonthlyOverview([FromQuery] int year, [FromQuery] int month)
    {
        if (year <= 0 || month <= 0 || month > 12)
        {
            var now = DateTime.UtcNow;
            year = now.Year; month = now.Month;
        }
        var monthStart = new DateTime(year, month, 1);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);

        var adId = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(adId)) return Unauthorized();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adId);
        if (user == null) return NotFound("User not found.");

        var approver = await _db.Approvers.FirstOrDefaultAsync(a => a.UserID == user.UserID);
        if (approver == null)
        {
            return Ok(new List<DepartmentMonthlyOverviewDto>());
        }

        var deptIds = await _db.DepartmentApprovers
            .Where(da => da.ApproverID == approver.ApproverID)
            .Select(da => da.DepartmentID).Distinct().ToListAsync();

        var departments = await _db.Departments
            .Where(d => deptIds.Contains(d.DepartmentID))
            .ToListAsync();

        // Users in these departments
        var usersInDepts = await (from ud in _db.UserDepartments
                                  join u in _db.Users on ud.UserID equals u.UserID
                                  where deptIds.Contains(ud.DepartmentID)
                                  select new { ud.DepartmentID, u.UserID, u.DisplayName }).ToListAsync();

        // Leave requests overlapping the month
        var userIds = usersInDepts.Select(x => x.UserID).Distinct().ToList();
        var leaves = await _db.LeaveRequests
            .Where(lr => userIds.Contains(lr.UserID) && lr.StartDate <= monthEnd && lr.EndDate >= monthStart)
            .Select(lr => new { lr.RequestID, lr.UserID, lr.StartDate, lr.EndDate, lr.Status, lr.LeaveTypeID })
            .ToListAsync();

        // Work preferences for these users (per department)
        var workPrefs = await _db.UserWorkPreferences
            .Where(p => userIds.Contains(p.UserID))
            .ToListAsync();

        var grouped = usersInDepts
            .GroupBy(x => x.DepartmentID)
            .Select(g => new DepartmentMonthlyOverviewDto
            {
                DepartmentID = g.Key,
                DepartmentName = departments.First(d => d.DepartmentID == g.Key).Name,
                Users = g.Select(u =>
                {
                    // Determine which days of week this user does NOT work in this department based on preferences
                    var prefsForDept = workPrefs.Where(p => p.UserID == u.UserID && p.DepartmentID == g.Key && p.IsAvailable).ToList();
                    List<int> unavailableDays;
                    if (prefsForDept.Count == 0)
                    {
                        // No preferences recorded for this dept/user -> treat as "unknown" (no special styling)
                        unavailableDays = new List<int>();
                    }
                    else
                    {
                        var available = prefsForDept.Select(p => p.DayOfWeek).ToHashSet();
                        unavailableDays = Enumerable.Range(1, 7).Where(d => !available.Contains(d)).ToList();
                    }

                    return new UserMonthlyDto
                    {
                        UserID = u.UserID,
                        DisplayName = u.DisplayName,
                        UnavailableDays = unavailableDays,
                        Leaves = leaves.Where(l => l.UserID == u.UserID)
                                       .Select(l => new LeaveSpanDto
                                       {
                                           RequestID = l.RequestID,
                                           StartDate = l.StartDate,
                                           EndDate = l.EndDate,
                                           Status = l.Status,
                                           LeaveTypeID = l.LeaveTypeID
                                       }).ToList()
                    };
                }).OrderBy(x => x.DisplayName).ToList()
            })
            .OrderBy(d => d.DepartmentName)
            .ToList();

        return Ok(grouped);
    }

    public class DepartmentMonthlyOverviewDto
    {
        public int DepartmentID { get; set; }
        public string DepartmentName { get; set; } = string.Empty;
        public List<UserMonthlyDto> Users { get; set; } = new();
    }
    public class UserMonthlyDto
    {
        public int UserID { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public List<int> UnavailableDays { get; set; } = new(); // 1=Ma .. 7=Zo where user does NOT work in this department
        public List<LeaveSpanDto> Leaves { get; set; } = new();
    }
    public class LeaveSpanDto
    {
        public int RequestID { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string Status { get; set; } = string.Empty;
        public int LeaveTypeID { get; set; }
    }

    [HttpPost("approve/{id}")]
    [Authorize]
    public async Task<IActionResult> ApproveRequest(int id, [FromBody] LeaveApproval approval)
    {
        var request = await _db.LeaveRequests.FindAsync(id);
        if (request == null) return NotFound("Leave request not found.");

        request.Status = approval.Decision;
        _db.LeaveApprovals.Add(new LeaveApproval
        {
            RequestID = id,
            ApproverID = approval.ApproverID,
            Decision = approval.Decision,
            DecisionDate = DateTime.UtcNow,
            Comment = approval.Comment
        });

        await _db.SaveChangesAsync();

        try
        {
            var eventName = string.Equals(approval.Decision, "Approved", StringComparison.OrdinalIgnoreCase)
                ? WebhookEventNames.LeaveRequestApproved
                : WebhookEventNames.LeaveRequestDenied;

            await _webhooks.DispatchAsync(eventName, new
            {
                request.RequestID,
                request.UserID,
                approval.ApproverID,
                approval.Decision,
                approval.Comment,
                request.Status,
                request.StartDate,
                request.EndDate
            });
        }
        catch
        {
            // ignore webhook errors
        }

        // Log decision
        try { await _log.LogAsync("ApprovalDecision", $"Request {id} {approval.Decision}", new { request.RequestID, approval.Decision, approval.Comment }, User.Identity?.Name); } catch { }

        // Notify requester about decision
        try
        {
            var requester = await _db.Users.FindAsync(request.UserID);
            if (requester != null && !string.IsNullOrWhiteSpace(requester.Email))
            {
                var leaveType = await _db.LeaveTypes.FindAsync(request.LeaveTypeID) ?? new LeaveApp.Api.Models.LeaveType { Name = "Onbekend" };
                var map = new Dictionary<string, string>
                {
                    ["RequestID"] = request.RequestID.ToString(),
                    ["RequesterName"] = requester.DisplayName,
                    ["Decision"] = approval.Decision,
                    ["DecisionDate"] = DateTime.UtcNow.ToString("O"),
                    ["Comment"] = approval.Comment ?? string.Empty,
                    ["LeaveType"] = leaveType.Name,
                    ["StartDate"] = request.StartDate.ToString("yyyy-MM-dd"),
                    ["EndDate"] = request.EndDate.ToString("yyyy-MM-dd")
                };
                var body = await _templates.RenderAsync("DecisionNotification", map);
                var subject = ExtractSubject(body, out var content);
                await _email.SendAsync(requester.Email, subject, content);
            }
        }
        catch { }

        return Ok();
    }

    [HttpGet("approver-id")]
    [Authorize]
    public async Task<IActionResult> GetApproverId()
    {
        var adId = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(adId)) return Unauthorized();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adId);
        if (user == null) return NotFound("User not found.");
        var approver = await _db.Approvers.FirstOrDefaultAsync(a => a.UserID == user.UserID);
        if (approver == null) return NotFound("Approver not found.");
        return Ok(new { approver.ApproverID });
    }

    private static string ExtractSubject(string bodyWithSubject, out string content)
    {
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

