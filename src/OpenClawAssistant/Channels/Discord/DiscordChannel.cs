using Discord;
using Discord.WebSocket;
using Microsoft.Extensions.Logging;
using OpenClawAssistant.Core.Channels;
using OpenClawAssistant.Core.Messaging;
using OpenClawAssistant.Core.Models;

using DiscordChannelConfig = OpenClawAssistant.Core.Models.DiscordConfig;

namespace OpenClawAssistant.Channels.Discord;

/// <summary>
/// Discord channel adapter using Discord.Net.
/// Maps to OpenClaw's Discord channel with bot token + guild/DM support.
/// </summary>
public sealed class DiscordChannel : IChannelAdapter, IAsyncDisposable
{
    private readonly DiscordSocketClient _client;
    private readonly DiscordChannelConfig _config;
    private readonly InboundMessageQueue _inbox;
    private readonly ILogger<DiscordChannel> _logger;

    public string ChannelName => "discord";

    public DiscordChannel(DiscordChannelConfig config, InboundMessageQueue inbox, ILogger<DiscordChannel> logger)
    {
        _config = config;
        _inbox = inbox;
        _logger = logger;
        _client = new DiscordSocketClient(new DiscordSocketConfig
        {
            GatewayIntents = GatewayIntents.Guilds
                | GatewayIntents.GuildMessages
                | GatewayIntents.DirectMessages
                | GatewayIntents.MessageContent
        });

        _client.MessageReceived += HandleMessageAsync;
        _client.Log += msg =>
        {
            _logger.LogDebug("[Discord.Net] {Message}", msg.ToString());
            return Task.CompletedTask;
        };
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_config.BotToken))
        {
            _logger.LogWarning("Discord bot token not configured — channel disabled");
            return;
        }

        await _client.LoginAsync(TokenType.Bot, _config.BotToken);
        await _client.StartAsync();
        _logger.LogInformation("Discord channel started");
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _client.StopAsync();
    }

    public async Task SendMessageAsync(string recipientId, OutboundMessage message, CancellationToken cancellationToken = default)
    {
        if (!ulong.TryParse(recipientId, out var channelId))
            return;

        if (await _client.GetChannelAsync(channelId) is IMessageChannel channel)
        {
            // Discord has a 2000 char limit per message.
            foreach (var chunk in ChunkText(message.Text, 2000))
            {
                await channel.SendMessageAsync(chunk);
            }
        }
    }

    private async Task HandleMessageAsync(SocketMessage socketMessage)
    {
        // Ignore bot messages (including our own).
        if (socketMessage.Author.IsBot)
            return;

        if (socketMessage is not SocketUserMessage userMessage)
            return;

        var isGuild = userMessage.Channel is SocketGuildChannel;
        var inbound = new InboundMessage
        {
            Id = userMessage.Id.ToString(),
            ChannelName = ChannelName,
            SenderId = userMessage.Author.Id.ToString(),
            SenderName = userMessage.Author.Username,
            Text = userMessage.Content,
            GroupId = isGuild ? userMessage.Channel.Id.ToString() : null,
            Timestamp = userMessage.Timestamp
        };

        await _inbox.EnqueueAsync(inbound);
    }

    private static IEnumerable<string> ChunkText(string text, int maxLength)
    {
        for (var i = 0; i < text.Length; i += maxLength)
            yield return text.Substring(i, Math.Min(maxLength, text.Length - i));
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
    }
}
