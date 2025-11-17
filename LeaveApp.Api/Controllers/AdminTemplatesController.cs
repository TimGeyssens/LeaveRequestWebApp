using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/admin/templates")]
public class AdminTemplatesController : ControllerBase
{
    private readonly string _templatesDir;

    public AdminTemplatesController(IWebHostEnvironment env)
    {
        _templatesDir = Path.Combine(env.ContentRootPath, "EmailTemplates");
        Directory.CreateDirectory(_templatesDir);
    }

    [HttpGet]
    [Authorize]
    public IActionResult List()
    {
        var files = Directory.EnumerateFiles(_templatesDir, "*.txt")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(x => x)
            .ToList();
        return Ok(files);
    }

    [HttpGet("{name}")]
    [Authorize]
    public async Task<IActionResult> Get(string name)
    {
        var path = SafePath(name);
        if (!System.IO.File.Exists(path)) return NotFound();
        var content = await System.IO.File.ReadAllTextAsync(path);
        return Content(content, "text/plain");
    }

    public record TemplateUpdateDto(string Content);

    [HttpPut("{name}")]
    [Authorize]
    public async Task<IActionResult> Save(string name, [FromBody] TemplateUpdateDto dto)
    {
        var path = SafePath(name);
        await System.IO.File.WriteAllTextAsync(path, dto.Content ?? string.Empty);
        return Ok();
    }

    private string SafePath(string name)
    {
        var fileName = Path.GetFileNameWithoutExtension(name) + ".txt";
        var path = Path.Combine(_templatesDir, fileName);
        // Normalize to prevent traversal
        var full = Path.GetFullPath(path);
        if (!full.StartsWith(Path.GetFullPath(_templatesDir), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid template name.");
        return full;
    }
}
