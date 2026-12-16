using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Core;

/// <summary>
/// Runs one refresh loop per <see cref="IWidgetProvider"/>: fetch, cache in <see cref="IWidgetStore"/>, push through
/// <see cref="IWidgetPublisher"/>, then wait for the provider's interval or an on-demand trigger. A failing source
/// keeps its last good data (marked stale) and never affects the other tiles.
/// </summary>
internal sealed partial class WidgetRefreshService(
    IEnumerable<IWidgetProvider> providers,
    IWidgetStore store,
    IWidgetPublisher publisher,
    WidgetRefreshTrigger trigger,
    TimeProvider time,
    IOptions<RefreshOptions> options,
    ILogger<WidgetRefreshService> logger) : BackgroundService
{
    private readonly IReadOnlyList<IWidgetProvider> _providers = [.. providers];

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        foreach (var provider in _providers)
        {
            store.Put(WidgetSnapshot.Loading(provider.Key));
        }

        return Task.WhenAll(_providers.Select(provider => RunLoopAsync(provider, stoppingToken)));
    }

    /// <summary>Fetches one provider once and publishes the result. Internal for tests.</summary>
    internal async Task RefreshAsync(IWidgetProvider provider, CancellationToken stoppingToken)
    {
        var snapshot = await FetchSnapshotAsync(provider, stoppingToken).ConfigureAwait(false);
        store.Put(snapshot);

        try
        {
            await publisher.PublishAsync(snapshot, stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogPublishFailed(ex, provider.Key);
        }
    }

    private async Task RunLoopAsync(IWidgetProvider provider, CancellationToken stoppingToken)
    {
        // Leave the caller (host startup) before the first network call.
        await Task.Yield();

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await RefreshAsync(provider, stoppingToken).ConfigureAwait(false);
                await WaitForNextRefreshAsync(provider, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    private async Task<WidgetSnapshot> FetchSnapshotAsync(IWidgetProvider provider, CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(options.Value.FetchTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);

        try
        {
            var data = await provider.FetchAsync(linked.Token).ConfigureAwait(false);
            return WidgetSnapshot.Fresh(provider.Key, data, time.GetUtcNow());
        }
        catch (WidgetNotConfiguredException ex)
        {
            return WidgetSnapshot.NotConfigured(provider.Key, ex.Message);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogRefreshFailed(ex, provider.Key);
            var previous = store.Find(provider.Key) ?? WidgetSnapshot.Loading(provider.Key);
            return previous.AsStale(DescribeFailure(ex));
        }
    }

    private async Task WaitForNextRefreshAsync(IWidgetProvider provider, CancellationToken stoppingToken)
    {
        using var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var signals = trigger.Signals(provider.Key);

        var delay = Task.Delay(provider.RefreshInterval, time, waitCancellation.Token);
        var signal = signals.WaitToReadAsync(waitCancellation.Token).AsTask();

        await Task.WhenAny(delay, signal).ConfigureAwait(false);
        await waitCancellation.CancelAsync().ConfigureAwait(false);
        stoppingToken.ThrowIfCancellationRequested();

        // Collapse any queued requests into the refresh that is about to run.
        while (signals.TryRead(out _))
        {
        }
    }

    private static string DescribeFailure(Exception ex) => ex switch
    {
        WidgetSourceException => ex.Message,
        HttpRequestException { StatusCode: { } status } => $"Source answered {(int)status} {status}.",
        HttpRequestException => "Source unreachable.",
        OperationCanceledException => "Source timed out.",
        System.Text.Json.JsonException => "Source sent data in an unexpected format.",
        _ => "Refresh failed; see the service log.",
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refreshing widget {Key} failed")]
    private partial void LogRefreshFailed(Exception exception, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing widget {Key} failed")]
    private partial void LogPublishFailed(Exception exception, string key);
}
