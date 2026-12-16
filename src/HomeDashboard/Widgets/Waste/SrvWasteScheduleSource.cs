using System.Globalization;
using System.Text.Json;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Waste;

/// <summary>
/// SRV återvinning's address search, the same call as the "När hämtar vi ditt avfall?" page:
/// <c>GET sewagePickup/search?query={address}&amp;city={CITY}</c> returning
/// <c>{ results: [ { containers: [ { contentType, calendars: [ { startDate: "yyyy-MM-dd" } ] } ] } ] }</c>.
/// Read with <see cref="JsonDocument"/> so extra or renamed fields around the ones used do not break it.
/// </summary>
internal sealed class SrvWasteScheduleSource(HttpClient http, IOptions<WasteOptions> options) : IWasteScheduleSource
{
    public async Task<IReadOnlyList<WasteCollection>> GetCollectionsAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var settings = options.Value.Srv;
        if (string.IsNullOrWhiteSpace(settings.Address))
        {
            throw new WidgetNotConfiguredException("Set Waste:Srv:Address (street and number, e.g. \"Exempelvägen 10\").");
        }

        var path = "sewagePickup/search?query=" + Uri.EscapeDataString(settings.Address.Trim()) +
                   "&city=" + Uri.EscapeDataString(settings.City.Trim().ToUpperInvariant());

        using var response = await http.GetAsync(new Uri(path, UriKind.Relative), cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            return Parse(document.RootElement, settings.Address, today);
        }
    }

    internal static IReadOnlyList<WasteCollection> Parse(JsonElement root, string address, DateOnly today)
    {
        if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
        {
            throw new WidgetSourceException($"SRV found no pickup address matching '{address}'. Check Waste:Srv:Address and City.");
        }

        var match = PickResult(results, address);
        if (!match.TryGetProperty("containers", out var containers) || containers.ValueKind != JsonValueKind.Array)
        {
            throw new WidgetSourceException("SRV returned the address without any bins.");
        }

        var collections = new List<WasteCollection>();
        foreach (var container in containers.EnumerateArray())
        {
            var type = container.TryGetProperty("contentType", out var t) && t.ValueKind == JsonValueKind.String
                ? t.GetString()!.Trim()
                : "Avfall";
            if (!container.TryGetProperty("calendars", out var calendars) || calendars.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var entry in calendars.EnumerateArray())
            {
                if (entry.TryGetProperty("startDate", out var start)
                    && DateOnly.TryParseExact(start.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    && date >= today)
                {
                    collections.Add(new WasteCollection(type, date));
                }
            }
        }

        return collections;
    }

    /// <summary>
    /// Several results come back when the street exists in several places or numbers. Prefer one whose text
    /// fields contain the configured address; otherwise take the first, as SRV's own page does.
    /// </summary>
    private static JsonElement PickResult(JsonElement results, string address)
    {
        var wanted = address.Trim();
        foreach (var result in results.EnumerateArray())
        {
            if (result.ValueKind == JsonValueKind.Object && result.EnumerateObject().Any(p =>
                    p.Value.ValueKind == JsonValueKind.String
                    && p.Value.GetString()!.Contains(wanted, StringComparison.OrdinalIgnoreCase)))
            {
                return result;
            }
        }

        return results[0];
    }
}
