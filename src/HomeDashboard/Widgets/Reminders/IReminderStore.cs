namespace HomeDashboard.Widgets.Reminders;

/// <summary>Persistence for reminders. Swap in a Microsoft To Do or Google Tasks implementation later if wanted.</summary>
public interface IReminderStore
{
    Task<IReadOnlyList<Reminder>> ListAsync(CancellationToken cancellationToken);

    Task<Reminder> AddAsync(NewReminder reminder, CancellationToken cancellationToken);

    /// <summary>Marks a reminder done. Returns null when the id is unknown.</summary>
    Task<Reminder?> CompleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Returns false when the id is unknown.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
