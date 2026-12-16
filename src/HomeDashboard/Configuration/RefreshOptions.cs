using System.ComponentModel.DataAnnotations;

namespace HomeDashboard.Configuration;

public sealed class RefreshOptions
{
    public const string SectionName = "Refresh";

    /// <summary>Upper bound for one provider fetch, retries included.</summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:05:00")]
    public TimeSpan FetchTimeout { get; set; } = TimeSpan.FromSeconds(45);
}
