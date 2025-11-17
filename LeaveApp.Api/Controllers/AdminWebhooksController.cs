using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/admin/webhooks")]
public class AdminWebhooksController : ControllerBase
{
    private readonly AppDbContext _db;

    public AdminWebhooksController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> GetAll()
    {
        var list = await _db.WebhookSubscriptions
            .OrderBy(w => w.Event)
            .ThenBy(w => w.WebhookSubscriptionID)
            .ToListAsync();
        return Ok(list);
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Create([FromBody] WebhookSubscription webhook)
    {
        if (webhook == null)
        {
            return BadRequest();
        }

        if (string.IsNullOrWhiteSpace(webhook.Event) || string.IsNullOrWhiteSpace(webhook.Url))
        {
            return BadRequest("Event and Url are required.");
        }

        webhook.WebhookSubscriptionID = 0;
        webhook.CreatedAtUtc = DateTime.UtcNow;

        _db.WebhookSubscriptions.Add(webhook);
        await _db.SaveChangesAsync();
        return Ok(webhook);
    }

    [HttpPut("{id:int}")]
    [Authorize]
    public async Task<IActionResult> Update(int id, [FromBody] WebhookSubscription update)
    {
        var existing = await _db.WebhookSubscriptions.FindAsync(id);
        if (existing == null)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(update.Event) || string.IsNullOrWhiteSpace(update.Url))
        {
            return BadRequest("Event and Url are required.");
        }

        existing.Event = update.Event;
        existing.Url = update.Url;
        existing.Secret = update.Secret;
        existing.IsActive = update.IsActive;
        existing.Description = update.Description;

        await _db.SaveChangesAsync();
        return Ok(existing);
    }

    [HttpDelete("{id:int}")]
    [Authorize]
    public async Task<IActionResult> Delete(int id)
    {
        var existing = await _db.WebhookSubscriptions.FindAsync(id);
        if (existing == null)
        {
            return NotFound();
        }

        _db.WebhookSubscriptions.Remove(existing);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
