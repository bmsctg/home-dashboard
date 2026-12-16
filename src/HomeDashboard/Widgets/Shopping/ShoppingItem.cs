namespace HomeDashboard.Widgets.Shopping;

/// <summary>One thing to buy. Checked items stay on the list for a while so a mistaken tap can be undone.</summary>
public sealed record ShoppingItem(Guid Id, string Name, string? Quantity, DateTimeOffset AddedAt, DateTimeOffset? CheckedAt)
{
    public const int MaxNameLength = 100;
    public const int MaxQuantityLength = 30;

    public bool IsChecked => CheckedAt is not null;
}

/// <summary>Body of POST /api/shopping. <see cref="Quantity"/> is free text, e.g. "2", "1 kg" or "a big one".</summary>
public sealed record NewShoppingItem(string Name, string? Quantity = null)
{
    /// <summary>Field errors keyed by JSON property name; empty when the item is valid.</summary>
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (Name?.Trim() is not { Length: > 0 and <= ShoppingItem.MaxNameLength })
        {
            errors["name"] = [$"Name must be 1-{ShoppingItem.MaxNameLength} characters."];
        }

        if (Quantity?.Trim() is { Length: > ShoppingItem.MaxQuantityLength })
        {
            errors["quantity"] = [$"Quantity must be at most {ShoppingItem.MaxQuantityLength} characters."];
        }

        return errors;
    }
}

/// <summary>Result of adding: the item, and whether it is new or an existing entry for the same thing.</summary>
public sealed record ShoppingAddResult(ShoppingItem Item, bool Created);

/// <summary>Data pushed for the <c>shopping</c> tile.</summary>
public sealed record ShoppingListView(IReadOnlyList<ShoppingListEntry> Open, IReadOnlyList<ShoppingListEntry> Checked);

public sealed record ShoppingListEntry(Guid Id, string Name, string? Quantity);
