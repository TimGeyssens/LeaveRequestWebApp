using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.DirectoryServices.Protocols;
using System.Net;
using System.Security.Claims;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IConfiguration _configuration;

    private readonly LeaveApp.Api.Services.ActivityLog.IActivityLogger _log;
    public AuthController(IConfiguration configuration, LeaveApp.Api.Services.ActivityLog.IActivityLogger log)
    {
        _configuration = configuration;
        _log = log;
    }

    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var name = User.Identity?.Name ?? "unknown";
        var displayName = User.FindFirst(ClaimTypes.GivenName)?.Value
                         ?? User.FindFirst("DisplayName")?.Value
                         ?? name;
        var email = User.FindFirst(ClaimTypes.Email)?.Value;
        var hasPhoto = string.Equals(User.FindFirst("HasPhoto")?.Value, "true", StringComparison.OrdinalIgnoreCase);
        return Ok(new
        {
            Name = name,
            DisplayName = displayName,
            Email = email,
            HasPhoto = hasPhoto,
            isAuthenticated = User.Identity?.IsAuthenticated == true
        });
        
    }

    public record LoginDto(string UserName, string Password);

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.UserName) || string.IsNullOrWhiteSpace(dto.Password))
        {
            return BadRequest("Username and password are required.");
        }

        var domain = _configuration["Auth:Domain"] ?? string.Empty;
        var dc = _configuration["Auth:DomainController"] ?? domain;
        var useLdaps = bool.TryParse(_configuration["Auth:UseLdaps"], out var ldaps) && ldaps;
        try
        {
            var identifier = useLdaps
                ? new LdapDirectoryIdentifier(dc, 636, false, false)
                : new LdapDirectoryIdentifier(dc, 389, false, false);

            using var connection = new LdapConnection(identifier)
            {
                AuthType = AuthType.Negotiate
            };
            connection.SessionOptions.SecureSocketLayer = useLdaps;
            connection.SessionOptions.ProtocolVersion = 3;
            if (useLdaps && HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
            {
                // Allow self-signed certs in dev
                connection.SessionOptions.VerifyServerCertificate += (conn, cert) => true;
            }

            var rawUser = dto.UserName?.Trim() ?? string.Empty;

            // If user typed a full identifier (DOMAIN\\user or user@domain), use it as-is.
            // Otherwise, treat it as a simple username and append @mpc.local for UPN-style logon.
            var userId = (rawUser.Contains('\\') || rawUser.Contains('@'))
                ? rawUser
                : $"{rawUser}@mpc.local";

            connection.Credential = new NetworkCredential(userId, dto.Password);

            connection.Bind();

            // Lookup user attributes (displayName, mail, thumbnailPhoto)
            string? displayName = null;
            string? email = null;
            bool hasPhoto = false;
            try
            {
                var baseDn = _configuration["Auth:BaseDn"] ?? string.Empty; // e.g. "DC=mpc,DC=local"
                if (!string.IsNullOrWhiteSpace(baseDn))
                {
                    var upn = userId.Contains('@') ? userId : null;
                    var sam = userId.Contains('\\') ? userId.Split('\\')[1] : userId.Split('@').FirstOrDefault() ?? userId;
                    var filter = $"(|(userPrincipalName={upn ?? string.Empty})(sAMAccountName={sam}))";
                    var attrs = new[] { "displayName", "mail", "thumbnailPhoto" };
                    var req = new SearchRequest(baseDn, filter, SearchScope.Subtree, attrs);
                    var resp = (SearchResponse)connection.SendRequest(req);
                    if (resp.Entries.Count > 0)
                    {
                        var entry = resp.Entries[0];
                        if (entry.Attributes.Contains("displayName"))
                            displayName = entry.Attributes["displayName"].GetValues(typeof(string)).Cast<string?>().FirstOrDefault();
                        if (entry.Attributes.Contains("mail"))
                            email = entry.Attributes["mail"].GetValues(typeof(string)).Cast<string?>().FirstOrDefault();
                        if (entry.Attributes.Contains("thumbnailPhoto"))
                            hasPhoto = entry.Attributes["thumbnailPhoto"].Count > 0;
                    }
                }
            }
            catch { }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, userId)
            };
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                claims.Add(new Claim(ClaimTypes.GivenName, displayName));
                claims.Add(new Claim("DisplayName", displayName));
            }
            if (!string.IsNullOrWhiteSpace(email))
            {
                claims.Add(new Claim(ClaimTypes.Email, email));
            }
            if (hasPhoto) claims.Add(new Claim("HasPhoto", "true"));

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    // Persist for at least 1 hour as requested
                    ExpiresUtc = DateTime.UtcNow.AddHours(1),
                    AllowRefresh = true
                });

            try { await _log.LogAsync("Auth.Login", "User logged in", null, userId); } catch { }
            return Ok(new { name = userId, isAuthenticated = true });
        }
        catch (Exception ex)
        {
           
            return Unauthorized();
        }
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        var userName = User.Identity?.Name;
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        try { await _log.LogAsync("Auth.Logout", "User logged out", null, userName); } catch { }
        return Ok();
    }

    [HttpGet("photo")]
    [Authorize]
    public IActionResult Photo()
    {
        // Try to bind with a service account to fetch thumbnailPhoto
        var domain = _configuration["Auth:Domain"] ?? string.Empty;
        var dc = _configuration["Auth:DomainController"] ?? domain;
        var useLdaps = bool.TryParse(_configuration["Auth:UseLdaps"], out var ldaps) && ldaps;
        var baseDn = _configuration["Auth:BaseDn"] ?? string.Empty;
        var bindUser = _configuration["Auth:BindUser"]; // e.g. DOMAIN\\serviceuser or UPN
        var bindPass = _configuration["Auth:BindPassword"];
        if (string.IsNullOrWhiteSpace(baseDn) || string.IsNullOrWhiteSpace(bindUser) || string.IsNullOrWhiteSpace(bindPass))
        {
            return NotFound();
        }
        try
        {
            var identifier = useLdaps
                ? new LdapDirectoryIdentifier(dc, 636, false, false)
                : new LdapDirectoryIdentifier(dc, 389, false, false);
            using var connection = new LdapConnection(identifier) { AuthType = AuthType.Negotiate };
            connection.SessionOptions.SecureSocketLayer = useLdaps;
            connection.SessionOptions.ProtocolVersion = 3;
            if (useLdaps && HttpContext.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
            {
                connection.SessionOptions.VerifyServerCertificate += (conn, cert) => true;
            }
            connection.Credential = new NetworkCredential(bindUser, bindPass);
            connection.Bind();

            var adName = User.Identity?.Name ?? string.Empty;
            var upn = adName.Contains('@') ? adName : null;
            var sam = adName.Contains('\\') ? adName.Split('\\')[1] : adName.Split('@').FirstOrDefault() ?? adName;
            var filter = $"(|(userPrincipalName={upn ?? string.Empty})(sAMAccountName={sam}))";
            var req = new SearchRequest(baseDn, filter, SearchScope.Subtree, new[] { "thumbnailPhoto" });
            var resp = (SearchResponse)connection.SendRequest(req);
            if (resp.Entries.Count == 0) return NotFound();
            var entry = resp.Entries[0];
            if (!entry.Attributes.Contains("thumbnailPhoto")) return NotFound();
            var photo = entry.Attributes["thumbnailPhoto"].GetValues(typeof(byte[])).Cast<byte[]?>().FirstOrDefault();
            if (photo == null || photo.Length == 0) return NotFound();
            return File(photo, "image/jpeg");
        }
        catch { return NotFound(); }
    }
}


