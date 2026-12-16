using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Reminders;

/// <summary>Open reminders, overdue first, then by due date. The API triggers a refresh after each change.</summary>
internal sealed class RemindersProvider(IReminderStore store, HomeClock clock) : IWidgetProvider
{
    public const string WidgetKey = "reminders";

    public string Key => WidgetKey;

    // Changes trigger an immediate refresh; the interval only rolls "due today" over at midnight.
    public TimeSpan RefreshInterval => TimeSpan.FromMinutes(5);

    public async Task<object> FetchAsync(CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var open = (await store.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => !r.IsDone)
            .OrderBy(r => r.Due ?? DateOnly.MaxValue)
            .ThenBy(r => r.CreatedAt)
            .Select(r => new ReminderItem(r.Id, r.Text, r.Due, Overdue: r.Due < today, DueToday: r.Due == today))
            .ToList();

        return new ReminderList(open);
    }
}
