using System.Collections.Concurrent;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Transit;

/// <summary>
/// Works out roughly where a late bus or train is. SL's open API has no GPS positions, but it uses the same journey
/// id at every stop, so the first stop on the way that still expects the journey is the one it is heading for.
/// Only asks SL about the other stops while something is late.
/// </summary>
internal sealed partial class VehicleTracker(
    ISlTransportClient client,
    SlSiteResolver resolver,
    HomeClock clock,
    IOptions<TransitOptions> options,
    ILogger<VehicleTracker> logger)
{
    private const int MaxParallelRequests = 6;
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(55);
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromHours(3);
    private static readonly TimeSpan PassedMargin = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LookupTimeout = TimeSpan.FromSeconds(8);

    private static readonly HashSet<string> GoneStates = new(StringComparer.OrdinalIgnoreCase)
    {
        "DEPARTED", "ASSUMEDDEPARTED", "PASSED", "MISSED", "CANCELLED", "INHIBITED", "REPLACED", "NOTCALLED",
    };

    private static readonly HashSet<string> NotStartedStates = new(StringComparer.OrdinalIgnoreCase)
    {
        "NOTEXPECTED", "EXPECTED", "ASSIGNED", "SIGNEDON", "ATORIGIN",
    };

    private readonly ConcurrentDictionary<string, CachedStop> _stops = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Stop, long Journey), Sighting> _sightings = new();

    /// <summary>Adds <see cref="TransitDeparture.Vehicle"/> to late departures. Never fails the board.</summary>
    public async Task<StopBoard> LocateAsync(TransitStopOptions stop, StopBoard board, CancellationToken cancellationToken)
    {
        if (stop.TrackStops.Count == 0 || !board.Departures.Any(IsLate))
        {
            return board;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(LookupTimeout);
        try
        {
            var along = await GetStopsAsync(stop.TrackStops, timeout.Token).ConfigureAwait(false);
            Forget();
            return board with
            {
                Departures = [.. board.Departures.Select(d => IsLate(d) ? d with { Vehicle = Locate(stop, d, along) } : d)],
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or WidgetSourceException or System.Text.Json.JsonException
                                   || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // With a stop missing the answer could be wrong, so show none.
            LogLookupFailed(ex, stop.DisplayName);
            return board;
        }
    }

    private bool IsLate(TransitDeparture departure) =>
        departure is { Cancelled: false, JourneyId: not null, Expected: not null }
        && departure.DelayMinutes >= options.Value.LocateWhenLateMinutes;

    private VehicleLocation? Locate(TransitStopOptions stop, TransitDeparture departure, IReadOnlyList<CachedStop> along)
    {
        var journeyId = departure.JourneyId!.Value;
        var key = (stop.DisplayName, journeyId);
        var previous = _sightings.GetValueOrDefault(key);

        var listed = along.Select(s => FindCall(s, journeyId)).OfType<Call>().ToList();
        var missing = (previous?.Ahead ?? [])
            .Where(old => !listed.Any(call => SameStop(call.Stop, old.Stop)))
            .ToList();

        // SL sometimes drops a call for a moment. Until it is due, a missing stop is still ahead, not passed.
        var due = clock.UtcNow + PassedMargin;
        var ahead = listed
            .Concat(missing.Where(call => call.At > due))
            .Where(call => call.At < departure.Expected)
            .OrderBy(call => call.At)
            .ToList();

        if (ahead.Count == 0 && previous is null)
        {
            return null; // Never seen on the way here: not a line we follow stops for, or already past them all.
        }

        var passed = missing
            .Where(call => call.At <= due && (ahead.Count == 0 || call.At < ahead[0].At))
            .MaxBy(call => call.At)?.Stop ?? previous?.LastPassed;
        if (ahead.Any(call => SameStop(call.Stop, passed)))
        {
            passed = null; // Some buses call twice at the same stop.
        }

        _sightings[key] = new Sighting(ahead, passed, clock.UtcNow);

        return ahead.Count == 0
            ? new VehicleLocation(passed, stop.Name, departure.Expected!.Value, AtStop: false, Started: true)
            : new VehicleLocation(passed, ahead[0].Stop, ahead[0].At, ahead[0].AtStop, ahead[0].Started);
    }

    private Call? FindCall(CachedStop stop, long journeyId)
    {
        var call = stop.Departures
            .Where(d => d.Journey?.Id == journeyId && d.Expected is not null && !GoneStates.Contains(d.State ?? string.Empty))
            .MinBy(d => d.Expected);

        return call is null ? null : new Call(
            stop.Name,
            clock.FromLocal(call.Expected!.Value),
            AtStop: string.Equals(call.State, "ATSTOP", StringComparison.OrdinalIgnoreCase),
            Started: !NotStartedStates.Contains(call.Journey?.State ?? string.Empty));
    }

    private static bool SameStop(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private async Task<IReadOnlyList<CachedStop>> GetStopsAsync(IEnumerable<string> names, CancellationToken cancellationToken)
    {
        var found = new ConcurrentBag<CachedStop>();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = MaxParallelRequests, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(names, parallel, async (name, token) =>
            found.Add(await GetStopAsync(name, token).ConfigureAwait(false))).ConfigureAwait(false);
        return [.. found];
    }

    private async Task<CachedStop> GetStopAsync(string name, CancellationToken cancellationToken)
    {
        if (_stops.TryGetValue(name, out var cached) && clock.UtcNow - cached.FetchedAt < CacheFor)
        {
            return cached;
        }

        var siteId = await resolver.ResolveAsync(new TransitStopOptions { Name = name }, cancellationToken).ConfigureAwait(false);
        var response = await client.GetDeparturesAsync(siteId, options.Value.ForecastMinutes, cancellationToken).ConfigureAwait(false);
        return _stops[name] = new CachedStop(name, response.Departures ?? [], clock.UtcNow);
    }

    private void Forget()
    {
        foreach (var (key, sighting) in _sightings)
        {
            if (clock.UtcNow - sighting.At > ForgetAfter)
            {
                _sightings.TryRemove(key, out _);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not locate late departures for {Stop}")]
    private partial void LogLookupFailed(Exception exception, string stop);

    private sealed record CachedStop(string Name, IReadOnlyList<SlDeparture> Departures, DateTimeOffset FetchedAt);

    private sealed record Call(string Stop, DateTimeOffset At, bool AtStop, bool Started);

    private sealed record Sighting(IReadOnlyList<Call> Ahead, string? LastPassed, DateTimeOffset At);
}
