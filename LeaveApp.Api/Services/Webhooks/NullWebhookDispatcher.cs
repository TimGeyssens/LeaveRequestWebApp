using System.Threading;
using System.Threading.Tasks;

namespace LeaveApp.Api.Services.Webhooks;

/// <summary>
/// No-op implementation of <see cref="IWebhookDispatcher"/> used when no database is configured.
/// </summary>
public class NullWebhookDispatcher : IWebhookDispatcher
{
    public Task DispatchAsync(string @event, object payload, CancellationToken ct = default)
    {
        // Intentionally does nothing when webhooks are dispatched without a backing store.
        return Task.CompletedTask;
    }
}
