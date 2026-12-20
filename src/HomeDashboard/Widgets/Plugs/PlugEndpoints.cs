using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Plugs;

/// <summary><c>POST /api/plugs/{id}/on</c> and <c>/off</c>. The tile refreshes right after, on every screen.</summary>
internal static class PlugEndpoints
{
    public static RouteGroupBuilder MapPlugEndpoints(this RouteGroupBuilder api)
    {
        var plugs = api.MapGroup("/plugs");

        plugs.MapPost("/{id}/on", (string id, PlugsProvider provider, IPlugClient client, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
            SwitchAsync(id, on: true, provider, client, refresh, cancellationToken));

        plugs.MapPost("/{id}/off", (string id, PlugsProvider provider, IPlugClient client, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
            SwitchAsync(id, on: false, provider, client, refresh, cancellationToken));

        return plugs;
    }

    private static async Task<IResult> SwitchAsync(
        string id, bool on, PlugsProvider provider, IPlugClient client, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken)
    {
        var device = provider.Devices.FirstOrDefault(d => d.Id == id);
        if (device is null)
        {
            return Results.NotFound();
        }

        try
        {
            var reading = await client.SwitchAsync(device, on, cancellationToken).ConfigureAwait(false);
            return Results.Ok(new { on = reading?.On ?? on });
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Results.Problem(PlugsProvider.Describe(ex), statusCode: StatusCodes.Status502BadGateway);
        }
        finally
        {
            refresh.Request(PlugsProvider.WidgetKey);
        }
    }
}
