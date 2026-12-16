using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Prayer;

/// <summary>
/// Parses the IFIS monthly table (columns Dat, Fajr, Shuruk, Dhohr, Asr, Magrib, Isha; one row per day).
/// The table is found by its column names, not by CSS classes, so cosmetic changes to the site do not break it.
/// </summary>
internal static partial class IfisPrayerTableParser
{
    private static readonly string[] Columns = ["fajr", "shuruk", "dhohr", "asr", "magrib", "isha"];

    public static IReadOnlyDictionary<DateOnly, PrayerDay> Parse(string html, int year, int month)
    {
        var document = new HtmlParser().ParseDocument(html);
        foreach (var table in document.QuerySelectorAll("table"))
        {
            var rows = table.QuerySelectorAll("tr").ToList();
            var headerIndex = rows.FindIndex(r => Columns.All(c => Normalize(r.TextContent).Contains(c, StringComparison.Ordinal)));
            if (headerIndex < 0)
            {
                continue;
            }

            var headers = Cells(rows[headerIndex]).Select(Normalize).ToList();
            var index = Columns.ToDictionary(c => c, c => headers.FindIndex(h => h.Contains(c, StringComparison.Ordinal)));
            var days = new Dictionary<DateOnly, PrayerDay>();

            foreach (var row in rows.Skip(headerIndex + 1))
            {
                var cells = Cells(row);
                if (cells.Count <= index.Values.Max()
                    || DayNumber().Match(cells[0]) is not { Success: true } day
                    || int.Parse(day.Value, System.Globalization.CultureInfo.InvariantCulture) > DateTime.DaysInMonth(year, month))
                {
                    continue;
                }

                var times = Columns.Select(c => ParseTime(cells[index[c]])).ToList();
                if (times.Any(t => t is null))
                {
                    continue;
                }

                var date = new DateOnly(year, month, int.Parse(day.Value, System.Globalization.CultureInfo.InvariantCulture));
                days[date] = new PrayerDay(times[0]!.Value, times[1]!.Value, times[2]!.Value, times[3]!.Value, times[4]!.Value, times[5]!.Value);
            }

            if (days.Count >= 28)
            {
                return days;
            }
        }

        throw new WidgetSourceException("Could not find the prayer time table on the IFIS page.");
    }

    private static List<string> Cells(IElement row) => [.. row.QuerySelectorAll("th, td").Select(c => c.TextContent.Trim())];

    private static string Normalize(string text) => new([.. text.ToLowerInvariant().Where(char.IsAsciiLetterLower)]);

    private static TimeOnly? ParseTime(string text) =>
        TimePattern().Match(text) is { Success: true } m
            ? new TimeOnly(int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))
            : null;

    [GeneratedRegex(@"\b([01]?\d|2[0-3])[:.]([0-5]\d)\b")]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"^\s*([1-9]|[12]\d|3[01])\b")]
    private static partial Regex DayNumber();
}
