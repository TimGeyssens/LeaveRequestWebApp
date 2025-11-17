using LeaveApp.Web;
using LeaveApp.Web.Components;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();


builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<ForwardAuthCookieHandler>();
builder.Services.AddTransient<HttpUnauthorizedHandler>();

builder.Services.AddHttpClient("LeaveAppApi", client =>
{
    client.BaseAddress = new Uri(builder.Configuration.GetSection("ApiBaseUrl").Get<string>()  ?? "https://localhost:7293/");
})
.AddHttpMessageHandler<ForwardAuthCookieHandler>()
.AddHttpMessageHandler<HttpUnauthorizedHandler>();

builder.Services.AddScoped(sp => sp.GetRequiredService<IHttpClientFactory>().CreateClient("LeaveAppApi"));
builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton<ToastService>();
builder.Services.AddSingleton<RequestModalService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();


app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
