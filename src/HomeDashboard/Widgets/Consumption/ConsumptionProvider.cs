using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Consumption;

/// <summary>Data pushed for the <c>consumption</c> tile. Negative power means exporting (e.g. solar).</summary>
public sealed record ConsumptionStatus(
    double? PowerWatts,
    UsagePeriod? Today,
    UsagePeriod? Week,
    UsagePeriod? Month,
    double? TotalImportKwh);

/// <summary>
/// Live power plus today / this week / this month. Meters only report a lifetime counter, so the first reading of
/// each local day is stored (<see cref="IMeterHistoryStore"/>) and periods are differences from those. Until enough
/// history exists, a period reports where it starts from instead of guessing.
/// </summary>
internal sealed class ConsumptionProvider(IConsumptionSource source, IMeterHistoryStore store, HomeClock clock) : IWidgetProvider, IDisposable
{
    public const string WidgetKey = "consumption";
    private const int KeepDays = 400;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<MeterDayStart>? _history;

    public string Key => WidgetKey;

    public TimeSpan RefreshInterval => TimeSpan.FromSeconds(10);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var reading = await source.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.TotalImportKwh is not { } total)
        {
            return new ConsumptionStatus(reading.PowerWatts, null, null, null, null);
        }

        var history = await RecordAsync(total, cancellationToken).ConfigureAwait(false);
        var today = clock.Today;

        return new ConsumptionStatus(
            reading.PowerWatts,
            UsagePeriods.Since(today, history, total, clock.StartOfDay),
            UsagePeriods.Since(UsagePeriods.StartOfIsoWeek(today), history, total, clock.StartOfDay),
            UsagePeriods.Since(UsagePeriods.StartOfMonth(today), history, total, clock.StartOfDay),
            total);
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>Adds today's day-start reading if missing. A counter that went backwards means a new meter: start over.</summary>
    private async Task<IReadOnlyList<MeterDayStart>> RecordAsync(double total, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _history ??= [.. await store.LoadAsync(cancellationToken).ConfigureAwait(false)];
            var today = clock.Today;

            if (_history.Count > 0 && total < _history.Max(h => h.Kwh))
            {
                _history.Clear();
            }

            if (_history.All(h => h.Date != today))
            {
                _history.Add(new MeterDayStart(today, total, clock.Now));
                _history.RemoveAll(h => h.Date < today.AddDays(-KeepDays));
                await store.SaveAsync(_history, cancellationToken).ConfigureAwait(false);
            }

            return [.. _history];
        }
        finally
        {
            _gate.Release();
        }
    }
}
