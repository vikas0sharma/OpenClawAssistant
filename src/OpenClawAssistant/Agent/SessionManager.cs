using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using OpenClawAssistant.Core.Messaging;
using OpenClawAssistant.Core.Storage;

namespace OpenClawAssistant.Agent;

/// <summary>
/// Manages per-user and per-channel agent sessions with durable persistence.
/// Maps to OpenClaw's session model:
///   - "main" session for direct chats
///   - isolated sessions per group/channel
///   - session lifecycle (create, compact, reset)
///   - routing info for proactive messages
///   - persistent metadata — routing survives restarts
///   - message history access via InMemoryChatHistoryProvider
///   - automatic history pruning via MessageCountingChatReducer
/// </summary>
public sealed class SessionManager(AgentBuilder builder, ISessionStore store, ILogger<SessionManager> logger)
{
    private  AIAgent? _agent = null;
    private readonly ISessionStore _store = store;
    private readonly ConcurrentDictionary<string, SessionEntry> _sessions = new();
    private readonly ConcurrentDictionary<string, SessionRoutingInfo> _routing = new();
    private readonly ILogger<SessionManager> _logger = logger;

    public async Task InitAsync()
    {
        _logger.LogInformation("Initializing SessionManager and restoring sessions from storage...");
        _agent = await builder.BuildAgentAsync(default);
        await RestoreSessionsAsync();
    }

