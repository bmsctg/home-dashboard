namespace HomeDashboard.Widgets.Prayer;

/// <summary>One day of the IFIS table, local wall-clock times. Shuruk (sunrise) ends the Fajr period; it is not a prayer.</summary>
internal sealed record PrayerDay(TimeOnly Fajr, TimeOnly Shuruk, TimeOnly Dhohr, TimeOnly Asr, TimeOnly Magrib, TimeOnly Isha)
{
    public IEnumerable<(string Name, TimeOnly Time, bool IsPrayer)> Entries =>
    [
        ("Fajr", Fajr, true),
        ("Shuruk", Shuruk, false),
        ("Dhohr", Dhohr, true),
        ("Asr", Asr, true),
        ("Magrib", Magrib, true),
        ("Isha", Isha, true),
    ];
}
