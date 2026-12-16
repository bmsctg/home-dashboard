namespace HomeDashboard.Core;

/// <summary>The widget's source has no (or incomplete) configuration. The message says what to set.</summary>
public sealed class WidgetNotConfiguredException : Exception
{
    public WidgetNotConfiguredException()
    {
    }

    public WidgetNotConfiguredException(string message)
        : base(message)
    {
    }

    public WidgetNotConfiguredException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>An expected failure of an upstream source (bad response, unknown stop). The message is shown on the tile.</summary>
public sealed class WidgetSourceException : Exception
{
    public WidgetSourceException()
    {
    }

    public WidgetSourceException(string message)
        : base(message)
    {
    }

    public WidgetSourceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
