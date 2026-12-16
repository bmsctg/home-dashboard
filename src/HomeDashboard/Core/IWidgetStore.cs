namespace HomeDashboard.Core;

/// <summary>Latest snapshot per widget. Read by the hub, the REST API and alert rules.</summary>
public interface IWidgetStore
{
    IReadOnlyCollection<WidgetSnapshot> All { get; }

    WidgetSnapshot? Find(string key);

    void Put(WidgetSnapshot snapshot);
}
