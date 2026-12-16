namespace HomeDashboard.Widgets.Consumption;

/// <summary>A meter reading. Values a source cannot provide are null.</summary>
public sealed record MeterReading(double? PowerWatts, double? TotalImportKwh, double? TotalExportKwh);

/// <summary>Strategy for one kind of electricity meter (P1 reader, Tibber, grid operator, ...).</summary>
internal interface IConsumptionSource
{
    Task<MeterReading> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>Placeholder until a meter is chosen. Its message points to the README section.</summary>
internal sealed class NotConfiguredConsumptionSource : IConsumptionSource
{
    public Task<MeterReading> ReadAsync(CancellationToken cancellationToken) =>
        throw new Core.WidgetNotConfiguredException(
            "No meter connected. Set Consumption:Source (README: \"Electricity consumption\").");
}
