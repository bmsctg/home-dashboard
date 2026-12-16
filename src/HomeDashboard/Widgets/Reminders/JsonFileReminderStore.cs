using System.Text.Json;
using HomeDashboard.Configuration;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Reminders;

/// <summary>
/// Reminders in one JSON file. Writes go to a temp file that then replaces the original, so a crash never leaves
/// half a file. Completed reminders are pruned after <see cref="KeepCompletedFor"/>.
/// </summary>
internal sealed class JsonFileReminderStore : IReminderStore, IDisposable
{
    private static readonly TimeSpan KeepCompletedFor = TimeSpan.FromDays(7);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _path;
    private readonly TimeProvider _time;

    public JsonFileReminderStore(IOptions<StorageOptions> options, IHostEnvironment environment, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        var directory = Path.GetFullPath(options.Value.DataDirectory, environment.ContentRootPath);
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "reminders.json");
        _time = time;
    }

    public Task<IReadOnlyList<Reminder>> ListAsync(CancellationToken cancellationToken) =>
        WithLockAsync<IReadOnlyList<Reminder>>(async () => await LoadAsync(cancellationToken).ConfigureAwait(false), cancellationToken);

    public Task<Reminder> AddAsync(NewReminder reminder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reminder);
        var text = reminder.Text?.Trim() ?? string.Empty;
        if (text.Length is 0 or > Reminder.MaxTextLength)
        {
            throw new ArgumentException($"Reminder text must be 1-{Reminder.MaxTextLength} characters.", nameof(reminder));
        }

        return WithLockAsync(async () =>
        {
            var all = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var created = new Reminder(Guid.NewGuid(), text, reminder.Due, _time.GetUtcNow(), null);
            await SaveAsync([.. all, created], cancellationToken).ConfigureAwait(false);
            return created;
        }, cancellationToken);
    }

    public Task<Reminder?> CompleteAsync(Guid id, CancellationToken cancellationToken) =>
        WithLockAsync(async () =>
        {
            var all = await LoadAsync(cancellationToken).ConfigureAwait(false);
            var index = all.FindIndex(r => r.Id == id);
            if (index < 0)
            {
                return null;
            }

            var done = all[index] with { CompletedAt = all[index].CompletedAt ?? _time.GetUtcNow() };
            all[index] = done;
            await SaveAsync(all, cancellationToken).ConfigureAwait(false);
            return done;
        }, cancellationToken);

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        WithLockAsync(async () =>
        {
            var all = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (all.RemoveAll(r => r.Id == id) == 0)
            {
                return false;
            }

            await SaveAsync(all, cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public void Dispose() => _gate.Dispose();

    private async Task<T> WithLockAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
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

    private async Task<List<Reminder>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        var stream = File.OpenRead(_path);
        await using (stream.ConfigureAwait(false))
        {
            var all = await JsonSerializer.DeserializeAsync<List<Reminder>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false) ?? [];
            var cutoff = _time.GetUtcNow() - KeepCompletedFor;
            return all.Where(r => r.CompletedAt is null || r.CompletedAt > cutoff).ToList();
        }
    }

    private async Task SaveAsync(List<Reminder> reminders, CancellationToken cancellationToken)
    {
        var temp = _path + ".tmp";
        var stream = File.Create(temp);
        await using (stream.ConfigureAwait(false))
        {
            await JsonSerializer.SerializeAsync(stream, reminders, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temp, _path, overwrite: true);
    }
}
