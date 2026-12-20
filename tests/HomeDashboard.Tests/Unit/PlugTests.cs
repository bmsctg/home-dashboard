using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using HomeDashboard.Tests.Fakes;
using HomeDashboard.Widgets.Plugs;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace HomeDashboard.Tests.Unit;

public sealed class TuyaProtocolTests
{
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("0123456789abcdef");

    [Fact]
    public void Crc32_matches_the_standard_check_value() =>
        Assert.Equal(0xCBF43926u, TuyaProtocol.Crc32("123456789"u8));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Frames_round_trip_after_garbage_and_in_pieces(bool hmac)
    {
        var frame = TuyaProtocol.Encode(7, TuyaCommand.DpQuery, [1, 2, 3], hmac ? Key : null);
        byte[] stream = [9, 9, .. frame];

        Assert.False(TuyaProtocol.TryDecode(stream.AsSpan(0, 10), hmac ? Key : null, out _, out var skipped));
        Assert.Equal(2, skipped);

        Assert.True(TuyaProtocol.TryDecode(stream, hmac ? Key : null, out var decoded, out var consumed));
        Assert.Equal(stream.Length, consumed);
        Assert.Equal((7u, TuyaCommand.DpQuery), (decoded!.Sequence, decoded.Command));
        Assert.Equal([1, 2, 3], decoded.Payload);
    }

    [Fact]
    public void A_frame_signed_with_another_key_is_a_wrong_key()
    {
        var frame = TuyaProtocol.Encode(1, TuyaCommand.Status, [1], "fedcba9876543210"u8.ToArray());
        Assert.Throws<TuyaKeyException>(() => TuyaProtocol.TryDecode(frame, Key, out _, out _));
    }

    [Fact]
    public void Replies_lose_return_code_and_version_header()
    {
        var encrypted = TuyaProtocol.Encrypt(Key, """{"dps":{"1":true}}"""u8);

        Assert.Equal("""{"dps":{"1":true}}""", TuyaProtocol.ReadPayload([0, 0, 0, 0, .. TuyaProtocol.VersionHeader("3.3"), .. encrypted], Key));
        Assert.Equal("""{"dps":{"1":true}}""", TuyaProtocol.ReadPayload([0, 0, 0, 0, .. encrypted], Key));
        Assert.Equal("""{"dps":{"1":true}}""", TuyaProtocol.ReadPayload(TuyaProtocol.Encrypt(Key, [.. TuyaProtocol.VersionHeader("3.4"), .. """{"dps":{"1":true}}"""u8]), Key));
        Assert.Equal(string.Empty, TuyaProtocol.ReadPayload([0, 0, 0, 0], Key));
    }

    [Fact]
    public void An_encrypted_reply_that_happens_to_start_with_a_brace_is_still_decrypted()
    {
        // Find a message whose ciphertext starts with '{' (about one in 256).
        var (message, encrypted) = Enumerable.Range(0, 100_000)
            .Select(i => "{\"dps\":{\"19\":" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}")
            .Select(m => (m, TuyaProtocol.Encrypt(Key, Encoding.UTF8.GetBytes(m))))
            .First(x => x.Item2[0] == (byte)'{');

        Assert.Equal(message, TuyaProtocol.ReadPayload(encrypted, Key));
        Assert.Equal(message, TuyaProtocol.ReadPayload([0, 0, 0, 0, .. encrypted], Key));
    }

    [Fact]
    public void Plain_json_replies_are_read_as_they_are() =>
        Assert.Equal("""{"dps":{"1":true},"t":1}""", TuyaProtocol.ReadPayload("""{"dps":{"1":true},"t":1}"""u8.ToArray(), Key));

    [Fact]
    public void Decrypting_with_the_wrong_key_is_reported_as_such()
    {
        var encrypted = TuyaProtocol.Encrypt(Key, """{"dps":{}}"""u8);
        Assert.Throws<TuyaKeyException>(() => TuyaProtocol.ReadPayload(encrypted, "fedcba9876543210"u8));
    }

    [Fact]
    public void Discovery_learns_address_and_version_from_broadcasts()
    {
        var json = """{"ip":"192.168.1.40","gwId":"bf00example0device0id1","active":2,"version":"3.4"}"""u8;
        var datagram = TuyaProtocol.Encode(0, (TuyaCommand)19, [0, 0, 0, 0, .. TuyaProtocol.Encrypt(TuyaProtocol.DiscoveryKey.ToArray(), json)], null);
        var discovery = new TuyaDiscovery(Options.Create(new PlugOptions()), new FakeTimeProvider(), NullLogger<TuyaDiscovery>.Instance);

        discovery.Observe(datagram, IPAddress.Parse("192.168.0.99"));
        discovery.Observe([1, 2, 3], IPAddress.Parse("192.168.0.98"));

        var found = discovery.Find("bf00example0device0id1");
        Assert.Equal((IPAddress.Parse("192.168.1.40"), "3.4"), (found!.Address, found.Version));
        Assert.Null(discovery.Find("other"));
    }

