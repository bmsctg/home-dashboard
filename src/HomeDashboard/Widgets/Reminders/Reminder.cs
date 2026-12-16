namespace HomeDashboard.Widgets.Reminders;

/// <summary>A to-do on the dashboard. <see cref="Due"/> is a local date; time of day is not tracked on purpose.</summary>
public sealed record Reminder(Guid Id, string Text, DateOnly? Due, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt)
{
    public const int MaxTextLength = 200;

    public bool IsDone => CompletedAt is not null;
}

/// <summary>Body of POST /api/reminders.</summary>
public sealed record NewReminder(string Text, DateOnly? Due);

/// <summary>Data pushed for the <c>reminders</c> tile.</summary>
public sealed record ReminderList(IReadOnlyList<ReminderItem> Open);

public sealed record ReminderItem(Guid Id, string Text, DateOnly? Due, bool Overdue, bool DueToday);