    /// <summary>
    /// Load previously persisted session metadata from the store.
    /// Called once at startup to restore routing info after a restart.
    /// Chat history is managed by the ChatHistoryProvider within each session.
    /// Maps to OpenClaw's session restoration on gateway boot.
    /// </summary>
    public async Task RestoreSessionsAsync()
    {
        var keys = await _store.ListKeysAsync();
        var restored = 0;

        foreach (var key in keys)
        {
            try
            {
                var stored = await _store.LoadAsync(key);
                if (stored is null) continue;

                // Create a fresh AgentSession — the ChatHistoryProvider will handle
                // in-memory history. We restore our metadata (routing, counts, timestamps).
                var session = await _agent.CreateSessionAsync();
                var entry = new SessionEntry(session)
                {
                    MessageCount = stored.MessageCount,
                    CreatedAt = stored.CreatedAt,
                    LastActivityAt = stored.LastActivityAt
                };

                _sessions[key] = entry;
                restored++;

                // Restore routing info independently of session lifecycle.
                if (stored.ChannelName is not null && stored.RecipientId is not null)
                {
                    _routing[key] = new SessionRoutingInfo
                    {
                        ChannelName = stored.ChannelName,
                        RecipientId = stored.RecipientId
                    };
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to restore session '{SessionKey}'", key);
            }
        }

        if (restored > 0)
            _logger.LogInformation("Restored {Count} session(s) metadata from storage", restored);
    }

    /// <summary>
    /// Process a message within the given session context.
    /// Creates a new session if one doesn't exist, persists metadata after completion.
    /// </summary>
    public async Task<string> ProcessMessageAsync(string sessionKey, string message)
    {
        var entry = await GetOrCreateSessionAsync(sessionKey);

        _logger.LogDebug("Processing message in session '{SessionKey}'", sessionKey);
        entry.MessageCount++;
        entry.LastActivityAt = DateTimeOffset.UtcNow;

        var response = await _agent.RunAsync(message, entry.Session);
        var result = response?.ToString() ?? string.Empty;

        await PersistMetadataAsync(sessionKey, entry);
        return result;
    }

    /// <summary>
    /// Process a message with streaming response.
    /// Maps to OpenClaw's streaming/chunking for real-time token delivery.
    /// Persists metadata after the stream completes.
    /// </summary>
    public async IAsyncEnumerable<string> ProcessMessageStreamingAsync(
        string sessionKey,
        string message,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var entry = await GetOrCreateSessionAsync(sessionKey);

        _logger.LogDebug("Processing streaming message in session '{SessionKey}'", sessionKey);
        entry.MessageCount++;
        entry.LastActivityAt = DateTimeOffset.UtcNow;

        await foreach (var update in _agent.RunStreamingAsync(message, entry.Session, cancellationToken: cancellationToken))
        {
            if (update.Text is { Length: > 0 } text)
                yield return text;
        }

        await PersistMetadataAsync(sessionKey, entry);
    }

    /// <summary>
    /// Get the message history for a session.
    /// Reads from the InMemoryChatHistoryProvider attached to the agent.
    /// Maps to OpenClaw's sessions_history tool.
    /// </summary>
    public IReadOnlyList<ChatMessageSnapshot> GetMessageHistory(string sessionKey, int? lastN = null)
    {
        if (!_sessions.TryGetValue(sessionKey, out var entry))
            return [];

        try
        {
            var provider = _agent.GetService<InMemoryChatHistoryProvider>();
            var messages = provider?.GetMessages(entry.Session);

            if (messages is null or { Count: 0 })
                return [];

            var snapshots = messages
                .Select(m => new ChatMessageSnapshot
                {
                    Role = m.Role.Value,
                    Text = string.Join("", m.Contents.OfType<TextContent>().Select(c => c.Text)),
                })
                .ToList();

            if (lastN.HasValue && lastN.Value < snapshots.Count)
                return snapshots.Skip(snapshots.Count - lastN.Value).ToList();

            return snapshots;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read history for session '{SessionKey}'", sessionKey);
            return [];
        }
    }

    /// <summary>
    /// Store routing info for a session key so proactive messages can find
    /// the correct channel and recipient. Stored independently of session
    /// lifecycle — works before the session exists and survives resets.
    /// </summary>
    public void SetRoutingInfo(string sessionKey, string channelName, string recipientId)
    {
        _routing[sessionKey] = new SessionRoutingInfo
        {
            ChannelName = channelName,
            RecipientId = recipientId
        };
    }

    /// <summary>
    /// Get routing info for a session key (used by proactive message sender).
    /// </summary>
    public SessionRoutingInfo? GetRoutingInfo(string sessionKey)
    {
        return _routing.TryGetValue(sessionKey, out var info) ? info : null;
    }

    /// <summary>
    /// Reset a session — deletes from memory and storage.
    /// Maps to OpenClaw's /reset command.
    /// </summary>
    public async Task ResetSessionAsync(string sessionKey)
    {
        if (_sessions.TryRemove(sessionKey, out _))
        {
            await _store.DeleteAsync(sessionKey);
            _logger.LogInformation("Session '{SessionKey}' reset and deleted from storage", sessionKey);
        }
    }

    /// <summary>
    /// Get metadata for all active sessions.
    /// Maps to OpenClaw's sessions_list tool.
    /// </summary>
    public IReadOnlyList<SessionInfo> GetActiveSessions()
    {
        return _sessions.Select(kvp =>
        {
            var routing = GetRoutingInfo(kvp.Key);
            return new SessionInfo
            {
                Key = kvp.Key,
                MessageCount = kvp.Value.MessageCount,
                CreatedAt = kvp.Value.CreatedAt,
                LastActivityAt = kvp.Value.LastActivityAt,
                ChannelName = routing?.ChannelName
            };
        }).ToList();
    }

    private async Task<SessionEntry> GetOrCreateSessionAsync(string sessionKey)
    {
        if (_sessions.TryGetValue(sessionKey, out var existing))
            return existing;

        var session = await _agent.CreateSessionAsync();
        var entry = new SessionEntry(session);
        _sessions[sessionKey] = entry;

        _logger.LogInformation("Created new session '{SessionKey}'", sessionKey);
        return entry;
    }

    private async Task PersistMetadataAsync(string sessionKey, SessionEntry entry)
    {
        try
        {
            var routing = GetRoutingInfo(sessionKey);
            await _store.SaveAsync(sessionKey, new StoredSession
            {
                SessionKey = sessionKey,
                ChannelName = routing?.ChannelName,
                RecipientId = routing?.RecipientId,
                MessageCount = entry.MessageCount,
                CreatedAt = entry.CreatedAt,
                LastActivityAt = entry.LastActivityAt
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist session metadata for '{SessionKey}'", sessionKey);
        }
    }

    private sealed class SessionEntry
    {
        public AgentSession Session { get; }
        public int MessageCount { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset LastActivityAt { get; set; } = DateTimeOffset.UtcNow;

        public SessionEntry(AgentSession session) => Session = session;
    }
}

/// <summary>
/// Metadata for a session visible to tools and the control plane.
/// </summary>
public sealed class SessionInfo
{
    public required string Key { get; init; }
    public int MessageCount { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset LastActivityAt { get; init; }
    public string? ChannelName { get; init; }
}

/// <summary>
/// A snapshot of a single message in the chat history.
/// </summary>
public sealed record ChatMessageSnapshot
{
    public required string Role { get; init; }
    public required string Text { get; init; }
}

/// <summary>
/// Routing info needed to send a proactive message back to a session's channel.
/// </summary>
public sealed record SessionRoutingInfo
{
    public required string ChannelName { get; init; }
    public required string RecipientId { get; init; }
}
