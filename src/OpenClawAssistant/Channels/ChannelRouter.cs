using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenClawAssistant.Agent;
using OpenClawAssistant.Core.Channels;
using OpenClawAssistant.Core.Messaging;
using OpenClawAssistant.Core.Middleware;
using OpenClawAssistant.Core.Models;

namespace OpenClawAssistant.Channels;

/// <summary>
/// Routes inbound messages from any channel to the correct agent session,
/// runs the middleware pipeline, and drains both the inbound and proactive message queues.
/// Maps to OpenClaw's Gateway routing + multi-agent routing + security pipeline +
/// proactive message delivery (cron, wakeups, reminders).
/// </summary>
public sealed class ChannelRouter : IHostedService
{
    private readonly IEnumerable<IChannelAdapter> _channels;
    private readonly SessionManager _sessionManager;
    private readonly ChatCommandHandler _commandHandler;
    private readonly InboundMessageQueue _inbox;
    private readonly ProactiveMessageQueue _proactiveQueue;
    private readonly IEnumerable<IMessageMiddleware> _middlewares;
    private readonly ILogger<ChannelRouter> _logger;
    private Dictionary<string, IChannelAdapter> _channelsByName = [];
    private CancellationTokenSource? _cts;
    private Task? _inboundDrainTask;
    private Task? _proactiveDrainTask;

