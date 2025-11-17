using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "LeaveApp API",
        Version = "v1"
    });
});

// Authentication & Authorization (Cookie + Windows/Negotiate)
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        // Ensure the auth ticket lasts at least an hour and refreshes with activity
        options.ExpireTimeSpan = TimeSpan.FromHours(1);
        options.SlidingExpiration = true;
        options.Cookie.Name = "LeaveApp.Auth";

        options.Events.OnRedirectToLogin = ctx =>
        {
            // APIs should return 401 instead of HTML redirects
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };

        // Cross-site cookie support between Web (7006) and API (7293)
        options.Cookie.SameSite = SameSiteMode.None;
        // Use HTTPS in dev; 'Always' keeps the cookie secure in prod too
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    })
    .AddNegotiate();

builder.Services.AddAuthorization();

// EF Core DbContext
var defaultConnection = builder.Configuration.GetConnectionString("DefaultConnection");
var hasDefaultConnection = !string.IsNullOrWhiteSpace(defaultConnection);

if (hasDefaultConnection)
{
    builder.Services.AddDbContext<LeaveApp.Api.Data.AppDbContext>(options =>
    {
        options.UseSqlServer(defaultConnection);
    });

    // Webhook infrastructure (requires database)
    builder.Services.AddHttpClient("webhooks");
    builder.Services.AddScoped<LeaveApp.Api.Services.Webhooks.IWebhookDispatcher, LeaveApp.Api.Services.Webhooks.WebhookDispatcher>();
}
else
{
    // When no database is configured, use a no-op webhook dispatcher
    builder.Services.AddSingleton<LeaveApp.Api.Services.Webhooks.IWebhookDispatcher, LeaveApp.Api.Services.Webhooks.NullWebhookDispatcher>();
}

// CORS for SPA (single consolidated policy)
const string CorsPolicy = "Spa";
builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsPolicy, policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? new[] { "https://localhost:7006", "https://127.0.0.1:7006" };
        policy.WithOrigins(origins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

builder.Services.AddControllers();
builder.Services.AddSingleton<LeaveApp.Api.Services.ActivityLog.IActivityLogger, LeaveApp.Api.Services.ActivityLog.FileActivityLogger>();


// Email infrastructure
builder.Services.Configure<LeaveApp.Api.Services.Email.EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<LeaveApp.Api.Services.Email.IEmailTemplateRenderer, LeaveApp.Api.Services.Email.EmailTemplateRenderer>();
builder.Services.AddSingleton<LeaveApp.Api.Services.Email.IEmailSender>(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>().GetSection("Email");
    var mode = cfg["Mode"] ?? "File";
    var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LeaveApp.Api.Services.Email.EmailOptions>>();
    if (string.Equals(mode, "Smtp", StringComparison.OrdinalIgnoreCase))
    {
        return new LeaveApp.Api.Services.Email.SmtpEmailSender(opts);
    }
    else
    {
        var env = sp.GetRequiredService<IWebHostEnvironment>();
        return new LeaveApp.Api.Services.Email.FileEmailSender(opts, env);
    }
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "LeaveApp API v1");
    });
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.UseCors(CorsPolicy);

app.MapControllers();

// Apply EF Core migrations automatically at startup when a connection string is configured
var runtimeConnection = app.Services.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection");
if (!string.IsNullOrWhiteSpace(runtimeConnection))
{
    using (var scope = app.Services.CreateScope())
    {
        try
        {
            var db = scope.ServiceProvider.GetRequiredService<LeaveApp.Api.Data.AppDbContext>();
            db.Database.Migrate();

            // Seed Belgian bank holidays for 2025 and 2026 if not present
            try
            {
                var holidays = new (DateTime Date, string Description)[]
                {
                    // 2025
                    (new DateTime(2025,1,1), "Nieuwjaar"),
                    (new DateTime(2025,4,21), "Paasmaandag"),
                    (new DateTime(2025,5,1), "Dag van de Arbeid"),
                    (new DateTime(2025,5,29), "Onze-Lieve-Heer Hemelvaart"),
                    (new DateTime(2025,6,9), "Pinkstermaandag"),
                    (new DateTime(2025,7,21), "Nationale feestdag"),
                    (new DateTime(2025,8,15), "Onze-Lieve-Vrouw Hemelvaart"),
                    (new DateTime(2025,11,1), "Allerheiligen"),
                    (new DateTime(2025,11,11), "Wapenstilstand"),
                    (new DateTime(2025,12,25), "Kerstmis"),
                    // 2026
                    (new DateTime(2026,1,1), "Nieuwjaar"),
                    (new DateTime(2026,4,6), "Paasmaandag"),
                    (new DateTime(2026,5,1), "Dag van de Arbeid"),
                    (new DateTime(2026,5,14), "Onze-Lieve-Heer Hemelvaart"),
                    (new DateTime(2026,5,25), "Pinkstermaandag"),
                    (new DateTime(2026,7,21), "Nationale feestdag"),
                    (new DateTime(2026,8,15), "Onze-Lieve-Vrouw Hemelvaart"),
                    (new DateTime(2026,11,1), "Allerheiligen"),
                    (new DateTime(2026,11,11), "Wapenstilstand"),
                    (new DateTime(2026,12,25), "Kerstmis"),
                };

                var existingDates = db.CalendarDayTypes
                    .Where(c => c.Type == "Holiday")
                    .Select(c => c.Date.Date)
                    .ToHashSet();

                var toInsert = holidays.Where(h => !existingDates.Contains(h.Date.Date))
                    .Select(h => new LeaveApp.Api.Models.CalendarDayType
                    {
                        Date = h.Date,
                        Type = "Holiday",
                        Description = h.Description
                    })
                    .ToList();

                if (toInsert.Count > 0)
                {
                    db.CalendarDayTypes.AddRange(toInsert);
                    db.SaveChanges();
                }
            }
            catch { }
        }
        catch { }
    }
}

app.Run();
