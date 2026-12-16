using HomeDashboard.Configuration;
using HomeDashboard.Storage;
using Microsoft.Extensions.Options;

namespace HomeDashboard.Widgets.Reminders;

/// <summary>Reminders in <c>reminders.json</c>. Completed reminders are pruned after <see cref="KeepCompletedFor"/>.</summary>
internal sealed class JsonFileReminderStore : IReminderStore, IDisposable
{
    private static readonly TimeSpan KeepCompletedFor = TimeSpan.FromDays(7);

    private readonly JsonListFile<Reminder> _file;
    private readonly TimeProvider _time;

    public JsonFileReminderStore(IOptions<StorageOptions> options, IHostEnvironment environment, TimeProvider time)
    {
        _time = time;
        _file = new JsonListFile<Reminder>(
            DataDirectory.FilePath(options, environment, "reminders.json"),
            retain: r => r.CompletedAt is null || r.CompletedAt > _time.GetUtcNow() - KeepCompletedFor);
    }

    public Task<IReadOnlyList<Reminder>> ListAsync(CancellationToken cancellationToken) => _file.ReadAsync(cancellationToken);

    public Task<Reminder> AddAsync(NewReminder reminder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reminder);
        var text = reminder.Text?.Trim() ?? string.Empty;
        if (text.Length is 0 or > Reminder.MaxTextLength)
        {
            throw new ArgumentException($"Reminder text must be 1-{Reminder.MaxTextLength} characters.", nameof(reminder));
        }

        return _file.UpdateAsync(all =>
        {
            var created = new Reminder(Guid.NewGuid(), text, reminder.Due, _time.GetUtcNow(), null);
            all.Add(created);
            return ListUpdate<Reminder>.Saved(created);
        }, cancellationToken);
    }

    public Task<Reminder?> CompleteAsync(Guid id, CancellationToken cancellationToken) =>
        _file.UpdateAsync(all =>
        {
            var index = all.FindIndex(r => r.Id == id);
            if (index < 0)
            {
                return ListUpdate<Reminder?>.Unchanged(null);
            }

            all[index] = all[index] with { CompletedAt = all[index].CompletedAt ?? _time.GetUtcNow() };
            return ListUpdate<Reminder?>.Saved(all[index]);
        }, cancellationToken);

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        _file.UpdateAsync(all => all.RemoveAll(r => r.Id == id) > 0
            ? ListUpdate<bool>.Saved(true)
            : ListUpdate<bool>.Unchanged(false), cancellationToken);

    public void Dispose() => _file.Dispose();
}
