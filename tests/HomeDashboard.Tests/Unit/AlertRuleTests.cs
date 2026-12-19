using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Alerts;
using HomeDashboard.Widgets.Electricity;
using HomeDashboard.Widgets.Reminders;
using HomeDashboard.Widgets.Transit;
using HomeDashboard.Widgets.Waste;
using HomeDashboard.Widgets.Weather;

namespace HomeDashboard.Tests.Unit;

public sealed class AlertRuleTests
{
    private readonly WidgetStore _store = new();
    private readonly HomeClock _clock = TestClock.Create().Clock;

    [Fact]
    public void Transit_alerts_on_cancelled_and_late_departures_soon_and_stop_messages()
    {
        TransitDeparture Dep(int minutes, int? delay = null, bool cancelled = false) =>
            new("43", "TRAIN", "Bålsta", "x", TestClock.Local(7, minutes), TestClock.Local(7, minutes + (delay ?? 0)), delay, cancelled, "1", null);
        Put(TransitProvider.WidgetKey, new TransitBoard(
        [
            new StopBoard("Tungelsta", [Dep(10, cancelled: true), Dep(20, delay: 7), Dep(25, delay: 2), Dep(55, cancelled: true)], ["Lift broken"], null),
        ]));

        var alerts = new TransitAlertRule().Evaluate(_store, _clock).ToList();

        Assert.Equal(3, alerts.Count);
        Assert.Equal("43 to Bålsta at 07:10 is cancelled", alerts[0].Text);
        Assert.Equal(AlertSeverity.Warning, alerts[0].Severity);
        Assert.Equal("43 to Bålsta at 07:20 is 7 min late", alerts[1].Text);
        Assert.Equal("Tungelsta: Lift broken", alerts[2].Text);
    }

    [Fact]
    public void Electricity_warns_when_expensive_now()
    {
        Put(ElectricityPriceProvider.WidgetKey, Prices(current: PriceLevel.Expensive, nextExpensive: null, window: null));

        var alert = Assert.Single(new ElectricityAlertRule().Evaluate(_store, _clock));

        Assert.Equal(AlertSeverity.Warning, alert.Severity);
        Assert.Equal("Electricity is expensive now (2.50 kr/kWh)", alert.Text);
    }

    [Fact]
    public void Electricity_announces_expensive_soon_and_cheap_window_starting()
    {
        var next = new HourPrice(TestClock.Local(8), 3.1m, PriceLevel.Expensive, false, false);
        var window = new PriceWindow(TestClock.Local(7, 30), TestClock.Local(10, 30), 0.4m);
        Put(ElectricityPriceProvider.WidgetKey, Prices(PriceLevel.Normal, next, window));

        var texts = new ElectricityAlertRule().Evaluate(_store, _clock).Select(a => a.Text).ToList();

        Assert.Equal(["Expensive electricity from 08:00 (3.10 kr/kWh)", "Cheapest hours start at 07:30 (0.40 kr/kWh)"], texts);
    }

    [Fact]
    public void Electricity_is_quiet_when_nothing_is_close()
    {
        var next = new HourPrice(TestClock.Local(17), 3.1m, PriceLevel.Expensive, false, false);
        var window = new PriceWindow(TestClock.Local(23), TestClock.Local(2, 0, 1), 0.4m);
        Put(ElectricityPriceProvider.WidgetKey, Prices(PriceLevel.Normal, next, window));

        Assert.Empty(new ElectricityAlertRule().Evaluate(_store, _clock));
    }

    [Fact]
    public void Weather_alerts_on_severe_symbols_and_frost_after_mild_weather()
    {
        Put(WeatherProvider.WidgetKey, new WeatherReport(
            new WeatherNow(2, null, 3, 5, 3, "x", "x"),
            [
                new WeatherHour(TestClock.Local(8), 1, null, 0, 3, "x"),
                new WeatherHour(TestClock.Local(9), -1, null, 0, 6, "x"),
                new WeatherHour(TestClock.Local(10), -2, null, 4, 27, "x"),
            ],
            []));

        var texts = new WeatherAlertRule().Evaluate(_store, _clock).Select(a => a.Text).ToList();

        Assert.Equal(["Heavy snowfall from 10:00", "Below zero from 09:00: risk of ice"], texts);
    }

    [Fact]
    public void Household_alerts_on_pickups_and_overdue_reminders()
    {
        Put(WasteProvider.WidgetKey, new WastePickups(
        [
            new WastePickup("Food", "🗑️", new DateOnly(2026, 12, 16), 1),
            new WastePickup("Glass", "🍾", new DateOnly(2026, 12, 20), 5),
        ]));
        Put(RemindersProvider.WidgetKey, new ReminderList(
        [
            new ReminderItem(Guid.NewGuid(), "a", new DateOnly(2026, 12, 1), true, false),
            new ReminderItem(Guid.NewGuid(), "b", new DateOnly(2026, 12, 2), true, false),
        ]));

        var texts = new HouseholdAlertRule().Evaluate(_store, _clock).Select(a => a.Text).ToList();

        Assert.Equal(["Food pickup tomorrow", "2 reminders are overdue"], texts);
    }

    [Fact]
    public async Task Alerts_widget_puts_warnings_first_and_caps_the_list()
    {
        var rules = new IAlertRule[] { new FixedRule(AlertSeverity.Info, 4), new FixedRule(AlertSeverity.Warning, 3) };

        var list = (AlertList)await new AlertsProvider(rules, _store, _clock).FetchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(5, list.Items.Count);
        Assert.All(list.Items.Take(3), a => Assert.Equal(AlertSeverity.Warning, a.Severity));
    }

    [Fact]
    public void Rules_ignore_widgets_without_data()
    {
        _store.Put(WidgetSnapshot.Loading(TransitProvider.WidgetKey));

        Assert.Empty(new TransitAlertRule().Evaluate(_store, _clock));
        Assert.Empty(new WeatherAlertRule().Evaluate(_store, _clock));
        Assert.Empty(new ElectricityAlertRule().Evaluate(_store, _clock));
        Assert.Empty(new HouseholdAlertRule().Evaluate(_store, _clock));
    }

    private static ElectricityPrices Prices(PriceLevel current, HourPrice? nextExpensive, PriceWindow? window) =>
        new("SE3", true, 2.5m, current, new PriceStats(0, 3, 1), [], window, nextExpensive, false);

    private void Put(string key, object data) => _store.Put(WidgetSnapshot.Fresh(key, data, TestClock.FixtureNow));

    private sealed class FixedRule(AlertSeverity severity, int count) : IAlertRule
    {
        public IEnumerable<Alert> Evaluate(IWidgetStore store, HomeClock clock) =>
            Enumerable.Range(0, count).Select(i => new Alert(severity, "!", $"{severity} {i}", "test"));
    }
}
