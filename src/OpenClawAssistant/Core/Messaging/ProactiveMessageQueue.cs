using System.Threading.Channels;

namespace OpenClawAssistant.Core.Messaging;

/// <summary>
/// A proactive message to be routed to a session's channel.
/// Producers (CronTools, SessionTools, webhooks) enqueue these;
/// ChannelRouter drains the queue and handles delivery.
/// </summary>
public sealed record ProactiveMessage
{
    public required string SessionKey { get; init; }
    public required string Content { get; init; }

    /// <summary>
    /// When true, the content is run through the agent and the response
    /// is sent to the channel. When false, the content is sent directly
    /// as a raw message (for system notifications, inter-session messages).
    /// </summary>
    public bool RunThroughAgent { get; init; } = true;
}

/// <summary>
/// In-process message queue for proactive (server-initiated) messages.
/// Backed by <see cref="Channel{T}"/> — the standard .NET producer/consumer primitive.
/// Replaces the event-based <c>IProactiveMessageSender</c> pattern with a
/// decoupled queue: producers just write, the consumer (ChannelRouter) just reads.
/// </summary>
public sealed class ProactiveMessageQueue
{
    private readonly Channel<ProactiveMessage> _channel = Channel.CreateUnbounded<ProactiveMessage>(
        new UnboundedChannelOptions { SingleReader = true });

    /// <summary>Write a proactive message to the queue.</summary>
    public ValueTask EnqueueAsync(ProactiveMessage message, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(message, cancellationToken);

    /// <summary>Read all messages as an async stream (used by ChannelRouter).</summary>
    public IAsyncEnumerable<ProactiveMessage> ReadAllAsync(CancellationToken cancellationToken = default) =>
        _channel.Reader.ReadAllAsync(cancellationToken);

    /// <summary>Signal that no more messages will be written.</summary>
    public void Complete() => _channel.Writer.Complete();
}
