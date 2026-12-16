using System.Collections.Concurrent;
using System.Threading.Channels;

namespace HomeDashboard.Core;

/// <summary>Asks for an immediate refresh of one widget, e.g. after a reminder is added.</summary>
public interface IWidgetRefreshTrigger
{
    void Request(string key);
}

/// <summary>One bounded signal channel per widget key; repeated requests collapse into one refresh.</summary>
internal sealed class WidgetRefreshTrigger : IWidgetRefreshTrigger
{
    private readonly ConcurrentDictionary<string, Channel<bool>> _channels = new(StringComparer.Ordinal);

    public void Request(string key) => ChannelFor(key).Writer.TryWrite(true);

    public ChannelReader<bool> Signals(string key) => ChannelFor(key).Reader;

    private Channel<bool> ChannelFor(string key) =>
        _channels.GetOrAdd(key, static _ => Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        }));
}
