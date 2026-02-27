using OpenClawAssistant.Agent;

namespace OpenClawAssistant.Channels;

/// <summary>
/// Parses and handles in-chat slash commands before they reach the agent.
/// Maps to OpenClaw's chat commands:
///   /status  — session status (model, tokens, cost)
///   /reset   — reset the session (/new is an alias)
///   /compact — compact session context (summary)
///   /help    — show available commands
/// </summary>
public sealed class ChatCommandHandler
{
    private readonly SessionManager _sessionManager;

    public ChatCommandHandler(SessionManager sessionManager)
    {
        _sessionManager = sessionManager;
    }

    /// <summary>
    /// Try to handle a message as a slash command.
    /// Returns the response text if handled, null if the message should pass through to the agent.
    /// </summary>
    public async Task<string?> TryHandleAsync(string sessionKey, string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith('/'))
            return null;

        var parts = trimmed.Split(' ', 2, StringSplitOptions.TrimEntries);
        var command = parts[0].ToLowerInvariant();

        return command switch
        {
            "/reset" or "/new" => await HandleResetAsync(sessionKey),
            "/status" => HandleStatus(sessionKey),
            "/compact" => await HandleCompactAsync(sessionKey),
            "/help" => HandleHelp(),
            _ => null // Unknown command — pass through to agent
        };
    }

    private async Task<string> HandleResetAsync(string sessionKey)
    {
        await _sessionManager.ResetSessionAsync(sessionKey);
        return "🔄 Session reset. Starting fresh.";
    }

    private string HandleStatus(string sessionKey)
    {
        var sessions = _sessionManager.GetActiveSessions();
        var session = sessions.FirstOrDefault(s => s.Key == sessionKey);

        if (session is null)
            return "📊 No active session.";

        var history = _sessionManager.GetMessageHistory(sessionKey);
        return $"📊 Session status:\n" +
               $"  Key: {session.Key}\n" +
               $"  Channel: {session.ChannelName ?? "unknown"}\n" +
               $"  Messages: {session.MessageCount}\n" +
               $"  History: {history.Count} messages in context\n" +
               $"  Created: {session.CreatedAt:yyyy-MM-dd HH:mm}\n" +
               $"  Last active: {session.LastActivityAt:HH:mm:ss}";
    }

    private async Task<string> HandleCompactAsync(string sessionKey)
    {
        // Compact by running a summarization instruction through the agent.
        // This tells the agent to summarize the conversation so far,
        // which the ChatReducer will then naturally trim on the next message.
        var response = await _sessionManager.ProcessMessageAsync(
            sessionKey,
            "Please provide a brief summary of our conversation so far, " +
            "including any key facts, preferences, or decisions. " +
            "This summary will be used to compact the session context.");

        return $"📦 Session compacted.\n\nSummary:\n{response}";
    }

    private static string HandleHelp()
    {
        return "🦞 Available commands:\n" +
               "  /status  — Show session status\n" +
               "  /reset   — Reset session (alias: /new)\n" +
               "  /compact — Compact session context\n" +
               "  /help    — Show this help";
    }
}
