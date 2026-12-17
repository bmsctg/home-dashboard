using System.Net;
using HomeDashboard.Configuration;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Transit;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace HomeDashboard.Tests.Unit;

public sealed class VehicleTrackerTests
{
    private const long Journey = 2026121602357;

    private readonly FakeSl _sl = new();
    private readonly FakeTimeProvider _time;
    private readonly VehicleTracker _tracker;

    private readonly TransitStopOptions _stop = new() { Name = "Home", TrackStops = ["Handen", "Jordbro", "Krigslida", "Hemfosa"] };

    public VehicleTrackerTests()
    {
        (var clock, _time) = TestClock.Create();
        _tracker = new VehicleTracker(_sl, new SlSiteResolver(_sl), clock, Options.Create(new TransitOptions()), NullLogger<VehicleTracker>.Instance);
    }

    private async Task<VehicleLocation?> LocateAsync(int? delay = 8, bool cancelled = false)
    {
        var departure = new TransitDeparture("43", "TRAIN", "Nynäshamn", "", TestClock.Local(7, 22), TestClock.Local(7, 30),
            delay, cancelled, null, null, Journey);
        var board = await _tracker.LocateAsync(_stop, new StopBoard("Home", [departure], [], null), TestContext.Current.CancellationToken);
        return board.Departures[0].Vehicle;
    }

    [Fact]
    public async Task Next_stop_is_the_earliest_one_before_home_that_still_expects_the_journey()
    {
        _sl.Expect("Jordbro", 7, 15);
        _sl.Expect("Krigslida", 7, 25);
        _sl.Expect("Hemfosa", 7, 35); // After home.

        Assert.Equal(new VehicleLocation(null, "Jordbro", TestClock.Local(7, 15), AtStop: false, Started: true), await LocateAsync());
    }

    [Fact]
    public async Task Remembers_the_last_stop_passed_all_the_way_home()
    {
        _sl.Expect("Handen", 7, 5);
        _sl.Expect("Jordbro", 7, 15);
        _sl.Expect("Krigslida", 7, 25);
        Assert.Null((await LocateAsync())!.LastStop);

        _sl.Clear("Handen");
        _sl.Clear("Jordbro");
        _time.Advance(TimeSpan.FromMinutes(16));
        var between = await LocateAsync();
        Assert.Equal(("Jordbro", "Krigslida"), (between!.LastStop, between.NextStop));

        _sl.Clear("Krigslida");
        _time.Advance(TimeSpan.FromMinutes(10));
        var last = await LocateAsync();
        Assert.Equal(("Krigslida", "Home"), (last!.LastStop, last.NextStop));
    }

    [Fact]
    public async Task A_stop_missing_before_it_is_due_is_still_ahead()
    {
        _sl.Expect("Handen", 7, 5);
        _sl.Expect("Jordbro", 7, 15);
        await LocateAsync();

        _sl.Clear("Handen");
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal((null, "Handen"), Stops(await LocateAsync()));

        _sl.Expect("Handen", 7, 5);
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal((null, "Handen"), Stops(await LocateAsync()));

        static (string?, string) Stops(VehicleLocation? v) => (v!.LastStop, v.NextStop);
    }

    [Fact]
    public async Task A_stop_dropped_further_ahead_is_not_reported_as_passed()
    {
        _sl.Expect("Handen", 7, 5);
        _sl.Expect("Jordbro", 7, 15);
        await LocateAsync();

        _sl.Clear("Jordbro");
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.Null((await LocateAsync())!.LastStop);
    }

    [Theory]
    [InlineData("ATSTOP", "NORMALPROGRESS", true, true)]
    [InlineData("EXPECTED", "ASSIGNED", false, false)]
    public async Task Reports_standing_at_a_stop_and_not_started(string state, string journeyState, bool atStop, bool started)
    {
        _sl.Expect("Handen", 7, 5, state, journeyState);

        var vehicle = await LocateAsync();

        Assert.Equal((atStop, started), (vehicle!.AtStop, vehicle.Started));
    }

    [Fact]
    public async Task Ignores_departed_calls_and_journeys_never_seen_on_the_way()
    {
        _sl.Expect("Handen", 7, 5, "DEPARTED");

        Assert.Null(await LocateAsync());
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(1, false)]
    [InlineData(8, true)]
    public async Task Asks_nothing_when_on_time_or_cancelled(int? delay, bool cancelled)
    {
        _sl.Expect("Handen", 7, 5);

        Assert.Null(await LocateAsync(delay, cancelled));
        Assert.Equal(0, _sl.Requests);
    }

    [Fact]
    public async Task Reuses_answers_for_about_a_minute()
    {
        await LocateAsync();
        _time.Advance(TimeSpan.FromSeconds(30));
        await LocateAsync();
        Assert.Equal(4, _sl.Requests);

        _time.Advance(TimeSpan.FromSeconds(30));
        await LocateAsync();
        Assert.Equal(8, _sl.Requests);
    }

    [Fact]
    public async Task Failing_lookup_keeps_the_departure_without_a_location()
    {
        _sl.Expect("Handen", 7, 5);
        _sl.Fail = true;

        Assert.Null(await LocateAsync());
    }

    private sealed class FakeSl : ISlTransportClient
    {
        private static readonly string[] Names = ["Handen", "Jordbro", "Krigslida", "Hemfosa"];
        private readonly Dictionary<int, SlDeparture> _calls = [];
        private int _requests;

        public int Requests => _requests;

        public bool Fail { get; set; }

        public void Expect(string stop, int hour, int minute, string state = "EXPECTED", string journeyState = "NORMALPROGRESS") =>
            _calls[Array.IndexOf(Names, stop)] = new SlDeparture("Nynäshamn", 1, state, null, null,
                new DateTime(2026, 12, 15, hour, minute, 0), new SlJourney(Journey, journeyState), null, null, null);

        public void Clear(string stop) => _calls.Remove(Array.IndexOf(Names, stop));

        public Task<IReadOnlyList<SlSite>> GetSitesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SlSite>>([.. Names.Select((name, id) => new SlSite(id, name))]);

        public Task<SlDeparturesResponse> GetDeparturesAsync(int siteId, int forecastMinutes, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            return Fail
                ? throw new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable)
                : Task.FromResult(new SlDeparturesResponse(_calls.TryGetValue(siteId, out var call) ? [call] : [], []));
        }
    }
}
