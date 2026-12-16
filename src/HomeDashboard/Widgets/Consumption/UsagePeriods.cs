namespace HomeDashboard.Widgets.Consumption;

/// <summary>Energy used in a period. <see cref="Complete"/> is false when history starts after the period began.</summary>
public sealed record UsagePeriod(double Kwh, DateTimeOffset From, bool Complete);

/// <summary>Pure maths turning day-start counters into today / this week (ISO, Monday) / this month totals.</summary>
internal static class UsagePeriods
{
    /// <summary>A day-start reading taken this soon after midnight still counts as covering the whole day.</summary>
    private static readonly TimeSpan CompleteTolerance = TimeSpan.FromHours(1);

    public static UsagePeriod? Since(DateOnly periodStart, IReadOnlyList<MeterDayStart> history, double total, Func<DateOnly, DateTimeOffset> startOfDay)
    {
        var baseline = history.Where(h => h.Date >= periodStart).MinBy(h => h.Date);
        if (baseline is null)
        {
            return null;
        }

        var complete = baseline.Date == periodStart && baseline.At - startOfDay(periodStart) <= CompleteTolerance;
        return new UsagePeriod(Math.Round(total - baseline.Kwh, 2), baseline.At, complete);
    }

    public static DateOnly StartOfIsoWeek(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public static DateOnly StartOfMonth(DateOnly date) => new(date.Year, date.Month, 1);
}
