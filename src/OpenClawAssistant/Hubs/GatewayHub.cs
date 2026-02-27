using Microsoft.AspNetCore.SignalR;
using OpenClawAssistant.Agent;

namespace OpenClawAssistant.Hubs;

/// <summary>
/// Gateway control plane hub.
/// Maps to OpenClaw's Gateway WebSocket control plane that handles
/// sessions, presence, config, and events for CLI and companion apps.
/// </summary>
public sealed class GatewayHub : Hub
{
    private readonly SessionManager _sessionManager;
    private readonly ILogger<GatewayHub> _logger;

    public GatewayHub(SessionManager sessionManager, ILogger<GatewayHub> logger)
    {
        _sessionManager = sessionManager;
        _logger = logger;
    }

    /// <summary>Get the status of a session (maps to /status command).</summary>
    public object GetStatus(string sessionKey)
    {
        var sessions = _sessionManager.GetActiveSessions();
        var session = sessions.FirstOrDefault(s => s.Key == sessionKey);

        return new
        {
            SessionKey = sessionKey,
            Active = session is not null,
            MessageCount = session?.MessageCount ?? 0,
            CreatedAt = session?.CreatedAt
        };
    }

    /// <summary>Reset a session (maps to /reset command).</summary>
    public async Task ResetSession(string sessionKey)
    {
        await _sessionManager.ResetSessionAsync(sessionKey);
        await Clients.Caller.SendAsync("SessionReset", sessionKey);
    }

    /// <summary>List all active sessions (maps to sessions_list).</summary>
    public object ListSessions()
    {
        return _sessionManager.GetActiveSessions();
    }

    public override Task OnConnectedAsync()
    {
        _logger.LogInformation("Gateway client connected: {ConnectionId}", Context.ConnectionId);
        return base.OnConnectedAsync();
    }
}
