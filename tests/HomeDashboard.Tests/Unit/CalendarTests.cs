using System.Net;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Calendar;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Tests.Unit;

public sealed class CalendarTests
{
    private static readonly DateTimeOffset From = TestClock.Local(0);
    private static readonly DateTimeOffset To = TestClock.Local(0, 0, 7);

    [Fact]
    public void Outlook_feed_expands_weekday_recurrence_in_its_windows_time_zone()
    {
        var events = IcsAgendaReader.Read(TestData.Text("outlook.ics"), "Work", "#123456", From, To, TestClock.Create().Clock);

        var standups = events.Where(e => e.Title == "Daily stand-up").ToList();
        Assert.Equal(5, standups.Count); // Tue 15 to Mon 21 Dec: five weekdays
        Assert.Equal(TestClock.Local(9, 15), standups[0].Start);
        Assert.All(standups, e => Assert.NotEqual(DayOfWeek.Saturday, e.Start.DayOfWeek));
        Assert.Equal("Teams", standups[0].Location);
        Assert.Contains(events, e => e.Title == "Sprint review" && e.Start == TestClock.Local(14, 0, 2));
    }

    [Fact]
    public void Google_feed_handles_all_day_and_utc_events_and_drops_old_ones()
    {
        var events = IcsAgendaReader.Read(TestData.Text("google.ics"), "Family", "#00ff00", From, To, TestClock.Create().Clock);

        var allDay = Assert.Single(events, e => e.AllDay);
        Assert.Equal(TestClock.Local(0), allDay.Start);
        Assert.Equal(TestClock.Local(0, 0, 1), allDay.End);

        var dentist = Assert.Single(events, e => e.Title == "Tandläkare");
        Assert.Equal(TestClock.Local(16, 0, 1), dentist.Start);
        Assert.DoesNotContain(events, e => e.Title == "Long ago");
    }

    [Theory]
    [InlineData("webcal://outlook.office365.com/owa/calendar/x/reachcalendar.ics", "https://outlook.office365.com/owa/calendar/x/reachcalendar.ics")]
    [InlineData("https://calendar.google.com/calendar/ical/a/private-b/basic.ics", "https://calendar.google.com/calendar/ical/a/private-b/basic.ics")]
    public void Webcal_links_become_https(string input, string expected) =>
        Assert.Equal(new Uri(expected), CalendarProvider.ToHttps(input));

    [Fact]
    public async Task Provider_merges_feeds_sorted_and_reports_broken_ones()
    {
        var handler = new StubHttpHandler()
            .OnFile("/outlook.ics", "outlook.ics", "text/calendar")
            .OnFile("/google.ics", "google.ics", "text/calendar")
            .OnStatus("/broken.ics", HttpStatusCode.Forbidden);

        var agenda = (CalendarAgenda)await Provider(handler, ("Work", "outlook"), ("Family", "google"), ("Old", "broken"))
            .FetchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Old"], agenda.FailedFeeds);
        Assert.Equal(agenda.Events.OrderBy(e => e.Start), agenda.Events);
        Assert.True(agenda.Events[0].AllDay);
        Assert.Contains(agenda.Events, e => e.Calendar == "Work");
        Assert.Contains(agenda.Events, e => e.Calendar == "Family");
    }

    [Fact]
    public async Task Provider_without_feeds_is_not_configured()
    {
        await Assert.ThrowsAsync<WidgetNotConfiguredException>(() =>
            Provider(new StubHttpHandler()).FetchAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Provider_fails_when_every_feed_fails()
    {
        var handler = new StubHttpHandler().OnStatus("/", HttpStatusCode.NotFound);

        await Assert.ThrowsAsync<WidgetSourceException>(() =>
            Provider(handler, ("Work", "outlook")).FetchAsync(TestContext.Current.CancellationToken));
    }

    private static CalendarProvider Provider(StubHttpHandler handler, params (string Name, string File)[] feeds)
    {
        var options = new CalendarOptions();
        foreach (var (name, file) in feeds)
        {
            options.Feeds[name] = new CalendarFeedOptions { Url = $"https://cal.test/{file}.ics" };
        }

        return new CalendarProvider(new HttpCalendarFeedSource(new HttpClient(handler)), TestClock.Create().Clock,
            Options.Create(options), NullLogger<CalendarProvider>.Instance);
    }
}
