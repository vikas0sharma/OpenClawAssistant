using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using OpenClawAssistant.Core.Middleware;
using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Middleware;

/// <summary>
/// DM pairing security middleware.
/// Maps to OpenClaw's DM pairing flow:
///   - Unknown senders receive a pairing code.
///   - Approved senders are added to an in-memory allowlist.
///   - Configured allowFrom entries bypass pairing.
/// </summary>
public sealed class DmPairingMiddleware : IMessageMiddleware
{
    private readonly SecurityConfig _config;
    private readonly ConcurrentDictionary<string, string> _pendingCodes = new();
    private readonly ConcurrentDictionary<string, bool> _approved = new();
    private readonly ILogger<DmPairingMiddleware> _logger;

    public int Order => -10;

    public DmPairingMiddleware(SecurityConfig config, ILogger<DmPairingMiddleware> logger)
    {
        _config = config;
        _logger = logger;

        // Pre-approve configured senders.
        foreach (var sender in config.AllowFrom)
            _approved[sender] = true;
    }

    public async Task<MiddlewareResult> ProcessAsync(InboundMessage message, Func<Task<MiddlewareResult>> next)
    {
        // Open policy → skip pairing entirely.
        if (_config.DmPolicy == "open")
            return await next();

        // Group messages skip pairing (handled by group allowlists).
        if (message.GroupId is not null)
            return await next();

        // Already approved.
        if (_approved.ContainsKey(message.SenderId))
            return await next();

        // Wildcard allow.
        if (_config.AllowFrom.Contains("*"))
            return await next();

        // Check if sender is entering a pairing code.
        if (_pendingCodes.TryGetValue(message.SenderId, out var expectedCode))
        {
            if (message.Text.Trim().Equals(expectedCode, StringComparison.OrdinalIgnoreCase))
            {
                _approved[message.SenderId] = true;
                _pendingCodes.TryRemove(message.SenderId, out _);
                _logger.LogInformation("Sender {SenderId} paired successfully", message.SenderId);
                return MiddlewareResult.Block("✅ Pairing successful! You can now send messages.");
            }

            return MiddlewareResult.Block($"❌ Incorrect code. Your pairing code is: **{expectedCode}**");
        }

        // Generate and send a pairing code.
        var code = Random.Shared.Next(100000, 999999).ToString();
        _pendingCodes[message.SenderId] = code;
        _logger.LogInformation("Pairing code for {SenderId}: {Code}", message.SenderId, code);

        return MiddlewareResult.Block(
            $"🔐 Hi! I don't recognize you yet. Your pairing code is: **{code}**\n" +
            "Reply with this code to verify. An admin can also approve you.");
    }

    /// <summary>Approve a sender manually (maps to `openclaw pairing approve`).</summary>
    public void ApproveSender(string senderId)
    {
        _approved[senderId] = true;
        _pendingCodes.TryRemove(senderId, out _);
        _logger.LogInformation("Sender {SenderId} approved manually", senderId);
    }

    /// <summary>Get all pending pairing codes (for admin review).</summary>
    public IReadOnlyDictionary<string, string> GetPendingCodes() =>
        _pendingCodes.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
}
