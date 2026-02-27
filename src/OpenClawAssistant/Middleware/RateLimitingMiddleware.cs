using System.Collections.Concurrent;
using OpenClawAssistant.Core.Middleware;
using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Middleware;

/// <summary>
/// Per-sender rate limiting.
/// Maps to OpenClaw's DM throttling to protect against spam.
/// </summary>
public sealed class RateLimitingMiddleware : IMessageMiddleware
{
    private readonly int _maxPerMinute;
    private readonly ConcurrentDictionary<string, SenderWindow> _windows = new();

    public int Order => -50;

    public RateLimitingMiddleware(SecurityConfig config)
    {
        _maxPerMinute = config.RateLimitPerMinute;
    }

    public async Task<MiddlewareResult> ProcessAsync(InboundMessage message, Func<Task<MiddlewareResult>> next)
    {
        if (_maxPerMinute <= 0)
            return await next();

        var window = _windows.GetOrAdd(message.SenderId, _ => new SenderWindow());
        window.Prune();

        if (window.Count >= _maxPerMinute)
            return MiddlewareResult.Block("⏳ Rate limit exceeded. Please wait a moment before sending more messages.");

        window.Record();
        return await next();
    }

    private sealed class SenderWindow
    {
        private readonly List<DateTimeOffset> _timestamps = [];
        private readonly object _lock = new();

        public int Count
        {
            get { lock (_lock) return _timestamps.Count; }
        }

        public void Record()
        {
            lock (_lock)
                _timestamps.Add(DateTimeOffset.UtcNow);
        }

        public void Prune()
        {
            var cutoff = DateTimeOffset.UtcNow.AddMinutes(-1);
            lock (_lock)
                _timestamps.RemoveAll(t => t < cutoff);
        }
    }
}
