using System.Globalization;

namespace HomeDashboard.Widgets.Alerts;

internal static class AlertText
{
    public static string Time(DateTimeOffset localTime) => localTime.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Price(decimal sekPerKwh) => sekPerKwh.ToString("0.00", CultureInfo.InvariantCulture) + " kr/kWh";
}
