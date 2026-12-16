namespace HomeDashboard.Widgets.Shopping;

/// <summary>Persistence for the shared family shopping list.</summary>
public interface IShoppingListStore
{
    /// <summary>Open items and recently checked ones.</summary>
    Task<IReadOnlyList<ShoppingItem>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds an item. Names match case-insensitively: adding something already on the list returns that entry
    /// (unchecked again, with the new quantity if one is given) instead of a duplicate.
    /// </summary>
    /// <exception cref="ArgumentException">The item fails <see cref="NewShoppingItem.Validate"/>.</exception>
    Task<ShoppingAddResult> AddAsync(NewShoppingItem item, CancellationToken cancellationToken);

    /// <summary>Checks (bought) or unchecks an item. Returns null when the id is unknown.</summary>
    Task<ShoppingItem?> SetCheckedAsync(Guid id, bool isChecked, CancellationToken cancellationToken);

    /// <summary>Returns false when the id is unknown.</summary>
    Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Removes every checked item and returns how many there were.</summary>
    Task<int> ClearCheckedAsync(CancellationToken cancellationToken);
}
