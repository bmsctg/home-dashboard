using HomeDashboard.Configuration;
using HomeDashboard.Core;

namespace HomeDashboard.Widgets.Transit;

/// <summary>
/// Turns configured stop names into SL site ids. The site list is large and rarely changes, so it is fetched
/// once and resolved ids are cached for the life of the process.
/// </summary>
internal sealed class SlSiteResolver(ISlTransportClient client) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<SlSite>? _sites;

    public async Task<int> ResolveAsync(TransitStopOptions stop, CancellationToken cancellationToken)
    {
        if (stop.SiteId is { } configured)
        {
            return configured;
        }

        var sites = await GetSitesAsync(cancellationToken).ConfigureAwait(false);
        var wanted = Normalize(stop.Name);
        var match = sites.FirstOrDefault(site => Normalize(site.Name) == wanted);
        if (match is not null)
        {
            return match.Id;
        }

        var suggestions = sites
            .Where(site => site.Name is not null && Normalize(site.Name).Contains(FirstWord(wanted), StringComparison.Ordinal))
            .Take(6)
            .Select(site => $"{site.Name} ({site.Id})")
            .ToList();

        throw new WidgetSourceException(suggestions.Count == 0
            ? $"No SL stop named '{stop.Name}'."
            : $"No SL stop named '{stop.Name}'. Similar: {string.Join(", ", suggestions)}. Set Transit:Stops Name or SiteId.");
    }

    private async Task<IReadOnlyList<SlSite>> GetSitesAsync(CancellationToken cancellationToken)
    {
        if (_sites is not null)
        {
            return _sites;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return _sites ??= await client.GetSitesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private static string Normalize(string? name) => (name ?? string.Empty).Trim().ToUpperInvariant();

    private static string FirstWord(string name) => name.Split(' ', 2)[0];
}
