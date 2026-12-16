using HomeDashboard.Hosting;
using HomeDashboard.Security;
using Microsoft.Extensions.Hosting.WindowsServices;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // A published build (service or started by hand from any folder) serves appsettings.json and wwwroot from its
    // own folder; `dotnet run` keeps the project folder. Without this, a wrong working directory gives a blank page.
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() || Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"))
        ? AppContext.BaseDirectory
        : null,
});

// HOMEDASH_ prefixed variables override files, e.g. HOMEDASH_Calendar__Feeds__Work__Url.
builder.Configuration.AddEnvironmentVariables(prefix: "HOMEDASH_");

builder.Services.AddDashboardWindowsService();
builder.Services
    .AddDashboardCore(builder.Configuration)
    .AddDashboardWidgets(builder.Configuration);

var app = builder.Build();

app.UseMiddleware<NetworkAccessMiddleware>();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // The page is tiny and changes with each release; always revalidate so TVs never run stale JS.
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "no-cache";
        ctx.Context.Response.Headers.XContentTypeOptions = "nosniff";
    },
});
app.MapDashboardEndpoints();

await app.RunAsync();

/// <summary>Entry point; public so integration tests can host it with WebApplicationFactory.</summary>
public partial class Program;
