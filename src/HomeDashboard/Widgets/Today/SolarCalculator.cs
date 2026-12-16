namespace HomeDashboard.Widgets.Today;

/// <summary>
/// Sunrise and sunset with the standard sunrise equation (NOAA-style, accurate to about a minute at Swedish
/// latitudes). Returns null for polar day or night.
/// </summary>
internal static class SolarCalculator
{
    private const double JulianDayOf2000 = 2451545.0;
    private const double SunriseAltitude = -0.833; // refraction plus the sun's radius
    private static readonly DateTime JulianEpoch = new(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public static (DateTimeOffset Sunrise, DateTimeOffset Sunset)? Calculate(DateOnly date, double latitude, double longitude)
    {
        // Days since 2000-01-01 12:00 UTC, counted from the start of the date.
        var dayNumber = Math.Ceiling(ToJulian(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)) - JulianDayOf2000 + 0.0008);
        var meanSolarTime = dayNumber - (longitude / 360.0);

        var meanAnomaly = Normalize(357.5291 + (0.98560028 * meanSolarTime));
        var center = (1.9148 * Sin(meanAnomaly)) + (0.0200 * Sin(2 * meanAnomaly)) + (0.0003 * Sin(3 * meanAnomaly));
        var eclipticLongitude = Normalize(meanAnomaly + center + 180 + 102.9372);
        var transit = JulianDayOf2000 + meanSolarTime + (0.0053 * Sin(meanAnomaly)) - (0.0069 * Sin(2 * eclipticLongitude));

        var declination = Asin(Sin(eclipticLongitude) * Sin(23.4397));
        var cosHourAngle = (Sin(SunriseAltitude) - (Sin(latitude) * Sin(declination))) / (Cos(latitude) * Cos(declination));
        if (cosHourAngle is < -1 or > 1)
        {
            return null;
        }

        var hourAngle = Acos(cosHourAngle);
        return (FromJulian(transit - (hourAngle / 360.0)), FromJulian(transit + (hourAngle / 360.0)));
    }

    private static double ToJulian(DateTime utc) => JulianDayOf2000 + (utc - JulianEpoch).TotalDays;

    private static DateTimeOffset FromJulian(double julian) => new(JulianEpoch.AddDays(julian - JulianDayOf2000), TimeSpan.Zero);

    private static double Normalize(double degrees) => ((degrees % 360) + 360) % 360;

    private static double Sin(double degrees) => Math.Sin(degrees * Math.PI / 180);

    private static double Cos(double degrees) => Math.Cos(degrees * Math.PI / 180);

    private static double Asin(double value) => Math.Asin(value) * 180 / Math.PI;

    private static double Acos(double value) => Math.Acos(value) * 180 / Math.PI;
}
