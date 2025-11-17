using System.Security.Claims;
using LeaveApp.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/user")]
public class CurrentUserController : ControllerBase
{
    private readonly AppDbContext _db;

    public CurrentUserController(AppDbContext db)
    {
        _db = db;
    }

    // Returns the maximum role level for the current authenticated user
    [HttpGet("role-level")]
    [Authorize]
    public async Task<IActionResult> GetRoleLevel()
    {
        var adId = User.FindFirst(ClaimTypes.Name)?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(adId)) return Unauthorized();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.ADIdentifier == adId);
        if (user == null) return Ok(new { level = 0 });

        // Get the maximum role level assigned to this user (0 if none)
        // Use explicit join and nullable projection to ensure EF can translate
        var maxLevelNullable = await (from ur in _db.UserRoles
                                      join r in _db.Roles on ur.RoleID equals r.RoleID
                                      where ur.UserID == user.UserID
                                      select (int?)r.Level)
                                     .MaxAsync();
        var level = maxLevelNullable ?? 0;

        return Ok(new { level });
    }
}
