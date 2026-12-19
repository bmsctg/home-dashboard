using System.Globalization;
using System.Text.Json;

namespace HomeDashboard.Widgets.Weather;

/// <summary>
/// Reads the SNOW1gv1 point forecast. The shape is <c>{ timeSeries: [ { time, data: { air_temperature, ... } } ] }</c>.
/// Read with <see cref="JsonDocument"/> because the data object is open-ended and SMHI may add fields.
/// </summary>
internal static class SmhiForecastParser
{
    private const double MissingValue = 9999;

    public static IReadOnlyList<SmhiForecastStep> Parse(Stream json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("timeSeries", out var series) || series.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("SMHI response has no timeSeries array.");
        }

        var steps = new List<SmhiForecastStep>(series.GetArrayLength());
        foreach (var entry in series.EnumerateArray())
        {
            if (!entry.TryGetProperty("time", out var timeElement)
                || !DateTimeOffset.TryParse(timeElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
                || !entry.TryGetProperty("data", out var data))
            {
                continue;
            }

            var symbol = Read(data, "symbol_code");
            steps.Add(new SmhiForecastStep(
                time,
                Temperature: Read(data, "air_temperature"),
                WindSpeed: Read(data, "wind_speed"),
                WindGust: Read(data, "wind_speed_of_gust"),
                PrecipitationMean: Read(data, "precipitation_amount_mean"),
                RelativeHumidity: Read(data, "relative_humidity"),
                Symbol: symbol is null ? null : (int)symbol.Value));
        }

        return steps;
    }

    private static double? Read(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.GetDouble() is var number && Math.Abs(number - MissingValue) > 0.001
            ? number
            : null;
}
