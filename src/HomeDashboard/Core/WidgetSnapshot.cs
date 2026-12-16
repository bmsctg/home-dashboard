using System.Text.Json.Serialization;

namespace HomeDashboard.Core;

[JsonConverter(typeof(JsonStringEnumConverter<WidgetStatus>))]
public enum WidgetStatus
{
    /// <summary>Not fetched yet.</summary>
    Loading,

    /// <summary>Fresh data from the last refresh.</summary>
    Ok,

    /// <summary>The last refresh failed; <see cref="WidgetSnapshot.Data"/> is the last good data, if any.</summary>
    Stale,

    /// <summary>The source is not set up; <see cref="WidgetSnapshot.Message"/> says what to configure.</summary>
    NotConfigured,
}

/// <summary>The cached state of one tile, exactly as pushed to browsers.</summary>
public sealed record WidgetSnapshot(
    string Key,
    WidgetStatus Status,
    object? Data,
    DateTimeOffset? UpdatedAt,
    string? Message)
{
    public static WidgetSnapshot Loading(string key) => new(key, WidgetStatus.Loading, null, null, null);

    public static WidgetSnapshot Fresh(string key, object data, DateTimeOffset at) => new(key, WidgetStatus.Ok, data, at, null);

    public static WidgetSnapshot NotConfigured(string key, string message) => new(key, WidgetStatus.NotConfigured, null, null, message);

    /// <summary>Keeps the last good data and time, and records why the refresh failed.</summary>
    public WidgetSnapshot AsStale(string message) => this with { Status = WidgetStatus.Stale, Message = message };

    /// <summary>Typed access for consumers such as alert rules. Null unless there is data of that type.</summary>
    public T? DataAs<T>()
        where T : class => Data as T;
}
