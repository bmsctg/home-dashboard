using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Shopping;

/// <summary>Open items in the order they were added, then checked items, most recent first.</summary>
internal sealed class ShoppingListProvider(IShoppingListStore store) : IWidgetProvider
{
    public const string WidgetKey = "shopping";

    public string Key => WidgetKey;

    // Every change triggers an immediate refresh; the interval only drops checked items once they expire.
    public TimeSpan RefreshInterval => TimeSpan.FromMinutes(15);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var items = await store.ListAsync(cancellationToken).ConfigureAwait(false);

        var open = items.Where(i => !i.IsChecked).OrderBy(i => i.AddedAt).Select(ToEntry).ToList();
        var bought = items.Where(i => i.IsChecked).OrderByDescending(i => i.CheckedAt).Select(ToEntry).ToList();

        return new ShoppingListView(open, bought);
    }

    private static ShoppingListEntry ToEntry(ShoppingItem item) => new(item.Id, item.Name, item.Quantity);
}
