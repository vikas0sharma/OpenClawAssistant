using System.ComponentModel;
using Microsoft.Extensions.AI;
using OpenClawAssistant.Core.Messaging;

namespace OpenClawAssistant.Agent.Tools;

/// <summary>
/// Session tools for agent-to-agent coordination and history access.
/// Maps to OpenClaw's sessions_list, sessions_history, sessions_send tools.
/// </summary>
public sealed class SessionTools(SessionManager _sessionManager, ProactiveMessageQueue _messageQueue) : ITools
{

    [Description("List all active agent sessions with their metadata (channel, session key, message count, last activity).")]
    public string ListSessions()
    {
        if (_sessionManager is null) return "Session manager not initialized.";

        var sessions = _sessionManager.GetActiveSessions();
        if (sessions.Count == 0)
            return "No active sessions.";

        return string.Join("\n", sessions.Select(s =>
            $"- {s.Key} | channel: {s.ChannelName ?? "unknown"} | messages: {s.MessageCount} | " +
            $"last active: {s.LastActivityAt:HH:mm:ss} | created: {s.CreatedAt:yyyy-MM-dd HH:mm}"));
    }

    [Description("Get the recent message history for a session. Returns the last N messages (default 20). Each message shows role (user/assistant) and text.")]
    public string GetSessionHistory(
        [Description("The session key to get history for")] string sessionKey,
        [Description("Number of recent messages to return (default 20)")] int count = 20)
    {
        if (_sessionManager is null) return "Session manager not initialized.";

        var messages = _sessionManager.GetMessageHistory(sessionKey, count);
        if (messages.Count == 0)
            return $"No message history for session '{sessionKey}'.";

        return string.Join("\n", messages.Select(m =>
            $"[{m.Role}] {Truncate(m.Text, 200)}"));
    }

    [Description("Send a message to another active session. The message will be delivered through the session's channel. Use sessions_list first to discover available sessions.")]
    public async Task<string> SendToSession(
        [Description("The session key to send the message to")] string sessionKey,
        [Description("The message text to send")] string message)
    {
        if (_sessionManager is null) return "Session manager not initialized.";

        var routing = _sessionManager.GetRoutingInfo(sessionKey);
        if (routing is null)
            return $"Error: session '{sessionKey}' not found or has no routing info.";

        await _messageQueue.EnqueueAsync(new ProactiveMessage
        {
            SessionKey = sessionKey,
            Content = message,
            RunThroughAgent = false
        });

        return $"Message sent to session '{sessionKey}' via {routing.ChannelName}.";
    }

    private static string Truncate(string text, int maxLength) =>
        text.Length > maxLength ? text[..maxLength] + "…" : text;

    Task<IEnumerable<AITool>> ITools.GetToolsAsync(CancellationToken token)
    {
        return Task.FromResult<IEnumerable<AITool>>(
        [
            AIFunctionFactory.Create(this.ListSessions),
            AIFunctionFactory.Create(this.GetSessionHistory),
            AIFunctionFactory.Create(this.SendToSession)
        ]);
    }
}
