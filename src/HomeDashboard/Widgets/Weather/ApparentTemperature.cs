namespace HomeDashboard.Widgets.Weather;

/// <summary>
/// "Feels like" temperature. SMHI's forecast has no such value, so it is worked out from temperature, wind and humidity:
/// wind chill in the cold (the JAG/TI formula SMHI uses for "vindavkylning") and the heat index when hot and humid.
/// </summary>
internal static class ApparentTemperature
{
    /// <summary>Returns null when the temperature is missing; otherwise the air temperature when neither effect applies.</summary>
    /// <param name="temperature">Air temperature in °C.</param>
    /// <param name="windSpeed">Mean wind speed in m/s at 10 m, as SMHI reports it.</param>
    /// <param name="relativeHumidity">Relative humidity in percent.</param>
    public static double? FeelsLike(double? temperature, double? windSpeed, double? relativeHumidity)
    {
        if (temperature is not { } t)
        {
            return null;
        }

        var kmh = (windSpeed ?? 0) * 3.6;
        if (t <= 10 && kmh > 4.8)
        {
            var v = Math.Pow(kmh, 0.16);
            return Math.Min(t, 13.12 + 0.6215 * t - 11.37 * v + 0.3965 * t * v);
        }

        if (t >= 27 && relativeHumidity is { } rh and >= 40)
        {
            var f = t * 9 / 5 + 32;
            var hi = -42.379 + 2.04901523 * f + 10.14333127 * rh - 0.22475541 * f * rh - 6.83783e-3 * f * f
                     - 5.481717e-2 * rh * rh + 1.22874e-3 * f * f * rh + 8.5282e-4 * f * rh * rh - 1.99e-6 * f * f * rh * rh;
            return Math.Max(t, (hi - 32) * 5 / 9);
        }

        return t;
    }
}
