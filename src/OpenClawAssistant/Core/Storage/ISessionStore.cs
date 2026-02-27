namespace OpenClawAssistant.Core.Storage;

/// <summary>
/// Persistent storage for agent session metadata.
/// Maps to OpenClaw's file-based session storage under ~/.openclaw/workspace/.
/// Stores routing info, message counts, and timestamps so sessions
/// can be tracked across restarts.
/// </summary>
public interface ISessionStore
{
    /// <summary>Save a session's metadata to durable storage.</summary>
    Task SaveAsync(string sessionKey, StoredSession data);

    /// <summary>Load a previously saved session. Returns null if not found.</summary>
    Task<StoredSession?> LoadAsync(string sessionKey);

    /// <summary>Delete a session from storage (maps to /reset).</summary>
    Task DeleteAsync(string sessionKey);

    /// <summary>List all stored session keys.</summary>
    Task<IReadOnlyList<string>> ListKeysAsync();
}

/// <summary>
/// The persisted metadata for a session — routing info, counts, and timestamps.
/// Chat history is managed by the ChatHistoryProvider within the AgentSession.
/// </summary>
public sealed class StoredSession
{
    /// <summary>Session key (e.g., "webchat:dm:abc123").</summary>
    public required string SessionKey { get; init; }

    /// <summary>Channel that owns this session (e.g., "webchat", "telegram").</summary>
    public string? ChannelName { get; set; }

    /// <summary>Recipient ID for routing proactive messages back.</summary>
    public string? RecipientId { get; set; }

    /// <summary>Total messages processed in this session.</summary>
    public int MessageCount { get; set; }

    /// <summary>When the session was first created.</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>When the session was last active (last message sent/received).</summary>
    public DateTimeOffset LastActivityAt { get; set; } = DateTimeOffset.UtcNow;
}
