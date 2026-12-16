using System.Net;
using HomeDashboard.Configuration;
using HomeDashboard.Core;
using HomeDashboard.Security;
using HomeDashboard.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Tests.Unit;

public sealed class CoreTests
{
    [Fact]
    public async Task Refresh_stores_and_publishes_fresh_data()
    {
        var (service, store, publisher) = Service();
        var provider = new ScriptedProvider("x") { Result = () => "hello" };

        await service.RefreshAsync(provider, TestContext.Current.CancellationToken);

        var snapshot = store.Find("x")!;
        Assert.Equal(WidgetStatus.Ok, snapshot.Status);
        Assert.Equal("hello", snapshot.Data);
        Assert.Equal(TestClock.FixtureNow, snapshot.UpdatedAt);
        Assert.Same(snapshot, Assert.Single(publisher.Published));
    }

    [Fact]
    public async Task Failure_keeps_last_good_data_and_marks_it_stale()
    {
        var (service, store, _) = Service();
        var provider = new ScriptedProvider("x") { Result = () => "good" };
        await service.RefreshAsync(provider, TestContext.Current.CancellationToken);

        provider.Result = () => throw new HttpRequestException("boom", null, HttpStatusCode.BadGateway);
        await service.RefreshAsync(provider, TestContext.Current.CancellationToken);

        var snapshot = store.Find("x")!;
        Assert.Equal(WidgetStatus.Stale, snapshot.Status);
        Assert.Equal("good", snapshot.Data);
        Assert.Equal("Source answered 502 BadGateway.", snapshot.Message);
    }

    [Fact]
    public async Task Not_configured_is_reported_with_its_message()
    {
        var (service, store, _) = Service();
        var provider = new ScriptedProvider("x") { Result = () => throw new WidgetNotConfiguredException("Set X") };

        await service.RefreshAsync(provider, TestContext.Current.CancellationToken);

        Assert.Equal(WidgetSnapshot.NotConfigured("x", "Set X"), store.Find("x"));
    }

    [Fact]
    public async Task A_publish_failure_does_not_lose_the_snapshot()
    {
        var (service, store, publisher) = Service();
        publisher.Fail = true;

        await service.RefreshAsync(new ScriptedProvider("x") { Result = () => 1 }, TestContext.Current.CancellationToken);

        Assert.Equal(WidgetStatus.Ok, store.Find("x")!.Status);
    }

    [Fact]
    public void Trigger_collapses_repeated_requests()
    {
        var trigger = new WidgetRefreshTrigger();

        trigger.Request("x");
        trigger.Request("x");

        var reader = trigger.Signals("x");
        Assert.True(reader.TryRead(out _));
        Assert.False(reader.TryRead(out _));
    }

    [Fact]
    public void Home_clock_reads_sl_wall_clock_times_in_stockholm_time()
    {
        var (clock, _) = TestClock.Create();

        Assert.Equal(TimeSpan.FromHours(1), clock.FromLocal(new DateTime(2026, 12, 15, 7, 0, 0)).Offset);
        Assert.Equal(TimeSpan.FromHours(2), clock.FromLocal(new DateTime(2026, 7, 1, 7, 0, 0)).Offset);
        Assert.Equal(new DateOnly(2026, 12, 15), clock.Today);
    }

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("192.168.1.23", true)]
    [InlineData("::ffff:192.168.1.23", true)]
    [InlineData("100.101.102.103", true)]
    [InlineData("fd7a:115c:a1e0::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2001:4860:4860::8888", false)]
    public void Default_networks_allow_local_lan_and_tailnet_only(string address, bool allowed) =>
        Assert.Equal(allowed, Middleware(new NetworkAccessOptions()).IsAllowed(IPAddress.Parse(address)));

    [Fact]
    public async Task Middleware_rejects_outside_addresses_with_403()
    {
        var called = false;
        var middleware = new NetworkAccessMiddleware(_ => { called = true; return Task.CompletedTask; },
            Options.Create(new NetworkAccessOptions { AllowedNetworks = ["10.0.0.0/8"] }), NullLogger<NetworkAccessMiddleware>.Instance);
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.5");

        await middleware.InvokeAsync(context);

        Assert.False(called);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("text/plain; charset=utf-8", context.Response.ContentType);
    }

    [Fact]
    public void Invalid_cidr_fails_validation() =>
        Assert.True(new NetworkAccessOptionsValidator().Validate(null, new NetworkAccessOptions { AllowedNetworks = ["nope"] }).Failed);

    private static NetworkAccessMiddleware Middleware(NetworkAccessOptions options) =>
        new(_ => Task.CompletedTask, Options.Create(options), NullLogger<NetworkAccessMiddleware>.Instance);

    private static (WidgetRefreshService Service, WidgetStore Store, RecordingPublisher Publisher) Service()
    {
        var store = new WidgetStore();
        var publisher = new RecordingPublisher();
        var service = new WidgetRefreshService([], store, publisher, new WidgetRefreshTrigger(), TestClock.Create().Time,
            Options.Create(new RefreshOptions()), NullLogger<WidgetRefreshService>.Instance);
        return (service, store, publisher);
    }

    private sealed class ScriptedProvider(string key) : IWidgetProvider
    {
        public Func<object> Result { get; set; } = () => new object();

        public string Key => key;

        public TimeSpan RefreshInterval => TimeSpan.FromMinutes(1);

        public Task<object> FetchAsync(CancellationToken cancellationToken) => Task.FromResult(Result());
    }

    private sealed class RecordingPublisher : IWidgetPublisher
    {
        public List<WidgetSnapshot> Published { get; } = [];

        public bool Fail { get; set; }

        public Task PublishAsync(WidgetSnapshot snapshot, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvalidOperationException("hub down");
            }

            Published.Add(snapshot);
            return Task.CompletedTask;
        }
    }
}
