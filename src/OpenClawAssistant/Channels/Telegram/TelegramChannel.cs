using Microsoft.Extensions.Logging;
using OpenClawAssistant.Core.Channels;
using OpenClawAssistant.Core.Messaging;
using OpenClawAssistant.Core.Models;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace OpenClawAssistant.Channels.Telegram;

/// <summary>
/// Telegram channel adapter using Telegram.Bot (grammY equivalent for .NET).
/// Maps to OpenClaw's Telegram channel with bot token + allowlist configuration.
/// </summary>
public sealed class TelegramChannel : IChannelAdapter, IDisposable
{
    private readonly TelegramBotClient _bot;
    private readonly TelegramConfig _config;
    private readonly InboundMessageQueue _inbox;
    private readonly ILogger<TelegramChannel> _logger;
    private CancellationTokenSource? _cts;

    public string ChannelName => "telegram";

    public TelegramChannel(TelegramConfig config, InboundMessageQueue inbox, ILogger<TelegramChannel> logger)
    {
        _config = config;
        _inbox = inbox;
        _logger = logger;
        _bot = new TelegramBotClient(config.BotToken);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_config.BotToken))
        {
            _logger.LogWarning("Telegram bot token not configured — channel disabled");
            return Task.CompletedTask;
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        _bot.StartReceiving(
            updateHandler: HandleUpdateAsync,
            errorHandler: HandleErrorAsync,
            receiverOptions: new ReceiverOptions { AllowedUpdates = [UpdateType.Message] },
            cancellationToken: _cts.Token);

        _logger.LogInformation("Telegram channel started (polling)");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _cts?.Cancel();
        return Task.CompletedTask;
    }

    public async Task SendMessageAsync(string recipientId, OutboundMessage message, CancellationToken cancellationToken = default)
    {
        if (!long.TryParse(recipientId, out var chatId))
        {
            _logger.LogWarning("Invalid Telegram chat ID: {RecipientId}", recipientId);
            return;
        }

        // Telegram has a 4096 char limit per message — chunk if needed.
        foreach (var chunk in ChunkText(message.Text, 4096))
        {
            await _bot.SendMessage(chatId, chunk, cancellationToken: cancellationToken);
        }
    }

    private async Task HandleUpdateAsync(ITelegramBotClient bot, Update update, CancellationToken ct)
    {
        if (update.Message?.Text is not { Length: > 0 } text)
            return;

        var msg = update.Message;
        var senderId = msg.From?.Id.ToString() ?? "unknown";

        var inbound = new InboundMessage
        {
            Id = msg.MessageId.ToString(),
            ChannelName = ChannelName,
            SenderId = senderId,
            SenderName = msg.From?.Username ?? msg.From?.FirstName,
            Text = text,
            GroupId = msg.Chat.Type is ChatType.Group or ChatType.Supergroup
                ? msg.Chat.Id.ToString()
                : null,
            Timestamp = msg.Date
        };

        await _inbox.EnqueueAsync(inbound);
    }

    private Task HandleErrorAsync(ITelegramBotClient bot, Exception exception, CancellationToken ct)
    {
        _logger.LogError(exception, "Telegram polling error");
        return Task.CompletedTask;
    }

    private static IEnumerable<string> ChunkText(string text, int maxLength)
    {
        for (var i = 0; i < text.Length; i += maxLength)
            yield return text.Substring(i, Math.Min(maxLength, text.Length - i));
    }

    public void Dispose() => _cts?.Dispose();
}
