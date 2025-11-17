
using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using LeaveApp.Api.Services.Webhooks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebhookDispatcher _webhooks;

    public UsersController(AppDbContext context, IWebhookDispatcher webhooks)
    {
        _db = context;
        _webhooks = webhooks;
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> GetAll()
    {
        var users = await _db.Users.ToListAsync();
        return Ok(users);
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Create([FromBody] User user)
    {
        // Create user
        _db.Users.Add(user);

        // Try to find a default role with Level = 1 and assign it automatically
        var defaultRole = await _db.Roles.FirstOrDefaultAsync(r => r.Level == 1);
        if (defaultRole != null)
        {
            var link = new UserRole
            {
                User = user,
                RoleID = defaultRole.RoleID
            };
            _db.UserRoles.Add(link);
        }

        await _db.SaveChangesAsync();

        try
        {
            await _webhooks.DispatchAsync(WebhookEventNames.UserCreated, new
            {
                user.UserID,
                user.ADIdentifier,
                user.DisplayName,
                user.Email
            });
        }
        catch
        {
            // ignore webhook errors
        }

        return Ok(user);
    }

    [HttpDelete("{id}")]
    [Authorize]
    public async Task<IActionResult> Delete(int id)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound();
        _db.Users.Remove(user);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
