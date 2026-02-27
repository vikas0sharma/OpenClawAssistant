using Microsoft.Extensions.Logging;
using OpenClawAssistant.Core.Middleware;
using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Middleware;

/// <summary>
/// Logs all inbound messages.
/// Maps to OpenClaw's logging system for message tracing.
/// </summary>
public sealed class LoggingMiddleware : IMessageMiddleware
{
    private readonly ILogger<LoggingMiddleware> _logger;

    public int Order => -100; // Runs first.

    public LoggingMiddleware(ILogger<LoggingMiddleware> logger) => _logger = logger;

    public async Task<MiddlewareResult> ProcessAsync(InboundMessage message, Func<Task<MiddlewareResult>> next)
    {
        _logger.LogInformation($"[{message.ChannelName}] {message.SenderId} ({message.SenderName ?? "unknown"}): {message.Text}");

        return await next();
    }
}
