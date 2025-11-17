using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Mail;

namespace LeaveApp.Api.Services.Email;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

public class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    public SmtpEmailSender(IOptions<EmailOptions> options)
    {
        _options = options.Value;
    }
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        using var client = new SmtpClient(_options.Smtp.Host, _options.Smtp.Port)
        {
            EnableSsl = _options.Smtp.EnableSsl
        };
        if (!string.IsNullOrWhiteSpace(_options.Smtp.User))
        {
            client.Credentials = new NetworkCredential(_options.Smtp.User, _options.Smtp.Password);
        }
        using var msg = new MailMessage(_options.From, to, subject, body) { IsBodyHtml = false };
        await client.SendMailAsync(msg);
    }
}

public class FileEmailSender : IEmailSender
{
    private readonly string _dir;
    private readonly string _from;
    public FileEmailSender(IOptions<EmailOptions> options, IWebHostEnvironment env)
    {
        _from = options.Value.From;
        _dir = Path.IsPathRooted(options.Value.File.Directory)
            ? options.Value.File.Directory
            : Path.Combine(env.ContentRootPath, options.Value.File.Directory);
        Directory.CreateDirectory(_dir);
    }

    public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        var filename = Path.Combine(_dir, $"{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{San(to)}.txt");
        var content = $"From: {_from}\nTo: {to}\nSubject: {subject}\nDate: {DateTime.UtcNow:O}\n\n{body}";
        return File.WriteAllTextAsync(filename, content, ct);
    }

    private static string San(string s) => string.Join("_", s.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
}
