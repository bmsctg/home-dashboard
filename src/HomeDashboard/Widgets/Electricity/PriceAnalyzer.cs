using HomeDashboard.Configuration;
using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Electricity;

/// <summary>
/// Pure price maths: consumer price, hourly averages, cheap/expensive levels per day, and the cheapest
/// contiguous window still ahead. Kept free of I/O so it is fully unit-testable.
/// </summary>
internal static class PriceAnalyzer
{
    public static decimal ConsumerPrice(decimal spot, ElectricityPriceOptions options)
    {
        var price = spot + options.MarkupSekPerKwh;
        return options.IncludeVat ? price * (1 + (options.VatPercent / 100m)) : price;
    }

    public static ElectricityPrices Analyze(
        IReadOnlyList<PricePoint> spot,
        DateTimeOffset now,
        HomeClock clock,
        ElectricityPriceOptions options,
        bool tomorrowPublished)
    {
        if (spot.Count == 0)
        {
            throw new WidgetSourceException("No electricity prices published for today yet.");
        }

        var hours = ToHourly(spot, options);
        var currentHourStart = hours
            .Where(h => h.Start <= now && now < h.Start.AddHours(1))
            .Select(h => (DateTimeOffset?)h.Start)
            .LastOrDefault();
        var window = FindCheapestWindow(hours.Where(h => h.Start.AddHours(1) > now).ToList(), options.CheapWindowHours);

        var levelled = hours
            .GroupBy(h => DateOnly.FromDateTime(clock.ToLocal(h.Start).DateTime))
            .SelectMany(day =>
            {
                var average = day.Average(h => h.Price);
                return day.Select(h => new HourPrice(
                    h.Start,
                    h.Price,
                    Level(h.Price, average, options),
                    window is not null && h.Start >= window.Start && h.Start < window.End,
                    IsCurrent: h.Start == currentHourStart));
            })
            .ToList();

        var today = clock.Today;
        var todays = levelled.Where(h => DateOnly.FromDateTime(clock.ToLocal(h.Start).DateTime) == today).ToList();
        var stats = todays.Count == 0
            ? new PriceStats(0, 0, 0)
            : new PriceStats(todays.Min(h => h.Price), todays.Max(h => h.Price), Math.Round(todays.Average(h => h.Price), 3));

        var current = levelled.FirstOrDefault(h => h.IsCurrent);
        var currentQuarter = spot.LastOrDefault(p => p.Start <= now && now < p.End);

        return new ElectricityPrices(
            options.Area,
            options.IncludeVat,
            currentQuarter is null ? current?.Price : Math.Round(ConsumerPrice(currentQuarter.SekPerKwh, options), 3),
            current?.Level,
            stats,
            levelled,
            window,
            levelled.FirstOrDefault(h => h.Start > now && h.Level == PriceLevel.Expensive),
            tomorrowPublished);
    }

    /// <summary>Averages 15-minute periods into whole hours (hourly data passes through unchanged).</summary>
    internal static List<(DateTimeOffset Start, decimal Price)> ToHourly(IReadOnlyList<PricePoint> spot, ElectricityPriceOptions options) =>
        [.. spot
            .GroupBy(p => new DateTimeOffset(p.Start.Year, p.Start.Month, p.Start.Day, p.Start.Hour, 0, 0, p.Start.Offset))
            .OrderBy(g => g.Key)
            .Select(g => (g.Key, Math.Round(ConsumerPrice(g.Average(p => p.SekPerKwh), options), 3)))];

    /// <summary>The contiguous run of <paramref name="length"/> hours with the lowest average; earliest wins a tie.</summary>
    internal static PriceWindow? FindCheapestWindow(IReadOnlyList<(DateTimeOffset Start, decimal Price)> hours, int length)
    {
        if (hours.Count < length)
        {
            return null;
        }

        PriceWindow? best = null;
        var sum = hours.Take(length).Sum(h => h.Price);
        for (var start = 0; start + length <= hours.Count; start++)
        {
            if (start > 0)
            {
                sum += hours[start + length - 1].Price - hours[start - 1].Price;
            }

            var contiguous = hours[start + length - 1].Start - hours[start].Start == TimeSpan.FromHours(length - 1);
            var average = sum / length;
            if (contiguous && (best is null || average < best.Average))
            {
                best = new PriceWindow(hours[start].Start, hours[start].Start.AddHours(length), Math.Round(average, 3));
            }
        }

        return best;
    }

    private static PriceLevel Level(decimal price, decimal dayAverage, ElectricityPriceOptions options)
    {
        if (dayAverage > 0 && price < dayAverage * (decimal)options.CheapRatio)
        {
            return PriceLevel.Cheap;
        }

        return price > dayAverage * (decimal)options.ExpensiveRatio && price >= options.ExpensiveFloorSekPerKwh
            ? PriceLevel.Expensive
            : PriceLevel.Normal;
    }
}
