namespace OpenClawAssistant.Core.Messaging;

/// <summary>
/// Ambient context that flows through the message processing pipeline.
/// Carries the current session key so tools (like CronTools) can capture
/// which session originated a request.
/// Maps to OpenClaw's implicit session context available to all tools.
/// </summary>
public static class SessionContext
{
    private static readonly AsyncLocal<SessionContextData?> _current = new();

    /// <summary>The current session context, or null if not inside a message pipeline.</summary>
    public static SessionContextData? Current
    {
        get => _current.Value;
        set => _current.Value = value;
    }
}

/// <summary>
/// Data that flows through the ambient session context.
/// </summary>
public sealed record SessionContextData
{
    /// <summary>Session key (e.g., "webchat:dm:abc123").</summary>
    public required string SessionKey { get; init; }

    /// <summary>Channel that originated the message (e.g., "webchat", "telegram").</summary>
    public required string ChannelName { get; init; }

    /// <summary>Recipient ID to send responses back to (connection ID, chat ID, etc.).</summary>
    public required string RecipientId { get; init; }
}
