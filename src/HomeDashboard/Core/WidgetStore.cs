using System.Collections.Concurrent;

namespace HomeDashboard.Core;

internal sealed class WidgetStore : IWidgetStore
{
    private readonly ConcurrentDictionary<string, WidgetSnapshot> _snapshots = new(StringComparer.Ordinal);

    public IReadOnlyCollection<WidgetSnapshot> All => [.. _snapshots.Values.OrderBy(s => s.Key, StringComparer.Ordinal)];

    public WidgetSnapshot? Find(string key) => _snapshots.GetValueOrDefault(key);

    public void Put(WidgetSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshots[snapshot.Key] = snapshot;
    }
}
