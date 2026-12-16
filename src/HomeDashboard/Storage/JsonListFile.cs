using System.Text.Json;

namespace HomeDashboard.Storage;

/// <summary>
/// A list of records in one JSON file, shared by the small household stores (reminders, shopping list).
/// Every read and update is serialized by one lock, and writes go to a temp file that then replaces the original,
/// so a crash never leaves half a file.
/// </summary>
/// <typeparam name="T">The record type; serialized with web defaults (camelCase).</typeparam>
internal sealed class JsonListFile<T> : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _path;
    private readonly Func<T, bool> _retain;

    /// <param name="path">Full path of the file. Its folder is created if missing.</param>
    /// <param name="retain">
    /// Applied on every load; records it rejects are dropped, and disappear from the file at the next save.
    /// Use it to prune old, finished records.
    /// </param>
    public JsonListFile(string path, Func<T, bool>? retain = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _path = path;
        _retain = retain ?? (static _ => true);
    }

    public Task<IReadOnlyList<T>> ReadAsync(CancellationToken cancellationToken) =>
        WithLockAsync<IReadOnlyList<T>>(async () => await LoadAsync(cancellationToken).ConfigureAwait(false), cancellationToken);

    /// <summary>
    /// Loads the list, lets <paramref name="update"/> change it in place, and saves it when the update says it changed.
    /// </summary>
    public Task<TResult> UpdateAsync<TResult>(Func<List<T>, ListUpdate<TResult>> update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        return WithLockAsync(async () =>
        {
            var items = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var outcome = update(items);
            if (outcome.Changed)
            {
                await SaveAsync(items, cancellationToken).ConfigureAwait(false);
            }

            return outcome.Result;
        }, cancellationToken);
    }

    public void Dispose() => _gate.Dispose();

    private async Task<TResult> WithLockAsync<TResult>(Func<Task<TResult>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await action().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<List<T>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        var stream = File.OpenRead(_path);
        await using (stream.ConfigureAwait(false))
        {
            var all = await JsonSerializer.DeserializeAsync<List<T>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false) ?? [];
            return [.. all.Where(_retain)];
        }
    }

    private async Task SaveAsync(List<T> items, CancellationToken cancellationToken)
    {
        var temp = _path + ".tmp";
        var stream = File.Create(temp);
        await using (stream.ConfigureAwait(false))
        {
            await JsonSerializer.SerializeAsync(stream, items, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temp, _path, overwrite: true);
    }
}

/// <summary>What a <see cref="JsonListFile{T}.UpdateAsync{TResult}"/> callback returns: its result, and whether to save.</summary>
internal readonly record struct ListUpdate<TResult>(TResult Result, bool Changed)
{
    public static ListUpdate<TResult> Saved(TResult result) => new(result, Changed: true);

    public static ListUpdate<TResult> Unchanged(TResult result) => new(result, Changed: false);
}
