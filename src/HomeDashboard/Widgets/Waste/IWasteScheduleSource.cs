namespace HomeDashboard.Widgets.Waste;

/// <summary>One upcoming collection of one waste type. <see cref="Icon"/> is null when the source has no opinion.</summary>
internal sealed record WasteCollection(string Type, DateOnly Date, string? Icon = null);

/// <summary>Strategy for where collection days come from (a waste company's API, or manual schedules).</summary>
internal interface IWasteScheduleSource
{
    /// <summary>Collections on or after <paramref name="today"/>, in any order.</summary>
    Task<IReadOnlyList<WasteCollection>> GetCollectionsAsync(DateOnly today, CancellationToken cancellationToken);
}
