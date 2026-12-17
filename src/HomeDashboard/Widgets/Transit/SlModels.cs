using System.Text.Json.Serialization;

namespace HomeDashboard.Widgets.Transit;

// Wire models for https://transport.integration.sl.se/v1. Everything is nullable: we only rely on what we show.

internal sealed record SlSite(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("name")] string? Name);

internal sealed record SlDeparturesResponse(
    [property: JsonPropertyName("departures")] IReadOnlyList<SlDeparture>? Departures,
    [property: JsonPropertyName("stop_deviations")] IReadOnlyList<SlDeviation>? StopDeviations);

internal sealed record SlDeparture(
    [property: JsonPropertyName("destination")] string? Destination,
    [property: JsonPropertyName("direction_code")] int? DirectionCode,
    [property: JsonPropertyName("state")] string? State,
    [property: JsonPropertyName("display")] string? Display,
    [property: JsonPropertyName("scheduled")] DateTime? Scheduled,
    [property: JsonPropertyName("expected")] DateTime? Expected,
    [property: JsonPropertyName("journey")] SlJourney? Journey,
    [property: JsonPropertyName("stop_point")] SlStopPoint? StopPoint,
    [property: JsonPropertyName("line")] SlLine? Line,
    [property: JsonPropertyName("deviations")] IReadOnlyList<SlDeviation>? Deviations);

internal sealed record SlJourney(
    [property: JsonPropertyName("id")] long? Id,
    [property: JsonPropertyName("state")] string? State);

internal sealed record SlStopPoint(
    [property: JsonPropertyName("designation")] string? Designation);

internal sealed record SlLine(
    [property: JsonPropertyName("designation")] string? Designation,
    [property: JsonPropertyName("transport_mode")] string? TransportMode,
    [property: JsonPropertyName("group_of_lines")] string? GroupOfLines);

/// <summary>Departure deviations use <c>importance_level</c>; stop deviations use <c>importance</c>.</summary>
internal sealed record SlDeviation(
    [property: JsonPropertyName("importance_level")] int? ImportanceLevel,
    [property: JsonPropertyName("importance")] int? Importance,
    [property: JsonPropertyName("consequence")] string? Consequence,
    [property: JsonPropertyName("message")] string? Message)
{
    public int Level => ImportanceLevel ?? Importance ?? 0;
}
