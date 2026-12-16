using HomeDashboard.Core;
using Microsoft.AspNetCore.SignalR;

namespace HomeDashboard.Hosting;

/// <summary>Browser contract: the server calls <c>widget(snapshot)</c>; on connect it sends every cached snapshot.</summary>
internal sealed class DashboardHub(IWidgetStore store) : Hub
{
    public const string Path = "/hubs/dashboard";
    public const string WidgetMethod = "widget";

    public override async Task OnConnectedAsync()
    {
        foreach (var snapshot in store.All)
        {
            await Clients.Caller.SendAsync(WidgetMethod, snapshot, Context.ConnectionAborted).ConfigureAwait(false);
        }

        await base.OnConnectedAsync().ConfigureAwait(false);
    }
}

internal sealed class SignalRWidgetPublisher(IHubContext<DashboardHub> hub) : IWidgetPublisher
{
    public Task PublishAsync(WidgetSnapshot snapshot, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync(DashboardHub.WidgetMethod, snapshot, cancellationToken);
}
