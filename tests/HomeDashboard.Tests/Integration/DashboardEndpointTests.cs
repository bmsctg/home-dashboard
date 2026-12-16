using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeDashboard.Widgets.Reminders;
using HomeDashboard.Widgets.Shopping;
using Microsoft.AspNetCore.SignalR.Client;

namespace HomeDashboard.Tests.Integration;

public sealed class DashboardEndpointTests(DashboardFactory factory) : IClassFixture<DashboardFactory>
{
    private static readonly string[] AllWidgets =
        ["alerts", "calendar", "camera", "consumption", "electricity-price", "prayer", "reminders", "shopping", "today", "transit", "waste", "weather"];

    [Fact]
    public async Task Serves_the_page_and_health()
    {
        using var client = factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        var page = await client.GetStringAsync(new Uri("/", UriKind.Relative), ct);
        Assert.Contains("data-widget=\"transit\"", page, StringComparison.Ordinal);
        Assert.Equal("ok", await client.GetStringAsync(new Uri("/healthz", UriKind.Relative), ct));
    }

    [Fact]
    public async Task Lists_every_widget()
    {
        using var client = factory.CreateClient();

        var widgets = await client.GetFromJsonAsync<JsonElement[]>("/api/widgets", TestContext.Current.CancellationToken);

        Assert.Equal(AllWidgets, widgets!.Select(w => w.GetProperty("key").GetString()));
    }

    [Fact]
    public async Task Reminder_lifecycle_updates_the_widget()
    {
        using var client = factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        var created = await client.PostAsJsonAsync("/api/reminders", new NewReminder("Water the plants", null), ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var reminder = (await created.Content.ReadFromJsonAsync<Reminder>(ct))!;

        await WaitUntilAsync(async () => (await WidgetJsonAsync(client, "reminders", ct)).Contains("Water the plants", StringComparison.Ordinal), ct);

        var done = await client.PostAsync(new Uri($"/api/reminders/{reminder.Id}/complete", UriKind.Relative), null, ct);
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        await WaitUntilAsync(async () => !(await WidgetJsonAsync(client, "reminders", ct)).Contains("Water the plants", StringComparison.Ordinal), ct);

        var deleted = await client.DeleteAsync(new Uri($"/api/reminders/{reminder.Id}", UriKind.Relative), ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(new Uri($"/api/reminders/{reminder.Id}", UriKind.Relative), ct)).StatusCode);
    }

    [Fact]
    public async Task Rejects_empty_reminders()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/reminders", new NewReminder(" ", null), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Shopping_list_lifecycle_updates_the_widget()
    {
        using var client = factory.CreateClient();
        var ct = TestContext.Current.CancellationToken;

        var created = await client.PostAsJsonAsync("/api/shopping", new NewShoppingItem("Oat milk", "2"), ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var item = (await created.Content.ReadFromJsonAsync<ShoppingItem>(ct))!;
        await WaitUntilAsync(async () => OpenNames(await WidgetJsonAsync(client, "shopping", ct)).Contains("Oat milk"), ct);

        var duplicate = await client.PostAsJsonAsync("/api/shopping", new NewShoppingItem("oat milk"), ct);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(new Uri($"/api/shopping/{item.Id}/check", UriKind.Relative), null, ct)).StatusCode);
        await WaitUntilAsync(async () => !OpenNames(await WidgetJsonAsync(client, "shopping", ct)).Contains("Oat milk"), ct);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(new Uri($"/api/shopping/{item.Id}/uncheck", UriKind.Relative), null, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(new Uri($"/api/shopping/{item.Id}", UriKind.Relative), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(new Uri($"/api/shopping/{item.Id}", UriKind.Relative), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync(new Uri("/api/shopping/checked", UriKind.Relative), ct)).StatusCode);
    }

    [Fact]
    public async Task Rejects_empty_shopping_items()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/shopping", new NewShoppingItem(" "), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Hub_pushes_a_shopping_change_to_connected_screens()
    {
        var ct = TestContext.Current.CancellationToken;
        var pushed = new TaskCompletionSource();

        await using var connection = HubConnection();
        connection.On<JsonElement>("widget", snapshot =>
        {
            if (snapshot.GetProperty("key").GetString() == "shopping"
                && snapshot.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                && data.GetProperty("open").EnumerateArray().Any(i => i.GetProperty("name").GetString() == "Pushed bananas"))
            {
                pushed.TrySetResult();
            }
        });
        await connection.StartAsync(ct);

        using var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/shopping", new NewShoppingItem("Pushed bananas"), ct);

        await pushed.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    [Fact]
    public async Task Camera_without_configuration_is_404()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/camera/snapshot", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Hub_sends_every_snapshot_on_connect()
    {
        var ct = TestContext.Current.CancellationToken;
        var keys = new HashSet<string>();
        var all = new TaskCompletionSource();

        await using var connection = HubConnection();
        connection.On<JsonElement>("widget", snapshot =>
        {
            lock (keys)
            {
                keys.Add(snapshot.GetProperty("key").GetString()!);
                if (keys.IsSupersetOf(AllWidgets))
                {
                    all.TrySetResult();
                }
            }
        });

        await connection.StartAsync(ct);
        await all.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    private HubConnection HubConnection() =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/dashboard"), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
            })
            .Build();

    private static List<string?> OpenNames(string snapshotJson)
    {
        using var doc = JsonDocument.Parse(snapshotJson);
        return doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
            ? [.. data.GetProperty("open").EnumerateArray().Select(i => i.GetProperty("name").GetString())]
            : [];
    }

    private static async Task<string> WidgetJsonAsync(HttpClient client, string key, CancellationToken ct) =>
        await client.GetStringAsync(new Uri($"/api/widgets/{key}", UriKind.Relative), ct);

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, CancellationToken ct)
    {
        for (var i = 0; i < 50; i++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100, ct);
        }

        Assert.Fail("Condition not met within 5 seconds.");
    }
}
