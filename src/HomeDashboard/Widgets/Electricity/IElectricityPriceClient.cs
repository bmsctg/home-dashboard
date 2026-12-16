namespace HomeDashboard.Widgets.Electricity;

internal interface IElectricityPriceClient
{
    /// <summary>Spot prices for one day, or null when not published yet (tomorrow's arrive after about 13:00).</summary>
    Task<IReadOnlyList<PricePoint>?> GetDayAsync(DateOnly date, string area, CancellationToken cancellationToken);
}
