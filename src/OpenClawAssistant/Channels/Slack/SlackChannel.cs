using Microsoft.Extensions.Logging;
using OpenClawAssistant.Core.Channels;
using OpenClawAssistant.Core.Messaging;
using OpenClawAssistant.Core.Models;
using SlackNet;
using SlackNet.Events;
using SlackNet.WebApi;

namespace OpenClawAssistant.Channels.Slack;

/// <summary>
/// Slack channel adapter using SlackNet.
/// Maps to OpenClaw's Slack channel (Bolt equivalent for .NET).
/// Uses Socket Mode via the app-level token for real-time events.
/// </summary>
public sealed class SlackChannel : IChannelAdapter, IAsyncDisposable
{
    private readonly SlackConfig _config;
    private readonly InboundMessageQueue _inbox;
    private readonly ILogger<SlackChannel> _logger;
    private ISlackApiClient? _api;
    private ISlackSocketModeClient? _socketClient;
    private string? _botUserId;

    public string ChannelName => "slack";

    public SlackChannel(SlackConfig config, InboundMessageQueue inbox, ILogger<SlackChannel> logger)
    {
        _config = config;
        _inbox = inbox;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_config.BotToken) || string.IsNullOrEmpty(_config.AppToken))
        {
            _logger.LogWarning("Slack tokens not configured — channel disabled");
            return;
        }

        var services = new SlackServiceBuilder()
            .UseApiToken(_config.BotToken)
            .UseAppLevelToken(_config.AppToken)
            .RegisterEventHandler(ctx => new SlackEventHandler(HandleMessageAsync));

        _api = services.GetApiClient();
        _socketClient = services.GetSocketModeClient();
        await _socketClient.Connect(cancellationToken: cancellationToken);
        //// Get our own bot user ID to ignore self-messages.
        var authResponse = await _api.Auth.Test(cancellationToken);
        _botUserId = authResponse.UserId;
        _logger.LogInformation("Slack channel started (Socket Mode)");

    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _socketClient?.Dispose();
        return Task.CompletedTask;
    }

    public async Task SendMessageAsync(string recipientId, OutboundMessage message, CancellationToken cancellationToken = default)
    {
        if (_api is null) return;

        await _api.Chat.PostMessage(new Message
        {
            Channel = recipientId,
            Text = message.Text
        }, cancellationToken);
    }

    private async Task HandleMessageAsync(MessageEvent msg)
    {
        // Ignore bot messages (including our own).
        if (msg.User == _botUserId || !string.IsNullOrEmpty(msg.BotId))
            return;

        if (string.IsNullOrEmpty(msg.Text))
            return;

        var inbound = new InboundMessage
        {
            Id = msg.Ts,
            ChannelName = ChannelName,
            SenderId = msg.User,
            Text = msg.Text,
            GroupId = msg.Channel,
            Timestamp = DateTimeOffset.UtcNow
        };

        await _inbox.EnqueueAsync(inbound);
    }

    public ValueTask DisposeAsync()
    {
        _socketClient?.Dispose();
        return ValueTask.CompletedTask;
    }

    private class SlackEventHandler : IEventHandler<MessageEvent>
    {
        private readonly Func<MessageEvent, Task> _handler;
        public SlackEventHandler(Func<MessageEvent, Task> handler)
        {
            _handler = handler;
        }
        public async Task Handle(MessageEvent message)
        {
            await _handler(message);
        }
    }
}
