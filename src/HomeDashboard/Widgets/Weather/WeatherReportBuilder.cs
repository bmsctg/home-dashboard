using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Weather;

/// <summary>Condenses the raw forecast into "now", the next hours and the next days.</summary>
internal static class WeatherReportBuilder
{
    private static readonly TimeOnly RepresentativeTime = new(13, 0);

    public static WeatherReport Build(IReadOnlyList<SmhiForecastStep> steps, HomeClock clock, int hourlyCount, int dailyCount)
    {
        var now = clock.UtcNow;
        var upcoming = steps.Where(s => s.Time > now.AddMinutes(-59)).OrderBy(s => s.Time).ToList();
        if (upcoming.Count == 0)
        {
            throw new WidgetSourceException("SMHI returned no forecast for the coming hours.");
        }

        var current = upcoming[0];
        var hourly = upcoming
            .Take(hourlyCount)
            .Select(s => new WeatherHour(clock.ToLocal(s.Time), s.Temperature, FeelsLike(s), s.PrecipitationMean, s.Symbol, WeatherSymbols.Icon(s.Symbol)))
            .ToList();

        return new WeatherReport(
            new WeatherNow(current.Temperature, FeelsLike(current), current.WindSpeed, current.WindGust, current.Symbol,
                WeatherSymbols.Describe(current.Symbol), WeatherSymbols.Icon(current.Symbol)),
            hourly,
            BuildDays(steps, clock, dailyCount));
    }

    private static double? FeelsLike(SmhiForecastStep step) =>
        ApparentTemperature.FeelsLike(step.Temperature, step.WindSpeed, step.RelativeHumidity);

    private static List<WeatherDay> BuildDays(IReadOnlyList<SmhiForecastStep> steps, HomeClock clock, int dailyCount)
    {
        var today = clock.Today;
        var ordered = steps.OrderBy(s => s.Time).ToList();

        return ordered
            .Select((step, index) => (Step: step, Local: clock.ToLocal(step.Time), Hours: IntervalHours(ordered, index)))
            .GroupBy(x => DateOnly.FromDateTime(x.Local.DateTime))
            .Where(g => g.Key >= today)
            .OrderBy(g => g.Key)
            .Take(dailyCount)
            .Select(g =>
            {
                var temps = g.Select(x => x.Step.Temperature).OfType<double>().ToList();
                var representative = g
                    .Where(x => x.Step.Symbol is not null)
                    .OrderBy(x => Math.Abs((TimeOnly.FromDateTime(x.Local.DateTime) - RepresentativeTime).TotalMinutes))
                    .Select(x => x.Step.Symbol)
                    .FirstOrDefault();

                return new WeatherDay(
                    g.Key,
                    temps.Count == 0 ? null : temps.Min(),
                    temps.Count == 0 ? null : temps.Max(),
                    Math.Round(g.Sum(x => (x.Step.PrecipitationMean ?? 0) * x.Hours), 1),
                    representative,
                    WeatherSymbols.Icon(representative));
            })
            .ToList();
    }

    /// <summary>
    /// Precipitation is a rate (mm/h) over the interval ending at each step; steps are 1 h apart at first and
    /// 3-12 h apart later, so weight each rate by the gap to the previous step.
    /// </summary>
    private static double IntervalHours(List<SmhiForecastStep> ordered, int index) =>
        index == 0 ? 1 : Math.Clamp((ordered[index].Time - ordered[index - 1].Time).TotalHours, 1, 12);
}
