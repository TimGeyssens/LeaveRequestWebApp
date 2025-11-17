using LeaveApp.Api.Services.ActivityLog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/admin/logs")]
public class AdminLogsController : ControllerBase
{
    private readonly IActivityLogger _logger;

    public AdminLogsController(IActivityLogger logger)
    {
        _logger = logger;
    }

    [HttpGet]
    [Authorize]
    public IActionResult Get([FromQuery] int count = 200)
    {
        count = Math.Clamp(count, 1, 2000);
        if (_logger is FileActivityLogger file)
        {
            var data = file.ReadTail(count)
                .Select(e => new
                {
                    e.TimestampUtc,
                    e.Category,
                    e.Message,
                    e.User,
                    Data = e.Data == null ? null : System.Text.Json.JsonSerializer.Serialize(e.Data)
                })
                .ToList();
            return Ok(data);
        }
        return Ok(new object[0]);
    }
}
