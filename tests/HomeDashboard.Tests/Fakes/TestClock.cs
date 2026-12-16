using HomeDashboard.Configuration;
using HomeDashboard.Core;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace HomeDashboard.Tests.Fakes;

internal static class TestClock
{
    /// <summary>2026-12-15 07:00 in Stockholm (UTC+1), the moment the fixtures were captured.</summary>
    public static readonly DateTimeOffset FixtureNow = new(2026, 12, 15, 6, 0, 0, TimeSpan.Zero);

    public static HomeOptions Home => new() { Name = "Test", Latitude = 59.1027, Longitude = 18.0465, TimeZone = "Europe/Stockholm" };

    public static (HomeClock Clock, FakeTimeProvider Time) Create(DateTimeOffset? utcNow = null)
    {
        var time = new FakeTimeProvider(utcNow ?? FixtureNow);
        return (new HomeClock(time, Options.Create(Home)), time);
    }

    /// <summary>Local Stockholm wall-clock time on the fixture day.</summary>
    public static DateTimeOffset Local(int hour, int minute = 0, int dayOffset = 0) =>
        new DateTimeOffset(2026, 12, 15 + dayOffset, hour, minute, 0, TimeSpan.FromHours(1));
}
