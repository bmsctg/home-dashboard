using HomeDashboard.Configuration;
using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Transit;

/// <summary>Filters SL departures by the stop's configuration and shapes them for the tile.</summary>
internal static class SlDepartureMapper
{
    /// <summary>Departure deviations at or above this importance are shown on the row.</summary>
    private const int ShownDeviationLevel = 3;

    public static StopBoard ToBoard(TransitStopOptions stop, SlDeparturesResponse response, HomeClock clock)
    {
        var departures = (response.Departures ?? [])
            .Where(d => Matches(stop, d))
            .Select(d => ToDeparture(d, clock))
            .OrderBy(d => d.Expected ?? d.Scheduled ?? DateTimeOffset.MaxValue)
            .Take(stop.MaxDepartures)
            .ToList();

        var messages = (response.StopDeviations ?? [])
            .Where(d => !string.IsNullOrWhiteSpace(d.Message))
            .OrderByDescending(d => d.Level)
            .Select(d => d.Message!.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return new StopBoard(stop.DisplayName, departures, messages, Error: null);
    }

    private static bool Matches(TransitStopOptions stop, SlDeparture departure)
    {
        var mode = departure.Line?.TransportMode ?? string.Empty;
        var line = departure.Line?.Designation ?? string.Empty;

        return (stop.TransportModes.Count == 0 || stop.TransportModes.Contains(mode, StringComparer.OrdinalIgnoreCase))
               && (stop.Lines.Count == 0 || stop.Lines.Contains(line, StringComparer.OrdinalIgnoreCase))
               && (stop.DirectionCode is null || stop.DirectionCode == departure.DirectionCode);
    }

    private static TransitDeparture ToDeparture(SlDeparture departure, HomeClock clock)
    {
        // SL sends local wall-clock times without an offset.
        var scheduled = departure.Scheduled is { } s ? clock.FromLocal(s) : (DateTimeOffset?)null;
        var expected = departure.Expected is { } e ? clock.FromLocal(e) : (DateTimeOffset?)null;
        var delay = scheduled is { } sch && expected is { } exp ? (int)Math.Round((exp - sch).TotalMinutes) : (int?)null;

        var deviation = (departure.Deviations ?? [])
            .Where(d => d.Level >= ShownDeviationLevel && !string.IsNullOrWhiteSpace(d.Message))
            .OrderByDescending(d => d.Level)
            .Select(d => d.Message!.Trim())
            .FirstOrDefault();

        return new TransitDeparture(
            Line: departure.Line?.Designation ?? "?",
            Mode: departure.Line?.TransportMode ?? "UNKNOWN",
            Destination: departure.Destination ?? string.Empty,
            Display: departure.Display ?? string.Empty,
            Scheduled: scheduled,
            Expected: expected,
            DelayMinutes: delay is > 0 ? delay : null,
            Cancelled: IsCancelled(departure.State) || IsCancelled(departure.Journey?.State),
            Platform: departure.StopPoint?.Designation,
            Deviation: deviation,
            JourneyId: departure.Journey?.Id);
    }

    private static bool IsCancelled(string? state) =>
        state is not null && state.Contains("CANCEL", StringComparison.OrdinalIgnoreCase);
}
