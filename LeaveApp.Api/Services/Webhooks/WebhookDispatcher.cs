using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LeaveApp.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LeaveApp.Api.Services.Webhooks;

public interface IWebhookDispatcher
{
    Task DispatchAsync(string @event, object payload, CancellationToken ct = default);
}

public class WebhookDispatcher : IWebhookDispatcher
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WebhookDispatcher> _logger;

    public WebhookDispatcher(AppDbContext db, IHttpClientFactory httpClientFactory, ILogger<WebhookDispatcher> logger)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task DispatchAsync(string @event, object payload, CancellationToken ct = default)
    {
        var subs = await _db.WebhookSubscriptions
            .Where(w => w.IsActive && w.Event == @event)
            .ToListAsync(ct);

        if (subs.Count == 0)
        {
            return;
        }

        var envelope = new
        {
            Event = @event,
            TimestampUtc = DateTime.UtcNow,
            Data = payload
        };
        var json = JsonSerializer.Serialize(envelope, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        });

        foreach (var sub in subs)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, sub.Url);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                if (!string.IsNullOrWhiteSpace(sub.Secret))
                {
                    var signature = ComputeSignature(json, sub.Secret!);
                    content.Headers.Add("X-LeaveApp-Signature", signature);
                }

                req.Content = content;

                var client = _httpClientFactory.CreateClient("webhooks");
                var resp = await client.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Webhook delivery failed for {Event} to {Url} with status {Status}",
                        @event, sub.Url, resp.StatusCode);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending webhook for {Event} to {Url}", @event, sub.Url);
            }
        }
    }

    private static string ComputeSignature(string body, string secret)
    {
        var key = Encoding.UTF8.GetBytes(secret);
        var data = Encoding.UTF8.GetBytes(body);
        using var hmac = new HMACSHA256(key);
        var hash = hmac.ComputeHash(data);
        return "sha256=" + Convert.ToHexString(hash).ToLowerInvariant();
    }
}