    [Fact]
    public void Readings_are_converted_to_units()
    {
        var dps = new JsonObject { ["1"] = false, ["18"] = 512, ["19"] = 1180, ["20"] = "2312" };
        Assert.Equal(new PlugReading(false, 118, 0.512, 231.2), TuyaPlugClient.ToReading(dps, new PlugOptions()));
        Assert.Equal(new PlugReading(true, null, null, null), TuyaPlugClient.ToReading(new JsonObject { ["1"] = true }, new PlugOptions()));
    }
}

public sealed class TuyaPlugClientTests
{
    private const string LocalKey = "0123456789abcdef";
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("3.3", false)]
    [InlineData("3.3", true)]
    [InlineData("3.4", false)]
    public async Task Reads_and_switches_a_plug(string version, bool device22)
    {
        await using var plug = new FakeTuyaPlug(version, LocalKey, device22);
        using var client = Client(plug);
        var device = Device(version);

        Assert.Equal(new PlugReading(true, 118, 0.512, 231.2), await client.ReadAsync(device, _ct));

        var switched = await client.SwitchAsync(device, on: false, _ct);
        Assert.False(switched!.On);
        Assert.False((bool)plug.Dps["1"]!);
        Assert.False((await client.ReadAsync(device, _ct)).On);
    }

    [Theory]
    [InlineData("3.3")]
    [InlineData("3.4")]
    public async Task A_wrong_key_fails_instead_of_reporting_nonsense(string version)
    {
        await using var plug = new FakeTuyaPlug(version, LocalKey);
        using var client = Client(plug);
        var device = Device(version);
        device.LocalKey = "fedcba9876543210";

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => client.ReadAsync(device, _ct));
        Assert.True(ex is TuyaKeyException or IOException, ex.ToString());
    }

    [Fact]
    public async Task A_plug_that_was_never_heard_from_is_reported_as_not_found()
    {
        using var client = new TuyaPlugClient(Options.Create(new PlugOptions()), new Heard(null));
        await Assert.ThrowsAsync<PlugNotFoundException>(() => client.ReadAsync(new PlugDevice { Id = "x", LocalKey = LocalKey }, _ct));
    }

    [Fact]
    public async Task Address_and_version_come_from_discovery_when_not_configured()
    {
        await using var plug = new FakeTuyaPlug("3.4", LocalKey);
        using var client = new TuyaPlugClient(Options.Create(new PlugOptions()), new Heard(new TuyaAnnouncement(IPAddress.Loopback, "3.4", DateTimeOffset.UtcNow)))
        {
            Port = plug.Port,
        };

        var reading = await client.ReadAsync(new PlugDevice { Id = FakeTuyaPlug.DeviceId, LocalKey = LocalKey }, _ct);
        Assert.Equal(118, reading.PowerWatts);
    }

    private static TuyaPlugClient Client(FakeTuyaPlug plug) =>
        new(Options.Create(new PlugOptions()), new Heard(null)) { Port = plug.Port };

    private static PlugDevice Device(string version) =>
        new() { Name = "Test", Id = FakeTuyaPlug.DeviceId, LocalKey = LocalKey, Ip = "127.0.0.1", Version = version };

    private sealed class Heard(TuyaAnnouncement? announcement) : ITuyaDiscovery
    {
        public TuyaAnnouncement? Find(string deviceId) => announcement;
    }
}

public sealed class PlugEnergyTests
{
    private static readonly DateOnly Day = new(2026, 12, 15);
    private static readonly DateTimeOffset Start = TestClock.Local(10);

    [Fact]
    public void Energy_is_power_over_time()
    {
        var ledger = new PlugEnergyLedger([]);
        ledger.Add("a", Start, Day, 1000);
        ledger.Add("a", Start.AddSeconds(60), Day, 1000);
        ledger.Add("a", Start.AddSeconds(120), Day, 0); // Average 500 W over the second minute.

        Assert.Equal(1000.0 / 60 / 1000 + 500.0 / 60 / 1000, ledger.Day("a", Day), 9);
        Assert.Equal(0, ledger.Day("b", Day));
        Assert.Equal(Day, ledger.FirstDay);
    }

    [Fact]
    public void Long_gaps_count_as_unknown_not_as_use()
    {
        var ledger = new PlugEnergyLedger([]);
        ledger.Add("a", Start, Day, 2000);
        ledger.Add("a", Start.AddMinutes(30), Day, 2000);

        Assert.Equal(0, ledger.Day("a", Day));
    }

    [Fact]
    public void Month_adds_up_saved_days_and_old_days_are_dropped_on_save()
    {
        var ledger = new PlugEnergyLedger(
        [
            new PlugEnergyDay("a", new DateOnly(2026, 11, 30), 5),
            new PlugEnergyDay("a", new DateOnly(2026, 12, 1), 1.5),
            new PlugEnergyDay("a", Day, 0.25),
            new PlugEnergyDay("b", Day, 9),
        ]);

        Assert.Equal(1.75, ledger.Month("a", Day));
        Assert.Equal([new DateOnly(2026, 12, 1), Day, Day], ledger.Days(new DateOnly(2026, 12, 1)).Select(d => d.Date));
    }
}

