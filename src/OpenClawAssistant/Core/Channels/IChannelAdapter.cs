using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Core.Channels;

/// <summary>
/// Abstraction for a messaging channel adapter.
/// Each channel (WhatsApp, Telegram, Slack, Discord, WebChat, etc.)
/// implements this interface to normalize platform-specific messaging
/// into the common InboundMessage/OutboundMessage model.
/// Inbound messages are written to the shared <c>InboundMessageQueue</c>;
/// the ChannelRouter drains the queue and handles routing.
/// </summary>
public interface IChannelAdapter
{
    /// <summary>Channel identifier (e.g., "webchat", "telegram", "discord").</summary>
    string ChannelName { get; }

    /// <summary>Start listening for inbound messages.</summary>
    Task StartAsync(CancellationToken cancellationToken);

    /// <summary>Stop the channel adapter gracefully.</summary>
    Task StopAsync(CancellationToken cancellationToken);

    /// <summary>Send an outbound message to a specific recipient on this channel.</summary>
    Task SendMessageAsync(string recipientId, OutboundMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// Optional capability for channels that support real-time token streaming.
/// When a channel implements this, ChannelRouter uses the streaming agent path
/// and delivers tokens as they arrive instead of buffering the full response.
/// Maps to OpenClaw's streaming/chunking for real-time token delivery.
/// </summary>
public interface IStreamingChannelAdapter : IChannelAdapter
{
    /// <summary>Send a single streaming token to the recipient.</summary>
    Task SendStreamTokenAsync(string recipientId, string token, CancellationToken cancellationToken = default);

    /// <summary>Signal the end of a streaming response.</summary>
    Task SendStreamCompleteAsync(string recipientId, CancellationToken cancellationToken = default);
}
