using System.Text.Json.Serialization;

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
    string? Deviation,
    [property: JsonIgnore] long? JourneyId = null,
    VehicleLocation? Vehicle = null);

/// <summary>Where a late vehicle is, between the stops we follow. Derived from stop predictions, not GPS.</summary>
/// <param name="LastStop">Last followed stop it passed; null until we have seen it pass one.</param>
/// <param name="NextStop">Next followed stop on its way here.</param>
/// <param name="NextStopAt">When it is expected at <paramref name="NextStop"/>.</param>
/// <param name="AtStop">True while it stands at <paramref name="NextStop"/>.</param>
/// <param name="Started">False when the trip has not begun.</param>
public sealed record VehicleLocation(
    string? LastStop,
    string NextStop,
    DateTimeOffset NextStopAt,
    bool AtStop,
    bool Started);
