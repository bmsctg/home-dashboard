namespace HomeDashboard.Widgets.Calendar;

/// <summary>Data pushed for the <c>calendar</c> tile.</summary>
public sealed record CalendarAgenda(IReadOnlyList<AgendaEvent> Events, IReadOnlyList<string> FailedFeeds);

/// <summary>
/// One occurrence. All-day events carry dates at local midnight and <see cref="AllDay"/> = true; their
/// <see cref="End"/> is exclusive, as in iCalendar.
/// </summary>
public sealed record AgendaEvent(
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    bool AllDay,
    string? Location,
    string Calendar,
    string Color);
