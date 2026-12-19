namespace HomeDashboard.Widgets.Weather;

/// <summary>One forecast step parsed from SMHI. Null means the value was missing (SMHI sends 9999).</summary>
internal sealed record SmhiForecastStep(
    DateTimeOffset Time,
    double? Temperature,
    double? WindSpeed,
    double? WindGust,
    double? PrecipitationMean,
    double? RelativeHumidity,
    int? Symbol);
