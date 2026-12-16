namespace HomeDashboard.Core;

/// <summary>Pushes a changed snapshot to connected browsers.</summary>
public interface IWidgetPublisher
{
    Task PublishAsync(WidgetSnapshot snapshot, CancellationToken cancellationToken);
}
