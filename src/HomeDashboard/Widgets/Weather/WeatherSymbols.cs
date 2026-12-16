namespace HomeDashboard.Widgets.Weather;

/// <summary>SMHI weather symbol codes 1-27 (unchanged from Wsymb2 in SNOW1gv1).</summary>
public static class WeatherSymbols
{
    private static readonly (string Text, string Icon)[] Table =
    [
        ("Clear sky", "☀️"),
        ("Nearly clear sky", "🌤️"),
        ("Variable cloudiness", "⛅"),
        ("Halfclear sky", "⛅"),
        ("Cloudy sky", "🌥️"),
        ("Overcast", "☁️"),
        ("Fog", "🌫️"),
        ("Light rain showers", "🌦️"),
        ("Moderate rain showers", "🌦️"),
        ("Heavy rain showers", "🌧️"),
        ("Thunderstorm", "⛈️"),
        ("Light sleet showers", "🌨️"),
        ("Moderate sleet showers", "🌨️"),
        ("Heavy sleet showers", "🌨️"),
        ("Light snow showers", "🌨️"),
        ("Moderate snow showers", "🌨️"),
        ("Heavy snow showers", "❄️"),
        ("Light rain", "🌧️"),
        ("Moderate rain", "🌧️"),
        ("Heavy rain", "🌧️"),
        ("Thunder", "🌩️"),
        ("Light sleet", "🌨️"),
        ("Moderate sleet", "🌨️"),
        ("Heavy sleet", "🌨️"),
        ("Light snowfall", "🌨️"),
        ("Moderate snowfall", "❄️"),
        ("Heavy snowfall", "❄️"),
    ];

    public static string Describe(int? code) => Lookup(code).Text;

    public static string Icon(int? code) => Lookup(code).Icon;

    /// <summary>Heavy precipitation or thunder, worth an alert banner.</summary>
    public static bool IsSevere(int? code) => code is 10 or 11 or 14 or 17 or 20 or 21 or 24 or 27;

    private static (string Text, string Icon) Lookup(int? code) =>
        code is >= 1 and <= 27 ? Table[code.Value - 1] : ("Unknown", "❔");
}
