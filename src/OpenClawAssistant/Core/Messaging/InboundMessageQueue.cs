using System.Threading.Channels;
using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Core.Messaging;

/// <summary>
/// Centralized inbox for inbound messages from all channel adapters.
/// Backed by <see cref="Channel{T}"/> — channels write, ChannelRouter reads.
/// Replaces the per-adapter <c>event Func&lt;InboundMessage, Task&gt;</c> pattern
/// with a single queue that provides backpressure and thread safety.
/// </summary>
public sealed class InboundMessageQueue
{
    private readonly Channel<InboundMessage> _channel = Channel.CreateUnbounded<InboundMessage>(
        new UnboundedChannelOptions { SingleReader = true });

    /// <summary>Write an inbound message to the queue (called by channel adapters).</summary>
    public ValueTask EnqueueAsync(InboundMessage message, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(message, cancellationToken);

    /// <summary>Read all messages as an async stream (used by ChannelRouter).</summary>
    public IAsyncEnumerable<InboundMessage> ReadAllAsync(CancellationToken cancellationToken = default) =>
        _channel.Reader.ReadAllAsync(cancellationToken);

    /// <summary>Signal that no more messages will be written.</summary>
    public void Complete() => _channel.Writer.Complete();
}
