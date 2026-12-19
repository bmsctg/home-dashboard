namespace HomeDashboard.Widgets.Weather;

/// <summary>Data pushed for the <c>weather</c> tile.</summary>
public sealed record WeatherReport(
    WeatherNow Now,
    IReadOnlyList<WeatherHour> Hourly,
    IReadOnlyList<WeatherDay> Daily);

/// <param name="FeelsLike">Wind chill or heat index; the air temperature when neither applies.</param>
public sealed record WeatherNow(double? Temperature, double? FeelsLike, double? WindSpeed, double? WindGust, int? Symbol, string Description, string Icon);

public sealed record WeatherHour(DateTimeOffset Time, double? Temperature, double? FeelsLike, double? Precipitation, int? Symbol, string Icon);

public sealed record WeatherDay(DateOnly Date, double? Min, double? Max, double Precipitation, int? Symbol, string Icon);