    public ChannelRouter(
        IEnumerable<IChannelAdapter> channels,
        SessionManager sessionManager,
        ChatCommandHandler commandHandler,
        InboundMessageQueue inbox,
        ProactiveMessageQueue proactiveQueue,
        IEnumerable<IMessageMiddleware> middlewares,
        ILogger<ChannelRouter> logger)
    {
        _channels = channels;
        _sessionManager = sessionManager;
        _commandHandler = commandHandler;
        _inbox = inbox;
        _proactiveQueue = proactiveQueue;
        _middlewares = middlewares.OrderBy(m => m.Order);
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _channelsByName = _channels.ToDictionary(c => c.ChannelName);

        foreach (var channel in _channels)
        {
            await channel.StartAsync(cancellationToken);
            _logger.LogInformation("Channel '{Channel}' started", channel.ChannelName);
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _inboundDrainTask = DrainInboundQueueAsync(_cts.Token);
        _proactiveDrainTask = DrainProactiveQueueAsync(_cts.Token);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _inbox.Complete();
        _proactiveQueue.Complete();
        if (_cts is not null) await _cts.CancelAsync();
        if (_inboundDrainTask is not null) await _inboundDrainTask;
        if (_proactiveDrainTask is not null) await _proactiveDrainTask;

        foreach (var channel in _channels)
        {
            await channel.StopAsync(cancellationToken);
        }
    }

    // ── Inbound message queue consumer ───────────────────────────

    private async Task DrainInboundQueueAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var message in _inbox.ReadAllAsync(cancellationToken))
            {
                await HandleMessageAsync(message);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected during shutdown.
        }
    }

    private async Task HandleMessageAsync(InboundMessage message)
    {
        if (!_channelsByName.TryGetValue(message.ChannelName, out var channel))
        {
            _logger.LogWarning("Unknown channel '{Channel}' for message {MessageId}", message.ChannelName, message.Id);
            return;
        }

        try
        {
            // Run middleware pipeline (logging → rate limiting → DM pairing → ...).
            var middlewareResult = await RunMiddlewarePipelineAsync(message);

            if (middlewareResult.Handled)
            {
                if (middlewareResult.ResponseOverride is not null)
                {
                    await channel.SendMessageAsync(
                        message.GroupId ?? message.SenderId,
                        new OutboundMessage
                        {
                            Text = middlewareResult.ResponseOverride,
                            ReplyToMessageId = message.Id
                        });
                }

                return;
            }

            // Build session key.
            var recipientId = message.GroupId ?? message.SenderId;
            var sessionKey = message.GroupId is not null
                ? $"{message.ChannelName}:group:{message.GroupId}"
                : $"{message.ChannelName}:dm:{message.SenderId}";

            // Set ambient session context so tools (CronTools, etc.) can capture it.
            SessionContext.Current = new SessionContextData
            {
                SessionKey = sessionKey,
                ChannelName = message.ChannelName,
                RecipientId = recipientId
            };

            // Store routing info so proactive messages can find the channel later.
            _sessionManager.SetRoutingInfo(sessionKey, message.ChannelName, recipientId);

            // Check for chat commands (/reset, /status, /compact, /help).
            var commandResponse = await _commandHandler.TryHandleAsync(sessionKey, message.Text);
            if (commandResponse is not null)
            {
                await channel.SendMessageAsync(
                    recipientId,
                    new OutboundMessage
                    {
                        Text = commandResponse,
                        ReplyToMessageId = message.Id
                    });
                return;
            }

            // Route through agent — streaming or non-streaming based on channel capability.
            if (channel is IStreamingChannelAdapter streamingChannel)
            {
                await foreach (var token in _sessionManager.ProcessMessageStreamingAsync(
                    sessionKey, message.Text))
                {
                    await streamingChannel.SendStreamTokenAsync(recipientId, token);
                }

                await streamingChannel.SendStreamCompleteAsync(recipientId);
            }
            else
            {
                var response = await _sessionManager.ProcessMessageAsync(sessionKey, message.Text);

                await channel.SendMessageAsync(
                    recipientId,
                    new OutboundMessage
                    {
                        Text = response,
                        ReplyToMessageId = message.Id
                    });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling message {MessageId} from {Channel}",
                message.Id, message.ChannelName);
        }
        finally
        {
            SessionContext.Current = null;
        }
    }

    // ── Proactive message queue consumer ────────────────────────

    private async Task DrainProactiveQueueAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var message in _proactiveQueue.ReadAllAsync(cancellationToken))
            {
                try
                {
                    var routing = _sessionManager.GetRoutingInfo(message.SessionKey);
                    if (routing is null)
                    {
                        _logger.LogWarning("Cannot deliver proactive message — no routing info for session '{SessionKey}'", message.SessionKey);
                        continue;
                    }

                    _logger.LogInformation("Proactive message → session '{SessionKey}' via {Channel}",
                        message.SessionKey, routing.ChannelName);

                    if (message.RunThroughAgent)
                    {
                        SessionContext.Current = new SessionContextData
                        {
                            SessionKey = message.SessionKey,
                            ChannelName = routing.ChannelName,
                            RecipientId = routing.RecipientId
                        };

                        try
                        {
                            var response = await _sessionManager.ProcessMessageAsync(message.SessionKey, message.Content);
                            await SendToChannelAsync(routing.ChannelName, routing.RecipientId, response);
                        }
                        finally
                        {
                            SessionContext.Current = null;
                        }
                    }
                    else
                    {
                        await SendToChannelAsync(routing.ChannelName, routing.RecipientId, message.Content);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to deliver proactive message to session '{SessionKey}'", message.SessionKey);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Expected during shutdown.
        }
    }

    private async Task SendToChannelAsync(string channelName, string recipientId, string text)
    {
        if (!_channelsByName.TryGetValue(channelName, out var channel))
        {
            _logger.LogWarning("Channel '{Channel}' not found for proactive message", channelName);
            return;
        }

        await channel.SendMessageAsync(recipientId, new OutboundMessage { Text = text });
    }

    // ── Middleware pipeline ──────────────────────────────────────

    private Task<MiddlewareResult> RunMiddlewarePipelineAsync(InboundMessage message)
    {
        var pipeline = _middlewares.Reverse().Aggregate(
            (Func<Task<MiddlewareResult>>)(() => Task.FromResult(MiddlewareResult.Continue())),
            (next, middleware) => () => middleware.ProcessAsync(message, next));

        return pipeline();
    }
}
