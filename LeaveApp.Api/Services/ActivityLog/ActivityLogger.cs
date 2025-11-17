using System.Text.Json;

namespace LeaveApp.Api.Services.ActivityLog;

public interface IActivityLogger
{
    Task LogAsync(string category, string message, object? data = null, string? user = null, CancellationToken ct = default);
}

public record ActivityLogEntry(DateTime TimestampUtc, string Category, string Message, string? User, object? Data);

public class FileActivityLogger : IActivityLogger
{
    private readonly string _logFile;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileActivityLogger(IWebHostEnvironment env)
    {
        var dir = Path.Combine(env.ContentRootPath, "Logs");
        Directory.CreateDirectory(dir);
        _logFile = Path.Combine(dir, "activity.log");
    }

    public async Task LogAsync(string category, string message, object? data = null, string? user = null, CancellationToken ct = default)
    {
        var entry = new ActivityLogEntry(DateTime.UtcNow, category, message, user, data);
        var json = JsonSerializer.Serialize(entry, new JsonSerializerOptions { WriteIndented = false });
        await _gate.WaitAsync(ct);
        try
        {
            await File.AppendAllTextAsync(_logFile, json + Environment.NewLine, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public IEnumerable<ActivityLogEntry> ReadTail(int count)
    {
        if (!File.Exists(_logFile)) yield break;
        // Read last lines efficiently
        var lines = File.ReadLines(_logFile).Reverse().Take(count).Reverse();
        foreach (var line in lines)
        {
            ActivityLogEntry? e = null;
            try { e = JsonSerializer.Deserialize<ActivityLogEntry>(line); } catch { }
            if (e != null) yield return e;
        }
    }
}
