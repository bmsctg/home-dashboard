using System.Runtime.Versioning;
using Microsoft.Extensions.Logging.EventLog;

namespace HomeDashboard.Hosting;

internal static class WindowsServiceExtensions
{
    public const string ServiceName = "HomeDashboard";

    /// <summary>Runs under the Windows Service Control Manager (a no-op elsewhere) and logs to the Application event log.</summary>
    public static IServiceCollection AddDashboardWindowsService(this IServiceCollection services)
    {
        services.AddWindowsService(options => options.ServiceName = ServiceName);
        if (OperatingSystem.IsWindows())
        {
            ConfigureEventLogSource(services);
        }

        return services;
    }

    [SupportedOSPlatform("windows")]
    private static void ConfigureEventLogSource(IServiceCollection services) =>
        services.Configure<EventLogSettings>(settings => settings.SourceName = ServiceName);
}
