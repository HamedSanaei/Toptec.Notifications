namespace Toptec.Notifications.Domain.Abstractions;

/// <summary>
/// Plain-text notification content.
/// </summary>
public sealed record TextContent : NotificationContent
{
    public string Text { get; }

    public TextContent(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        Text = text;
    }
}
