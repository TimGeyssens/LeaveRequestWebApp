using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;

namespace LeaveApp.Web;

// Delegating handler that redirects to login when a 401 Unauthorized is returned
public class HttpUnauthorizedHandler : DelegatingHandler
{
    private readonly NavigationManager _nav;

    public HttpUnauthorizedHandler(NavigationManager nav)
    {
        _nav = nav;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            // Redirect to login and force a reload to re-initialize the auth state
            try { _nav.NavigateTo("/inloggen", forceLoad: true); } catch { }
        }
        return response;
    }
}
