using System.Net;
using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Security;

/// <summary>
/// Rejects clients outside the allowed networks with 403. Note that a local reverse proxy (tailscale serve)
/// connects from 127.0.0.1, so never expose the dashboard with Tailscale <em>Funnel</em>.
/// </summary>
internal sealed partial class NetworkAccessMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IReadOnlyList<IPNetwork> _allowed;
    private readonly ILogger<NetworkAccessMiddleware> _logger;

    public NetworkAccessMiddleware(RequestDelegate next, IOptions<NetworkAccessOptions> options, ILogger<NetworkAccessMiddleware> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _next = next;
        _logger = logger;
        IEnumerable<string> networks = options.Value.AllowedNetworks.Count > 0 ? options.Value.AllowedNetworks : NetworkAccessOptions.Defaults;
        _allowed = [.. networks.Select(IPNetwork.Parse)];
    }

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var remote = context.Connection.RemoteIpAddress;
        if (remote is null || IsAllowed(remote))
        {
            // No remote address means an in-process test server.
            return _next(context);
        }

        LogRejected(remote);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;

        // A readable reason instead of a blank page; the address is the caller's own, so nothing leaks.
        // Without an explicit type, mobile Chrome downloads the body as a file instead of showing it.
        context.Response.ContentType = "text/plain; charset=utf-8";
        return context.Response.WriteAsync(
            $"Access denied: {remote} is not in NetworkAccess:AllowedNetworks of the home dashboard.", context.RequestAborted);
    }

    internal bool IsAllowed(IPAddress address)
    {
        var normalized = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return _allowed.Any(network => network.Contains(normalized));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected request from {Address}: not in NetworkAccess:AllowedNetworks")]
    private partial void LogRejected(IPAddress address);
}
