namespace OpenClawAssistant.Core.Models;

/// <summary>
/// Normalized inbound message from any channel adapter.
/// Maps to OpenClaw's unified message model that all channels produce.
/// </summary>
public sealed record InboundMessage
{
    public required string Id { get; init; }
    public required string ChannelName { get; init; }
    public required string SenderId { get; init; }
    public string? SenderName { get; init; }
    public required string Text { get; init; }
    public string? GroupId { get; init; }
    public string? ReplyToMessageId { get; init; }
    public IReadOnlyList<MediaAttachment> Attachments { get; init; } = [];
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Normalized outbound message sent back through a channel adapter.
/// </summary>
public sealed record OutboundMessage
{
    public required string Text { get; init; }
    public string? ReplyToMessageId { get; init; }
    public IReadOnlyList<MediaAttachment> Attachments { get; init; } = [];
}

/// <summary>
/// Media attachment for images, audio, video, and files.
/// Maps to OpenClaw's media pipeline model.
/// </summary>
public sealed record MediaAttachment
{
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required string Url { get; init; }
    public long? SizeBytes { get; init; }
}
