using System.Text.Json;
using System.Text.Json.Nodes;
using LeaveApp.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class InstallController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _env;

    private bool IsLocked
    {
        get
        {
            return bool.TryParse(_configuration["Install:Locked"], out var locked) && locked;
        }
    }

    public InstallController(IConfiguration configuration, IWebHostEnvironment env)
    {
        _configuration = configuration;
        _env = env;
    }

    public sealed record ConnectionRequest(string ConnectionString);

    /// <summary>
    /// Returns whether the API has a configured and working DefaultConnection.
    /// </summary>
    [HttpGet("status")]
    [AllowAnonymous]
    public async Task<IActionResult> Status()
    {
        if (IsLocked)
        {
            return Forbid("Installer is locked.");
        }

        var conn = _configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(conn))
        {
            return Ok(new
            {
                configured = false,
                hasConnectionString = false,
                message = "No DefaultConnection configured."
            });
        }

        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(conn)
                .Options;
            await using var db = new AppDbContext(options);
            var canConnect = await db.Database.CanConnectAsync();
            return Ok(new
            {
                configured = canConnect,
                hasConnectionString = true,
                message = canConnect ? "Connection OK." : "Configured connection string cannot connect to the database."
            });
        }
        catch (Exception ex)
        {
            return Ok(new
            {
                configured = false,
                hasConnectionString = true,
                message = $"Error testing connection: {ex.Message}"
            });
        }
    }

    /// <summary>
    /// Tests a provided connection string without changing configuration.
    /// </summary>
    [HttpPost("test")]
    [AllowAnonymous]
    public async Task<IActionResult> TestConnection([FromBody] ConnectionRequest request)
    {
        if (IsLocked)
        {
            return Forbid("Installer is locked.");
        }

        if (request is null || string.IsNullOrWhiteSpace(request.ConnectionString))
        {
            return BadRequest("ConnectionString is required.");
        }

        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(request.ConnectionString)
                .Options;
            await using var db = new AppDbContext(options);
            var canConnect = await db.Database.CanConnectAsync();
            if (!canConnect)
            {
                return BadRequest(new { ok = false, message = "Cannot connect to database with the provided connection string." });
            }

            return Ok(new { ok = true, message = "Connection successful." });
        }
        catch (Exception ex)
        {
            return BadRequest(new { ok = false, message = ex.Message });
        }
    }

    /// <summary>
    /// Applies the provided connection string: tests it, runs migrations, and persists it to appsettings.json.
    /// You should restart the API after a successful call so the new connection string is picked up by Program.cs.
    /// </summary>
    [HttpPost("apply")]
    [AllowAnonymous]
    public async Task<IActionResult> Apply([FromBody] ConnectionRequest request)
    {
        if (IsLocked)
        {
            return Forbid("Installer is locked.");
        }

        if (request is null || string.IsNullOrWhiteSpace(request.ConnectionString))
        {
            return BadRequest("ConnectionString is required.");
        }

        // 1. Test + migrate using the provided connection string
        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(request.ConnectionString)
                .Options;

            await using var db = new AppDbContext(options);

            // Test connectivity first
            if (!await db.Database.CanConnectAsync())
            {
                return BadRequest(new { ok = false, message = "Cannot connect to database with the provided connection string." });
            }

            // Run migrations
            await db.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            return BadRequest(new { ok = false, message = $"Error applying migrations: {ex.Message}" });
        }

        // 2. Persist connection string to appsettings.json
        try
        {
            PersistConnectionString(request.ConnectionString);
        }
        catch (Exception ex)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new { ok = false, message = $"Migrations succeeded but saving to appsettings.json failed: {ex.Message}" });
        }

        return Ok(new { ok = true, message = "Connection string saved and migrations applied. Please restart the API." });
    }

    private void PersistConnectionString(string connectionString)
    {
        var appSettingsPath = Path.Combine(_env.ContentRootPath, "appsettings.json");
        if (!System.IO.File.Exists(appSettingsPath))
        {
            throw new FileNotFoundException($"appsettings.json not found at '{appSettingsPath}'");
        }

        var json = System.IO.File.ReadAllText(appSettingsPath);
        JsonNode? rootNode = JsonNode.Parse(json);
        if (rootNode is null || rootNode is not JsonObject root)
        {
            throw new InvalidOperationException("appsettings.json does not contain a valid JSON object.");
        }

        if (root["ConnectionStrings"] is not JsonObject connStrings)
        {
            connStrings = new JsonObject();
            root["ConnectionStrings"] = connStrings;
        }

        connStrings["DefaultConnection"] = connectionString;

        // Mark installer as locked so endpoints are disabled after restart
        if (root["Install"] is not JsonObject installSection)
        {
            installSection = new JsonObject();
            root["Install"] = installSection;
        }
        installSection["Locked"] = true;

        var updated = root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true
        });

        System.IO.File.WriteAllText(appSettingsPath, updated);
    }
}
