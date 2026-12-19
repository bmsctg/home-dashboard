using HomeDashboard.Core;
using HomeDashboard.Widgets.Camera;
using HomeDashboard.Widgets.Prayer;
using HomeDashboard.Widgets.Reminders;
using HomeDashboard.Widgets.Shopping;

namespace HomeDashboard.Hosting;

internal static class EndpointRouteBuilderExtensions
{
    public const string HealthPath = "/healthz";

    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<DashboardHub>(DashboardHub.Path);
        endpoints.MapGet(HealthPath, () => Results.Text("ok"));

        var api = endpoints.MapGroup("/api");

        api.MapGet("/widgets", (IWidgetStore store) => store.All);
        api.MapGet("/widgets/{key}", (string key, IWidgetStore store) =>
            store.Find(key) is { } snapshot ? Results.Ok(snapshot) : Results.NotFound());

        api.MapCameraEndpoints();
        api.MapAdhanEndpoints();
        api.MapReminderEndpoints();
        api.MapShoppingListEndpoints();

        return endpoints;
    }

    /// <summary>The adhan recording: <c>/api/adhan/regular</c> or <c>/api/adhan/fajr</c> (falls back to the regular one).</summary>
    private static void MapAdhanEndpoints(this RouteGroupBuilder api) =>
        api.MapGet("/adhan/{kind}", (string kind, AdhanFiles files) =>
        {
            if (kind is not ("regular" or "fajr"))
            {
                return Results.NotFound();
            }

            return files.Find(fajr: kind == "fajr") is { } file
                ? Results.File(file.Path, file.ContentType, lastModified: File.GetLastWriteTimeUtc(file.Path), enableRangeProcessing: true)
                : Results.NotFound();
        });

    private static void MapCameraEndpoints(this RouteGroupBuilder api) =>
        api.MapGet("/camera/snapshot", async (ICameraSnapshotSource camera, CancellationToken cancellationToken) =>
        {
            try
            {
                var frame = await camera.GetFrameAsync(cancellationToken).ConfigureAwait(false);
                return frame is null ? Results.NotFound() : Results.File(frame.Bytes, frame.ContentType);
            }
            catch (HttpRequestException)
            {
                return Results.StatusCode(StatusCodes.Status502BadGateway);
            }
        });

    private static void MapReminderEndpoints(this RouteGroupBuilder api)
    {
        var reminders = api.MapGroup("/reminders");

        reminders.MapGet("/", (IReminderStore store, CancellationToken cancellationToken) => store.ListAsync(cancellationToken));

        reminders.MapPost("/", async (NewReminder body, IReminderStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(body.Text) || body.Text.Trim().Length > Reminder.MaxTextLength)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["text"] = [$"Text must be 1-{Reminder.MaxTextLength} characters."],
                });
            }

            var created = await store.AddAsync(body, cancellationToken).ConfigureAwait(false);
            refresh.Request(RemindersProvider.WidgetKey);
            return Results.Created($"/api/reminders/{created.Id}", created);
        });

        reminders.MapPost("/{id:guid}/complete", async (Guid id, IReminderStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
        {
            var done = await store.CompleteAsync(id, cancellationToken).ConfigureAwait(false);
            if (done is null)
            {
                return Results.NotFound();
            }

            refresh.Request(RemindersProvider.WidgetKey);
            return Results.Ok(done);
        });

        reminders.MapDelete("/{id:guid}", async (Guid id, IReminderStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
        {
            if (!await store.DeleteAsync(id, cancellationToken).ConfigureAwait(false))
            {
                return Results.NotFound();
            }

            refresh.Request(RemindersProvider.WidgetKey);
            return Results.NoContent();
        });
    }
}
