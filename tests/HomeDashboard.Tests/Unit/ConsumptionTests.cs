using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Consumption;

namespace HomeDashboard.Tests.Unit;

public sealed class ConsumptionTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task First_run_reports_periods_since_the_first_reading()
    {
        var (clock, time) = TestClock.Create(TestClock.Local(7, 0));
        using var provider = new ConsumptionProvider(new ScriptedMeter(500, 1000), new MemoryHistory(), clock);
        await provider.FetchAsync(_ct);

        time.Advance(TimeSpan.FromHours(2));
        var meter = new ScriptedMeter(800, 1003.456);
        using var later = new ConsumptionProvider(meter, new MemoryHistory([new MeterDayStart(new DateOnly(2026, 12, 15), 1000, TestClock.Local(7))]), clock);
        var status = (ConsumptionStatus)await later.FetchAsync(_ct);

        Assert.Equal(800, status.PowerWatts);
        Assert.Equal(new UsagePeriod(3.46, TestClock.Local(7), Complete: false), status.Today);
        Assert.Equal(3.46, status.Week!.Kwh);
        Assert.False(status.Month!.Complete);
    }

    [Fact]
    public async Task Full_history_gives_complete_today_week_and_month()
    {
        // Tue 15 Dec 2026: ISO week starts Mon 14 Dec, month starts 1 Dec.
        var history = new MemoryHistory(
        [
            new MeterDayStart(new DateOnly(2026, 11, 30), 900, TestClock.Local(0).AddDays(-15)),
            new MeterDayStart(new DateOnly(2026, 12, 1), 910, TestClock.Local(0).AddDays(-14).AddMinutes(1)),
            new MeterDayStart(new DateOnly(2026, 12, 14), 1050, TestClock.Local(0).AddDays(-1).AddSeconds(10)),
            new MeterDayStart(new DateOnly(2026, 12, 15), 1062, TestClock.Local(0, 0).AddSeconds(10)),
        ]);
        var (clock, _) = TestClock.Create(TestClock.Local(18));
        using var provider = new ConsumptionProvider(new ScriptedMeter(1500, 1070.5), history, clock);

        var status = (ConsumptionStatus)await provider.FetchAsync(_ct);

        Assert.Equal((8.5, true), (status.Today!.Kwh, status.Today.Complete));
        Assert.Equal((20.5, true), (status.Week!.Kwh, status.Week.Complete));
        Assert.Equal((160.5, true), (status.Month!.Kwh, status.Month.Complete));
        Assert.Equal(0, history.Saves);
    }

    [Fact]
    public async Task New_day_is_recorded_once_and_persisted()
    {
        var history = new MemoryHistory();
        var (clock, time) = TestClock.Create();
        using var provider = new ConsumptionProvider(new ScriptedMeter(1, 1000), history, clock);

        await provider.FetchAsync(_ct);
        await provider.FetchAsync(_ct);
        time.Advance(TimeSpan.FromDays(1));
        await provider.FetchAsync(_ct);

        Assert.Equal(2, history.Saves);
        Assert.Equal([new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 16)], history.Saved.Select(h => h.Date));
    }

    [Fact]
    public async Task Counter_going_backwards_starts_a_new_history()
    {
        var history = new MemoryHistory([new MeterDayStart(new DateOnly(2026, 12, 14), 5000, TestClock.Local(0).AddDays(-1))]);
        var (clock, _) = TestClock.Create();
        using var provider = new ConsumptionProvider(new ScriptedMeter(1, 3), history, clock);

        var status = (ConsumptionStatus)await provider.FetchAsync(_ct);

        Assert.Equal(0, status.Week!.Kwh);
        Assert.Single(history.Saved);
    }

    [Fact]
    public async Task Meter_without_counter_still_shows_power()
    {
        var (clock, _) = TestClock.Create();
        using var provider = new ConsumptionProvider(new ScriptedMeter(250, null), new MemoryHistory(), clock);

        var status = (ConsumptionStatus)await provider.FetchAsync(_ct);

        Assert.Equal(new ConsumptionStatus(250, null, null, null, null), status);
    }

    [Theory]
    [InlineData(2026, 12, 15, 2026, 12, 14)]
    [InlineData(2026, 12, 14, 2026, 12, 14)]
    [InlineData(2026, 12, 20, 2026, 12, 14)]
    [InlineData(2027, 1, 1, 2026, 12, 28)]
    public void Iso_week_starts_on_monday(int y, int m, int d, int ey, int em, int ed) =>
        Assert.Equal(new DateOnly(ey, em, ed), UsagePeriods.StartOfIsoWeek(new DateOnly(y, m, d)));

    [Fact]
    public async Task Missing_meter_is_not_configured() =>
        await Assert.ThrowsAsync<WidgetNotConfiguredException>(() => new NotConfiguredConsumptionSource().ReadAsync(_ct));

    [Fact]
    public async Task HomeWizard_reads_the_v1_data_endpoint()
    {
        var handler = new StubHttpHandler().OnFile("/api/v1/data", "homewizard.json");

        var reading = await new HomeWizardP1Source(handler.CreateClient("http://192.168.0.23/")).ReadAsync(_ct);

        Assert.Equal(new MeterReading(1432, 15234.512, 0), reading);
        Assert.Equal("/api/v1/data", handler.Requests[0].AbsolutePath);
    }

    [Fact]
    public async Task HomeWizard_sums_tariffs_when_total_is_missing_and_reports_export_as_negative_power()
    {
        var handler = new StubHttpHandler().OnFile("/api/v1/data", "homewizard-t1t2.json");

        var reading = await new HomeWizardP1Source(handler.CreateClient("http://192.168.0.23/")).ReadAsync(_ct);

        Assert.Equal(-678, reading.PowerWatts);
        Assert.Equal(13779.338, reading.TotalImportKwh!.Value, 3);
    }

    private sealed class ScriptedMeter(double? watts, double? totalKwh) : IConsumptionSource
    {
        public Task<MeterReading> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(new MeterReading(watts, totalKwh, 0));
    }

    private sealed class MemoryHistory(IReadOnlyList<MeterDayStart>? initial = null) : IMeterHistoryStore
    {
        public int Saves { get; private set; }

        public IReadOnlyList<MeterDayStart> Saved { get; private set; } = initial ?? [];

        public Task<IReadOnlyList<MeterDayStart>> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Saved);

        public Task SaveAsync(IReadOnlyList<MeterDayStart> history, CancellationToken cancellationToken)
        {
            Saves++;
            Saved = [.. history];
            return Task.CompletedTask;
        }
    }
}
