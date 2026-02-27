using Microsoft.AspNetCore.SignalR;
using OpenClawAssistant.Core.Channels;
using OpenClawAssistant.Core.Messaging;
using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Channels;

/// <summary>
/// WebChat channel adapter with streaming capability.
/// Maps to OpenClaw's WebChat channel, which uses the Gateway WebSocket directly.
/// Implements <see cref="IStreamingChannelAdapter"/> so ChannelRouter
/// automatically uses the streaming agent path and delivers tokens in real-time.
/// </summary>
public sealed class WebChatChannel(IHubContext<WebChatHub> _hubContext, InboundMessageQueue _inbox, ILogger<WebChatChannel> _logger) : IStreamingChannelAdapter
{

    public string ChannelName => "webchat";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("WebChat channel ready (SignalR, streaming enabled)");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task SendMessageAsync(string recipientId, OutboundMessage message, CancellationToken cancellationToken = default)
    {
        await _hubContext.Clients.Client(recipientId).SendAsync(
            "ReceiveMessage",
            "assistant",
            message.Text,
            cancellationToken);
    }

    public async Task SendStreamTokenAsync(string recipientId, string token, CancellationToken cancellationToken = default)
    {
        await _hubContext.Clients.Client(recipientId).SendAsync("ReceiveToken", token, cancellationToken);
    }

    public async Task SendStreamCompleteAsync(string recipientId, CancellationToken cancellationToken = default)
    {
        await _hubContext.Clients.Client(recipientId).SendAsync("ReceiveStreamComplete", cancellationToken);
    }

    /// <summary>Called by the SignalR hub when a client sends a message.</summary>
    internal ValueTask DispatchInboundAsync(string connectionId, string text)
    {
        var message = new InboundMessage
        {
            Id = Guid.NewGuid().ToString("N"),
            ChannelName = ChannelName,
            SenderId = connectionId,
            Text = text,
            GroupId = connectionId
        };

        return _inbox.EnqueueAsync(message);
    }
}

/// <summary>
/// SignalR hub for WebChat clients.
/// This is a thin dispatcher — it forwards messages to <see cref="WebChatChannel"/>
/// which enqueues them on the <see cref="InboundMessageQueue"/>. The <c>ChannelRouter</c>
/// then handles everything: middleware, commands, agent processing, and streaming delivery.
///
/// The hub has NO knowledge of sessions, agents, or routing.
/// Maps to OpenClaw's WebChat client connecting to the Gateway WebSocket.
/// </summary>
public sealed class WebChatHub(WebChatChannel _channel, ILogger<WebChatHub> _logger) : Hub
{

    /// <summary>
    /// Send a message. ChannelRouter detects that WebChatChannel implements
    /// IStreamingChannelAdapter and automatically uses the streaming path,
    /// delivering tokens via ReceiveToken and ReceiveStreamComplete.
    /// </summary>
    public async Task SendMessage(string text)
    {
        _logger.LogDebug("WebChat message from {ConnectionId}", Context.ConnectionId);
        await _channel.DispatchInboundAsync(Context.ConnectionId, text);
    }

    /// <summary>
    /// Alias for SendMessage — kept for client compatibility.
    /// Streaming is automatic based on channel capability, not client request.
    /// </summary>
    public async Task SendMessageStreaming(string text)
    {
        _logger.LogDebug("WebChat streaming message from {ConnectionId}", Context.ConnectionId);
        await _channel.DispatchInboundAsync(Context.ConnectionId, text);
    }

    public override Task OnConnectedAsync()
    {
        _logger.LogInformation("WebChat client connected: {ConnectionId}", Context.ConnectionId);
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation("WebChat client disconnected: {ConnectionId}", Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
