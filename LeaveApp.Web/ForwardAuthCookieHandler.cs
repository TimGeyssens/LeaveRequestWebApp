using Microsoft.AspNetCore.Http;

namespace LeaveApp.Web;

public class ForwardAuthCookieHandler : DelegatingHandler
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ForwardAuthCookieHandler(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var ctx = _httpContextAccessor.HttpContext;
        if (ctx != null && ctx.Request.Cookies.TryGetValue("LeaveApp.Auth", out var cookieValue))
        {
            // Append/replace Cookie header with our auth cookie so API sees the authenticated user
            var pair = $"LeaveApp.Auth={cookieValue}";
            var existing = request.Headers.TryGetValues("Cookie", out var values) ? string.Join("; ", values) : null;
            request.Headers.Remove("Cookie");
            if (!string.IsNullOrEmpty(existing))
            {
                request.Headers.Add("Cookie", existing + "; " + pair);
            }
            else
            {
                request.Headers.Add("Cookie", pair);
            }
        }
        return base.SendAsync(request, cancellationToken);
    }
}
