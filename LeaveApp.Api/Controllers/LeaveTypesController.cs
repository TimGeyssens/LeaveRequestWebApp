using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class LeaveTypesController : ControllerBase
{
    private readonly AppDbContext _db;

    public LeaveTypesController(AppDbContext db)
    {
        _db = db;
    }

    // GET: api/leavetypes
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> GetAll()
    {
        var types = await _db.LeaveTypes
            .OrderBy(t => t.Name)
            .ToListAsync();
        return Ok(types);
    }

    // GET: api/leavetypes/{id}
    [HttpGet("{id}")]
    [Authorize]
    public async Task<IActionResult> Get(int id)
    {
        var type = await _db.LeaveTypes.FindAsync(id);
        return type == null ? NotFound() : Ok(type);
    }

    // POST: api/leavetypes
    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Create([FromBody] LeaveType leaveType)
    {
        if (string.IsNullOrWhiteSpace(leaveType.Name))
        {
            return BadRequest("Name is required");
        }
        _db.LeaveTypes.Add(leaveType);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = leaveType.LeaveTypeID }, leaveType);
    }

    // PUT: api/leavetypes/{id}
    [HttpPut("{id}")]
    [Authorize]
    public async Task<IActionResult> Update(int id, [FromBody] LeaveType updated)
    {
        var type = await _db.LeaveTypes.FindAsync(id);
        if (type == null) return NotFound();

        type.Name = updated.Name;
        type.Description = updated.Description;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // DELETE: api/leavetypes/{id}
    [HttpDelete("{id}")]
    [Authorize]
    public async Task<IActionResult> Delete(int id)
    {
        var type = await _db.LeaveTypes.FindAsync(id);
        if (type == null) return NotFound();

        _db.LeaveTypes.Remove(type);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
