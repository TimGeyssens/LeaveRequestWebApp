using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/calendar")]
public class CalendarController : ControllerBase
{
    private readonly AppDbContext _db;

    public CalendarController(AppDbContext db)
    {
        _db = db;
    }

    // GET /api/calendar/holidays?year=2025&month=5
    [HttpGet("holidays")]
    [Authorize]
    public async Task<IActionResult> GetHolidays([FromQuery] int year, [FromQuery] int month)
    {
        if (year <= 0 || month <= 0 || month > 12)
        {
            var now = DateTime.UtcNow;
            year = year <= 0 ? now.Year : year;
            month = (month <= 0 || month > 12) ? now.Month : month;
        }
        var start = new DateTime(year, month, 1);
        var end = start.AddMonths(1).AddDays(-1);

        var items = await _db.CalendarDayTypes
            .Where(c => c.Type == "Holiday" && c.Date >= start && c.Date <= end)
            .Select(c => new HolidayDto { Date = c.Date, Description = c.Description })
            .OrderBy(c => c.Date)
            .ToListAsync();

        return Ok(items);
    }

    public class HolidayDto
    {
        public DateTime Date { get; set; }
        public string Description { get; set; } = string.Empty;
    }
}
