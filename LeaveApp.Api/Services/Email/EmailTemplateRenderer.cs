namespace LeaveApp.Api.Services.Email;

public interface IEmailTemplateRenderer
{
    Task<string> RenderAsync(string templateName, IDictionary<string, string> values, CancellationToken ct = default);
}

public class EmailTemplateRenderer : IEmailTemplateRenderer
{
    private readonly string _templatesDir;

    public EmailTemplateRenderer(IWebHostEnvironment env)
    {
        _templatesDir = Path.Combine(env.ContentRootPath, "EmailTemplates");
        Directory.CreateDirectory(_templatesDir);
    }

    public async Task<string> RenderAsync(string templateName, IDictionary<string, string> values, CancellationToken ct = default)
    {
        var path = Path.Combine(_templatesDir, templateName + ".txt");
        if (!File.Exists(path))
        {
            return $"[Missing template '{templateName}']";
        }
        var content = await File.ReadAllTextAsync(path, ct);
        foreach (var kvp in values)
        {
            content = content.Replace("{{" + kvp.Key + "}}", kvp.Value ?? string.Empty);
        }
        return content;
    }
}