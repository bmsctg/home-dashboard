namespace HomeDashboard.Widgets.Transit;

/// <summary>Data pushed for the <c>transit</c> tile.</summary>
public sealed record TransitBoard(IReadOnlyList<StopBoard> Stops);

public sealed record StopBoard(
    string Name,
    IReadOnlyList<TransitDeparture> Departures,
    IReadOnlyList<string> Messages,
    string? Error);

public sealed record TransitDeparture(
    string Line,
    string Mode,
    string Destination,
    string Display,
    DateTimeOffset? Scheduled,
    DateTimeOffset? Expected,
    int? DelayMinutes,
    bool Cancelled,
    string? Platform,
    string? Deviation);
