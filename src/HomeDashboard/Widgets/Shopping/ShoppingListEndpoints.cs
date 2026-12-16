using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Shopping;

/// <summary>
/// REST API for phones and the TV MCP server. Every change asks for an immediate widget refresh, which pushes the
/// new list to every connected screen over SignalR.
/// </summary>
internal static class ShoppingListEndpoints
{
    public const string Path = "/shopping";

    public static RouteGroupBuilder MapShoppingListEndpoints(this RouteGroupBuilder api)
    {
        var shopping = api.MapGroup(Path);

        shopping.MapGet("/", (IShoppingListStore store, CancellationToken cancellationToken) => store.ListAsync(cancellationToken));

        shopping.MapPost("/", async (NewShoppingItem body, IShoppingListStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
        {
            var errors = body.Validate();
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var (item, created) = await store.AddAsync(body, cancellationToken).ConfigureAwait(false);
            refresh.Request(ShoppingListProvider.WidgetKey);
            return created ? Results.Created($"/api{Path}/{item.Id}", item) : Results.Ok(item);
        });

        shopping.MapPost("/{id:guid}/check", (Guid id, IShoppingListStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
            SetCheckedAsync(id, isChecked: true, store, refresh, cancellationToken));

        shopping.MapPost("/{id:guid}/uncheck", (Guid id, IShoppingListStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
            SetCheckedAsync(id, isChecked: false, store, refresh, cancellationToken));

        shopping.MapDelete("/{id:guid}", async (Guid id, IShoppingListStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
        {
            if (!await store.RemoveAsync(id, cancellationToken).ConfigureAwait(false))
            {
                return Results.NotFound();
            }

            refresh.Request(ShoppingListProvider.WidgetKey);
            return Results.NoContent();
        });

        shopping.MapDelete("/checked", async (IShoppingListStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken) =>
        {
            var removed = await store.ClearCheckedAsync(cancellationToken).ConfigureAwait(false);
            refresh.Request(ShoppingListProvider.WidgetKey);
            return Results.Ok(new { removed });
        });

        return shopping;
    }

    private static async Task<IResult> SetCheckedAsync(
        Guid id, bool isChecked, IShoppingListStore store, IWidgetRefreshTrigger refresh, CancellationToken cancellationToken)
    {
        var item = await store.SetCheckedAsync(id, isChecked, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return Results.NotFound();
        }

        refresh.Request(ShoppingListProvider.WidgetKey);
        return Results.Ok(item);
    }
}
