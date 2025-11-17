
using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using LeaveApp.Api.Services.Webhooks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UserRolesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebhookDispatcher _webhooks;

    public UserRolesController(AppDbContext db, IWebhookDispatcher webhooks)
    {
        _db = db;
        _webhooks = webhooks;
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> GetAll()
    {
        var userRoles = await _db.UserRoles.Include(ur => ur.User).Include(ur => ur.Role).ToListAsync();
        return Ok(userRoles);
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> AssignRole([FromBody] UserRole userRole)
    {
        var previousMax = await GetMaxRoleLevelAsync(userRole.UserID);

        _db.UserRoles.Add(userRole);
        await _db.SaveChangesAsync();

        await DispatchUserRolesChanged(userRole.UserID, previousMax);

        return Ok(userRole);
    }

    // Batch set roles for a user in a single request
    public record SetUserRolesDto(int UserID, List<int> RoleIDs);

    [HttpPost("batch")]
    [Authorize]
    public async Task<IActionResult> SetUserRoles([FromBody] SetUserRolesDto dto)
    {
        var previousMax = await GetMaxRoleLevelAsync(dto.UserID);

        var existing = await _db.UserRoles.Where(ur => ur.UserID == dto.UserID).ToListAsync();
        var existingSet = existing.Select(ur => ur.RoleID).ToHashSet();
        var desiredSet = (dto.RoleIDs ?? new List<int>()).ToHashSet();

        var toAdd = desiredSet.Except(existingSet).ToList();
        var toRemove = existingSet.Except(desiredSet).ToList();

        if (toAdd.Count > 0)
        {
            var newLinks = toAdd.Select(rid => new UserRole { UserID = dto.UserID, RoleID = rid }).ToList();
            _db.UserRoles.AddRange(newLinks);
        }

        if (toRemove.Count > 0)
        {
            var removeLinks = existing.Where(ur => toRemove.Contains(ur.RoleID)).ToList();
            _db.UserRoles.RemoveRange(removeLinks);
        }

        await _db.SaveChangesAsync();

        await DispatchUserRolesChanged(dto.UserID, previousMax);

        var result = await _db.UserRoles.Where(ur => ur.UserID == dto.UserID).ToListAsync();
        return Ok(result);
    }

    [HttpDelete("{id}")]
    [Authorize]
    public async Task<IActionResult> RemoveRole(int id)
    {
        var userRole = await _db.UserRoles.FindAsync(id);
        if (userRole == null) return NotFound();

        var userId = userRole.UserID;
        var previousMax = await GetMaxRoleLevelAsync(userId);

        _db.UserRoles.Remove(userRole);
        await _db.SaveChangesAsync();

        await DispatchUserRolesChanged(userId, previousMax);

        return NoContent();
    }

    private async Task<int> GetMaxRoleLevelAsync(int userId)
    {
        var maxLevelNullable = await (from ur in _db.UserRoles
                                      join r in _db.Roles on ur.RoleID equals r.RoleID
                                      where ur.UserID == userId
                                      select (int?)r.Level).MaxAsync();
        return maxLevelNullable ?? 0;
    }

    private async Task DispatchUserRolesChanged(int userId, int previousMaxLevel)
    {
        try
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.UserID == userId);
            if (user == null) return;

            var roles = await (from ur in _db.UserRoles
                               join r in _db.Roles on ur.RoleID equals r.RoleID
                               where ur.UserID == userId
                               select new
                               {
                                   r.RoleID,
                                   r.Name,
                                   r.Level
                               }).ToListAsync();

            var currentMax = roles.Count == 0 ? 0 : roles.Max(r => r.Level);

            await _webhooks.DispatchAsync(WebhookEventNames.UserRolesUpdated, new
            {
                user = new { user.UserID, user.ADIdentifier, user.DisplayName, user.Email },
                roles
            });

            // Fire coordinator event when user crosses level >= 2 threshold
            if (previousMaxLevel < 2 && currentMax >= 2)
            {
                await _webhooks.DispatchAsync(WebhookEventNames.UserCoordinatorAssigned, new
                {
                    user = new { user.UserID, user.ADIdentifier, user.DisplayName, user.Email },
                    roles,
                    previousMaxLevel,
                    currentMax
                });
            }
        }
        catch
        {
            // ignore webhook errors
        }
    }
}
