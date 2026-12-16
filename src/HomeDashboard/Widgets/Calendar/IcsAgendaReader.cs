using HomeDashboard.Core;
using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using IcalCalendar = Ical.Net.Calendar;

namespace HomeDashboard.Widgets.Calendar;

/// <summary>Expands an ICS document (recurrences, exceptions, time zones) into occurrences inside a window.</summary>
internal static class IcsAgendaReader
{
    // Occurrences are enumerated from this far back so events that started earlier but are still running show up.
    private static readonly TimeSpan LookBack = TimeSpan.FromDays(14);

    public static IReadOnlyList<AgendaEvent> Read(
        string ics,
        string calendarName,
        string color,
        DateTimeOffset from,
        DateTimeOffset to,
        HomeClock clock)
    {
        var calendar = IcalCalendar.Load(ics)
                       ?? throw new WidgetSourceException($"Calendar '{calendarName}' is not a valid iCal feed.");

        var searchStart = new CalDateTime((from - LookBack).UtcDateTime, CalDateTime.UtcTzId);
        var searchEnd = new CalDateTime(to.UtcDateTime, CalDateTime.UtcTzId);

        return calendar
            .GetOccurrences<CalendarEvent>(searchStart)
            .TakeWhileBefore(searchEnd)
            .Select(occurrence => ToAgendaEvent(occurrence, calendarName, color, clock))
            .OfType<AgendaEvent>()
            .Where(e => e.End > from && e.Start < to)
            .ToList();
    }

    private static AgendaEvent? ToAgendaEvent(Occurrence occurrence, string calendarName, string color, HomeClock clock)
    {
        if (occurrence.Source is not CalendarEvent source)
        {
            return null;
        }

        var period = occurrence.Period;
        var startTime = period.StartTime;
        var endTime = period.EffectiveEndTime ?? startTime;
        var allDay = !startTime.HasTime;

        // Floating all-day dates mean "that date at home", not UTC midnight.
        var start = allDay ? clock.StartOfDay(startTime.Date) : new DateTimeOffset(startTime.AsUtc, TimeSpan.Zero);
        var end = allDay
            ? clock.StartOfDay(endTime.HasTime || endTime.Date > startTime.Date ? endTime.Date : startTime.Date.AddDays(1))
            : new DateTimeOffset(endTime.AsUtc, TimeSpan.Zero);

        return new AgendaEvent(
            string.IsNullOrWhiteSpace(source.Summary) ? "(no title)" : source.Summary.Trim(),
            clock.ToLocal(start),
            clock.ToLocal(end),
            allDay,
            string.IsNullOrWhiteSpace(source.Location) ? null : source.Location.Trim(),
            calendarName,
            color);
    }
}
