using HomeDashboard.Configuration;
using HomeDashboard.Storage;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Shopping;

/// <summary>The shopping list in <c>shopping-list.json</c>. Checked items are pruned after <see cref="KeepCheckedFor"/>.</summary>
internal sealed class JsonFileShoppingListStore : IShoppingListStore, IDisposable
{
    internal static readonly TimeSpan KeepCheckedFor = TimeSpan.FromDays(2);

    private readonly JsonListFile<ShoppingItem> _file;
    private readonly TimeProvider _time;

    public JsonFileShoppingListStore(IOptions<StorageOptions> options, IHostEnvironment environment, TimeProvider time)
    {
        _time = time;
        _file = new JsonListFile<ShoppingItem>(
            DataDirectory.FilePath(options, environment, "shopping-list.json"),
            retain: i => i.CheckedAt is null || i.CheckedAt > _time.GetUtcNow() - KeepCheckedFor);
    }

    public Task<IReadOnlyList<ShoppingItem>> ListAsync(CancellationToken cancellationToken) => _file.ReadAsync(cancellationToken);

    public Task<ShoppingAddResult> AddAsync(NewShoppingItem item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        var errors = item.Validate();
        if (errors.Count > 0)
        {
            throw new ArgumentException(string.Join(" ", errors.Values.SelectMany(e => e)), nameof(item));
        }

        var name = item.Name.Trim();
        var quantity = string.IsNullOrWhiteSpace(item.Quantity) ? null : item.Quantity.Trim();

        return _file.UpdateAsync(all =>
        {
            var index = all.FindIndex(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                all[index] = all[index] with { Quantity = quantity ?? all[index].Quantity, CheckedAt = null };
                return ListUpdate<ShoppingAddResult>.Saved(new ShoppingAddResult(all[index], Created: false));
            }

            var created = new ShoppingItem(Guid.NewGuid(), name, quantity, _time.GetUtcNow(), null);
            all.Add(created);
            return ListUpdate<ShoppingAddResult>.Saved(new ShoppingAddResult(created, Created: true));
        }, cancellationToken);
    }

    public Task<ShoppingItem?> SetCheckedAsync(Guid id, bool isChecked, CancellationToken cancellationToken) =>
        _file.UpdateAsync(all =>
        {
            var index = all.FindIndex(i => i.Id == id);
            if (index < 0)
            {
                return ListUpdate<ShoppingItem?>.Unchanged(null);
            }

            var current = all[index];
            if (current.IsChecked == isChecked)
            {
                // Idempotent: a second phone tapping the same item keeps the first tap's time.
                return ListUpdate<ShoppingItem?>.Unchanged(current);
            }

            all[index] = current with { CheckedAt = isChecked ? _time.GetUtcNow() : null };
            return ListUpdate<ShoppingItem?>.Saved(all[index]);
        }, cancellationToken);

    public Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken) =>
        _file.UpdateAsync(all => all.RemoveAll(i => i.Id == id) > 0
            ? ListUpdate<bool>.Saved(true)
            : ListUpdate<bool>.Unchanged(false), cancellationToken);

    public Task<int> ClearCheckedAsync(CancellationToken cancellationToken) =>
        _file.UpdateAsync(all => all.RemoveAll(i => i.IsChecked) is var removed and > 0
            ? ListUpdate<int>.Saved(removed)
            : ListUpdate<int>.Unchanged(0), cancellationToken);

    public void Dispose() => _file.Dispose();
}
