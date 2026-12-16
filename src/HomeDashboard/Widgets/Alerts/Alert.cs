using System.Text.Json.Serialization;

namespace HomeDashboard.Widgets.Alerts;

[JsonConverter(typeof(JsonStringEnumConverter<AlertSeverity>))]
public enum AlertSeverity
{
    Info,
    Warning,
}

/// <summary>One banner line. <see cref="Source"/> is the widget key it came from.</summary>
public sealed record Alert(AlertSeverity Severity, string Icon, string Text, string Source);

/// <summary>Data pushed for the <c>alerts</c> banner, most severe first.</summary>
public sealed record AlertList(IReadOnlyList<Alert> Items);