public sealed class PlugsProviderTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_plugs_the_tile_is_not_configured()
    {
        var (provider, _, _, _) = Create();
        using (provider)
        {
            await Assert.ThrowsAsync<WidgetNotConfiguredException>(() => provider.FetchAsync(_ct));
        }
    }

    [Fact]
    public async Task Shows_each_plug_adds_up_energy_and_saves_it()
    {
        var (provider, client, store, time) = Create(
            new PlugDevice { Name = "Kettle", Id = "k", LocalKey = "0123456789abcdef" },
            new PlugDevice { Name = "TV", Id = "t", LocalKey = "0123456789abcdef" });
        using (provider)
        {
            client.Readings["k"] = new PlugReading(true, 1200, 5.2, 230);
            client.Failures["t"] = new TuyaKeyException();
            await provider.FetchAsync(_ct);

            time.Advance(TimeSpan.FromSeconds(30));
            var view = (PlugsView)await provider.FetchAsync(_ct);

            var kettle = view.Plugs[0];
            Assert.Equal(("Kettle", true, true, true, 1200.0), (kettle.Name, kettle.Online, kettle.On, kettle.HasMeter, kettle.PowerWatts));
            Assert.Equal(0.01, kettle.TodayKwh, 9); // 1200 W for 30 s
            Assert.Equal(0.01, view.MonthKwh, 9);
            Assert.Equal(1200, view.PowerWatts);

            var tv = view.Plugs[1];
            Assert.Equal((false, (bool?)null, false, "Wrong local key"), (tv.Online, tv.On, tv.HasMeter, tv.Problem));

            Assert.Empty(store.Saved);
            time.Advance(TimeSpan.FromMinutes(5));
            await provider.FetchAsync(_ct);
            Assert.Equal("k", Assert.Single(store.Saved[^1]).PlugId);
        }
    }

    [Fact]
    public async Task A_plug_without_a_meter_says_so()
    {
        var (provider, client, _, _) = Create(new PlugDevice { Name = "Lamp", Id = "l", LocalKey = "0123456789abcdef" });
        using (provider)
        {
            client.Readings["l"] = new PlugReading(true, null, null, null);
            var lamp = Assert.Single(((PlugsView)await provider.FetchAsync(_ct)).Plugs);

            Assert.Equal((true, true, false), (lamp.Online, lamp.On, lamp.HasMeter));
        }
    }

    [Fact]
    public async Task Saved_energy_is_kept_across_restarts()
    {
        var device = new PlugDevice { Name = "Kettle", Id = "k", LocalKey = "0123456789abcdef" };
        var (provider, client, _, _) = Create([new PlugEnergyDay("k", new DateOnly(2026, 12, 1), 2), new PlugEnergyDay("k", new DateOnly(2026, 12, 15), 0.5)], device);
        using (provider)
        {
            client.Readings["k"] = new PlugReading(false, 0, 0, 230);
            var view = (PlugsView)await provider.FetchAsync(_ct);

            Assert.Equal((0.5, 2.5), (view.Plugs[0].TodayKwh, view.Plugs[0].MonthKwh));
            Assert.Equal(new DateOnly(2026, 12, 1), view.TrackedSince);
        }
    }

    private static (PlugsProvider, FakeClient, MemoryStore, FakeTimeProvider) Create(params PlugDevice[] devices) => Create([], devices);

    private static (PlugsProvider, FakeClient, MemoryStore, FakeTimeProvider) Create(IReadOnlyList<PlugEnergyDay> saved, params PlugDevice[] devices)
    {
        var options = new PlugOptions();
        foreach (var d in devices)
        {
            options.Devices.Add(d);
        }

        var (clock, time) = TestClock.Create(TestClock.Local(10).ToUniversalTime());
        var client = new FakeClient();
        var store = new MemoryStore(saved);
        var provider = new PlugsProvider(Options.Create(options), client, store, clock, new Lifetime(), NullLogger<PlugsProvider>.Instance);
        return (provider, client, store, time);
    }

    private sealed class FakeClient : IPlugClient
    {
        public Dictionary<string, PlugReading> Readings { get; } = [];

        public Dictionary<string, Exception> Failures { get; } = [];

        public Task<PlugReading> ReadAsync(PlugDevice device, CancellationToken cancellationToken) =>
            Failures.TryGetValue(device.Id, out var ex) ? Task.FromException<PlugReading>(ex) : Task.FromResult(Readings[device.Id]);

        public Task<PlugReading?> SwitchAsync(PlugDevice device, bool on, CancellationToken cancellationToken) =>
            Task.FromResult<PlugReading?>(Readings[device.Id] with { On = on });
    }

    private sealed class MemoryStore(IReadOnlyList<PlugEnergyDay> saved) : IPlugEnergyStore
    {
        public List<IReadOnlyList<PlugEnergyDay>> Saved { get; } = [];

        public Task<IReadOnlyList<PlugEnergyDay>> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(saved);

        public Task SaveAsync(IReadOnlyList<PlugEnergyDay> days, CancellationToken cancellationToken)
        {
            Saved.Add(days);
            return Task.CompletedTask;
        }
    }

    private sealed class Lifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }
}
