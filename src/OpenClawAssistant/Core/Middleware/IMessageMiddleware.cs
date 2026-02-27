using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Core.Middleware;

/// <summary>
/// Middleware that intercepts inbound messages before they reach the agent.
/// Maps to OpenClaw's security/routing middleware pipeline
/// (DM pairing, rate limiting, logging, etc.).
/// </summary>
public interface IMessageMiddleware
{
    /// <summary>Lower values run first.</summary>
    int Order => 0;

    /// <summary>
    /// Process the message. Call <paramref name="next"/> to continue the pipeline,
    /// or return a result with <see cref="MiddlewareResult.Handled"/> = true to short-circuit.
    /// </summary>
    Task<MiddlewareResult> ProcessAsync(InboundMessage message, Func<Task<MiddlewareResult>> next);
}

/// <summary>
/// Result from a middleware invocation.
/// </summary>
public sealed record MiddlewareResult
{
    /// <summary>True if the middleware handled the message and the pipeline should stop.</summary>
    public bool Handled { get; init; }

    /// <summary>Optional response to send back to the sender instead of calling the agent.</summary>
    public string? ResponseOverride { get; init; }

    public static MiddlewareResult Continue() => new();
    public static MiddlewareResult Block(string response) => new() { Handled = true, ResponseOverride = response };
}
