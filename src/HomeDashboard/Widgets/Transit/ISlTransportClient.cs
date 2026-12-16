namespace HomeDashboard.Widgets.Transit;

internal interface ISlTransportClient
{
    Task<IReadOnlyList<SlSite>> GetSitesAsync(CancellationToken cancellationToken);

    Task<SlDeparturesResponse> GetDeparturesAsync(int siteId, int forecastMinutes, CancellationToken cancellationToken);
}
