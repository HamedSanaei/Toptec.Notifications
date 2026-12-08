namespace Toptec.Notifications.Domain.Abstractions;

/// <summary>
/// Defines the base contract for channel-independent, versioned notification content.
/// </summary>
/// <remarks>
/// Only TextContent is supported by payload version 1. Adding a content type requires coordinated serializer and sender changes.
/// </remarks>
public abstract record NotificationContent;
