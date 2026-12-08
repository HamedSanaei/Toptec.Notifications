namespace Toptec.Notifications.Domain.Abstractions;

/// <summary>
/// Represents immutable plain-text notification content.
/// </summary>
/// <remarks>
/// Whitespace-only text is rejected; nonblank text is preserved verbatim. Channel-specific length and formatting limits are evaluated by the provider.
/// </remarks>
/// <example>
/// <code>
/// var content = new TextContent("Payment received.");
/// </code>
/// </example>
public sealed record TextContent : NotificationContent
{
    /// <summary>
    /// Gets the exact text supplied by the caller, including leading and trailing whitespace.
    /// </summary>
    public string Text { get; }

    /// <summary>
    /// Creates a plain-text payload without altering its contents.
    /// </summary>
    /// <remarks>
    /// The domain does not impose a Telegram-specific length limit.
    /// </remarks>
    /// <param name="text">Nonblank text to deliver.</param>
    /// <exception cref="ArgumentException">Text is empty or consists only of whitespace.</exception>
    /// <exception cref="ArgumentNullException">Text is null.</exception>
    public TextContent(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        Text = text;
    }
}
