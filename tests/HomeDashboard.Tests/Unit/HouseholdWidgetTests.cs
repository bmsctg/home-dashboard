using System.Globalization;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Reminders;
using HomeDashboard.Widgets.Today;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Tests.Unit;

public sealed class HouseholdWidgetTests : IDisposable
{
    private readonly string _dataDirectory = Path.Combine(Path.GetTempPath(), "homedash-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dataDirectory))
        {
            Directory.Delete(_dataDirectory, recursive: true);
        }
    }

    [Theory]
    [InlineData("23:00", "22:30", "06:30", true)]
    [InlineData("05:00", "22:30", "06:30", true)]
    [InlineData("06:30", "22:30", "06:30", false)]
    [InlineData("12:00", "22:30", "06:30", false)]
    [InlineData("13:00", "12:00", "14:00", true)]
    [InlineData("13:00", "00:00", "00:00", false)]
    public void Night_window_handles_midnight(string now, string start, string end, bool expected) =>
        Assert.Equal(expected, TodayProvider.IsNight(TimeOnly.Parse(now, CultureInfo.InvariantCulture), TimeOnly.Parse(start, CultureInfo.InvariantCulture), TimeOnly.Parse(end, CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(2026, 12, 15, "08:41", "14:48")] // Stockholm, published times
    [InlineData(2026, 6, 21, "03:31", "22:08")]
    public void Solar_times_match_published_tables_within_three_minutes(int y, int m, int d, string sunrise, string sunset)
    {
        var (clock, _) = TestClock.Create();
        var sun = SolarCalculator.Calculate(new DateOnly(y, m, d), 59.3293, 18.0686);

        Assert.NotNull(sun);
        AssertClose(TimeOnly.Parse(sunrise, CultureInfo.InvariantCulture), TimeOnly.FromDateTime(clock.ToLocal(sun.Value.Sunrise).DateTime));
        AssertClose(TimeOnly.Parse(sunset, CultureInfo.InvariantCulture), TimeOnly.FromDateTime(clock.ToLocal(sun.Value.Sunset).DateTime));
    }

    [Fact]
    public void Polar_night_has_no_sunrise() =>
        Assert.Null(SolarCalculator.Calculate(new DateOnly(2026, 12, 21), 78.22, 15.65)); // Longyearbyen

    [Fact]
    public async Task Today_reports_week_number_and_sun()
    {
        var (clock, _) = TestClock.Create();
        var info = (TodayInfo)await new TodayProvider(clock, Options.Create(TestClock.Home), Options.Create(new DisplayOptions()))
            .FetchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(51, info.IsoWeek);
        Assert.Equal(new DateOnly(2026, 12, 15), info.Date);
        Assert.Equal(new DateOnly(2026, 12, 15), DateOnly.FromDateTime(info.Sunrise!.Value.DateTime));
        Assert.True(info.IsNight is false);
    }

    [Fact]
    public async Task Reminder_store_round_trips_completes_deletes_and_persists()
    {
        var (_, time) = TestClock.Create();
        using var store = Store(time);
        var ct = TestContext.Current.CancellationToken;

        var a = await store.AddAsync(new NewReminder("  Buy milk ", new DateOnly(2026, 12, 14)), ct);
        var b = await store.AddAsync(new NewReminder("Call mum", null), ct);
        Assert.Equal("Buy milk", a.Text);

        Assert.NotNull(await store.CompleteAsync(a.Id, ct));
        Assert.True(await store.DeleteAsync(b.Id, ct));
        Assert.Null(await store.CompleteAsync(Guid.NewGuid(), ct));
        Assert.False(await store.DeleteAsync(Guid.NewGuid(), ct));

        using var reopened = Store(time);
        var all = await reopened.ListAsync(ct);
        Assert.True(Assert.Single(all).IsDone);

        time.Advance(TimeSpan.FromDays(8));
        Assert.Empty(await reopened.ListAsync(ct));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Reminder_store_rejects_empty_text(string text)
    {
        using var store = Store(TestClock.Create().Time);

        await Assert.ThrowsAsync<ArgumentException>(() => store.AddAsync(new NewReminder(text, null), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Reminders_widget_orders_by_due_and_flags_overdue_and_today()
    {
        var (clock, time) = TestClock.Create();
        using var store = Store(time);
        var ct = TestContext.Current.CancellationToken;
        await store.AddAsync(new NewReminder("someday", null), ct);
        await store.AddAsync(new NewReminder("today", new DateOnly(2026, 12, 15)), ct);
        await store.AddAsync(new NewReminder("late", new DateOnly(2026, 12, 1)), ct);

        var list = (ReminderList)await new RemindersProvider(store, clock).FetchAsync(ct);

        Assert.Equal(["late", "today", "someday"], list.Open.Select(r => r.Text));
        Assert.True(list.Open[0].Overdue);
        Assert.True(list.Open[1].DueToday);
    }

    private static void AssertClose(TimeOnly expected, TimeOnly actual) =>
        Assert.True(Math.Abs((expected - actual).TotalMinutes) <= 3 || Math.Abs((actual - expected).TotalMinutes) <= 3,
            $"Expected about {expected}, got {actual}.");

    private JsonFileReminderStore Store(TimeProvider time) =>
        new(Options.Create(new StorageOptions { DataDirectory = _dataDirectory }),
            new HostingEnvironment { ContentRootPath = Path.GetTempPath() }, time);
}
