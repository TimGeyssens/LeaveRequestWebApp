using System.Security.Claims;
using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/user/preferences")]
public class UserPreferencesController : ControllerBase
{
    private readonly AppDbContext _db;

    public UserPreferencesController(AppDbContext db)
    {
        _db = db;
    }

    // Returns the authenticated user's work preferences (all departments, days)
    [HttpGet]
    [Authorize]
    public async Task<ActionResult<IEnumerable<UserWorkPreference>>> Get()
    {
        var adIdentifier = User.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(adIdentifier)) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adIdentifier);
        if (user == null) return Ok(new List<UserWorkPreference>()); // none yet

        var prefs = await _db.UserWorkPreferences
            .Where(p => p.UserID == user.UserID)
            .ToListAsync();

        return Ok(prefs);
    }

    // Replaces the authenticated user's work preferences with the provided list
    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Save([FromBody] List<UserWorkPreference> preferences)
    {
        var adIdentifier = User.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(adIdentifier)) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adIdentifier);
        if (user == null) return NotFound("User not found.");

        var existing = await _db.UserWorkPreferences
            .Where(p => p.UserID == user.UserID)
            .ToListAsync();
        if (existing.Count > 0)
        {
            _db.UserWorkPreferences.RemoveRange(existing);
        }

        foreach (var p in preferences)
        {
            p.UserID = user.UserID; // enforce ownership
            _db.UserWorkPreferences.Add(p);
        }

        // Synchronize UserDepartments membership with selected departments
        var selectedDeptIds = preferences.Select(p => p.DepartmentID).Distinct().ToList();
        var userDepts = await _db.UserDepartments.Where(ud => ud.UserID == user.UserID).ToListAsync();

        // Remove departments no longer selected
        var toRemove = userDepts.Where(ud => !selectedDeptIds.Contains(ud.DepartmentID)).ToList();
        if (toRemove.Count > 0)
            _db.UserDepartments.RemoveRange(toRemove);

        // Add departments newly selected
        var existingDeptIds = userDepts.Select(ud => ud.DepartmentID).ToHashSet();
        var toAdd = selectedDeptIds.Where(id => !existingDeptIds.Contains(id))
                                   .Select(id => new UserDepartment { UserID = user.UserID, DepartmentID = id })
                                   .ToList();
        if (toAdd.Count > 0)
            _db.UserDepartments.AddRange(toAdd);

        await _db.SaveChangesAsync();
        return Ok();
    }
    [HttpGet("settings")]
    [Authorize]
    public async Task<ActionResult<UserPreferenceSettingsDto>> GetSettings()
    {
        var adIdentifier = User.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(adIdentifier)) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adIdentifier);
        if (user == null)
        {
            return Ok(new UserPreferenceSettingsDto { IncludeHolidays = false });
        }

        var settings = await _db.UserPreferenceSettings.FirstOrDefaultAsync(s => s.UserID == user.UserID);
        return Ok(new UserPreferenceSettingsDto { IncludeHolidays = settings?.IncludeHolidays ?? false });
    }

    [HttpPost("include-holidays")]
    [Authorize]
    public async Task<IActionResult> SetIncludeHolidays([FromBody] UserPreferenceSettingsDto dto)
    {
        var adIdentifier = User.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(adIdentifier)) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adIdentifier);
        if (user == null) return NotFound("User not found.");

        var settings = await _db.UserPreferenceSettings.FirstOrDefaultAsync(s => s.UserID == user.UserID);
        if (settings == null)
        {
            settings = new UserPreferenceSettings { UserID = user.UserID, IncludeHolidays = dto.IncludeHolidays };
            _db.UserPreferenceSettings.Add(settings);
        }
        else
        {
            settings.IncludeHolidays = dto.IncludeHolidays;
        }

        await _db.SaveChangesAsync();
        return Ok();
    }

    public sealed class UserPreferenceSettingsDto
    {
        public bool IncludeHolidays { get; set; }
    }
}
