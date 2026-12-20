using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HomeDashboard.Tests.Integration;

/// <summary>Hosts the real app with every upstream pointed at a closed local port, so nothing leaves the machine.</summary>
public sealed class DashboardFactory : WebApplicationFactory<Program>
{
    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "homedash-it-" + Guid.NewGuid().ToString("N"));

    /// <summary>The app's data folder for this host; tests may put files in it.</summary>
    public string DataDirectory => _dataDirectory;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Not Development: that would load the developer's user secrets (real plugs, calendar links) into tests.
        builder.UseEnvironment("Testing");
        builder.UseSetting("Storage:DataDirectory", _dataDirectory);
        builder.UseSetting("Transit:BaseUrl", "http://127.0.0.1:9/");
        builder.UseSetting("Weather:BaseUrl", "http://127.0.0.1:9/");
        builder.UseSetting("ElectricityPrice:BaseUrl", "http://127.0.0.1:9/");
        builder.UseSetting("Waste:Srv:BaseUrl", "http://127.0.0.1:9/");
        builder.UseSetting("Consumption:HomeWizardHost", "127.0.0.1:9");
        builder.UseSetting("PrayerTimes:Url", "http://127.0.0.1:9/");
        builder.UseSetting("Logging:LogLevel:Default", "Error");
        builder.UseSetting("Logging:LogLevel:Polly", "None");
        builder.UseSetting("Logging:LogLevel:HomeDashboard.Core", "None");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }
}
