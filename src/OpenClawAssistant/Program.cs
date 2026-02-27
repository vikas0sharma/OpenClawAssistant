using Microsoft.Extensions.AI;
using OpenClawAssistant.Agent;
using OpenClawAssistant.Agent.Providers;
using OpenClawAssistant.Agent.Storage;
using OpenClawAssistant.Agent.Tools;
using OpenClawAssistant.Channels;
using OpenClawAssistant.Channels.Discord;
using OpenClawAssistant.Channels.Slack;
using OpenClawAssistant.Channels.Telegram;
using OpenClawAssistant.Core.Channels;
using OpenClawAssistant.Core.Messaging;
using OpenClawAssistant.Core.Middleware;
using OpenClawAssistant.Core.Models;
using OpenClawAssistant.Core.Storage;
using OpenClawAssistant.Hubs;
using OpenClawAssistant.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpClient();
builder.Services.AddOptions<AgentConfig>().Bind(builder.Configuration.GetSection("Agent"));

// ---------------------------------------------------------------------------
// Configuration (maps to OpenClaw's openclaw.json)
// ---------------------------------------------------------------------------
var gatewayConfig = builder.Configuration.GetSection("Gateway").Get<GatewayConfig>() ?? new();
var agentConfig = builder.Configuration.GetSection("Agent").Get<AgentConfig>() ?? new();
var azureConfig = builder.Configuration.GetSection("AzureOpenAI").Get<AzureOpenAIConfig>() ?? new();
var securityConfig = builder.Configuration.GetSection("Security").Get<SecurityConfig>() ?? new();
var telegramConfig = builder.Configuration.GetSection("Channels:Telegram").Get<TelegramConfig>() ?? new();
var discordConfig = builder.Configuration.GetSection("Channels:Discord").Get<DiscordConfig>() ?? new();
var slackConfig = builder.Configuration.GetSection("Channels:Slack").Get<SlackConfig>() ?? new();

// ---------------------------------------------------------------------------
// Workspace (maps to OpenClaw's ~/.openclaw/workspace/)
// ---------------------------------------------------------------------------
if (!string.IsNullOrEmpty(agentConfig.WorkspacePath))
    WorkspacePaths.SetRoot(agentConfig.WorkspacePath);
else
    WorkspacePaths.EnsureDirectories();



// ---------------------------------------------------------------------------
// Message queues (centralized inbox + proactive queue)
// ---------------------------------------------------------------------------
var inboundQueue = new InboundMessageQueue();
builder.Services.AddSingleton(inboundQueue);

var proactiveQueue = new ProactiveMessageQueue();
builder.Services.AddSingleton(proactiveQueue);

// Add Tools
builder.Services.AddSingleton<ITools, BashTools>();
builder.Services.AddSingleton<ITools, SystemTools>();
builder.Services.AddSingleton<ITools, FileTools>();
builder.Services.AddSingleton<ITools, CronTools>();
builder.Services.AddSingleton<ITools, PlaywrightMcpTools>();

// Add Agent and LLM provider
builder.Services.AddSingleton<AgentBuilder>();
builder.Services.AddSingleton<ILLMprovider, Ollama>();
//builder.Services.AddSingleton<AIAgent>(sp => sp.GetRequiredService<AgentBuilder>().BuildAgentAsync().GetAwaiter().GetResult());


builder.Services.AddSingleton<ISessionStore>(sp => new FileSessionStore(WorkspacePaths.Root, sp.GetRequiredService<ILoggerFactory>().CreateLogger<FileSessionStore>()));
builder.Services.AddSingleton<SessionManager>();

// Chat command handler (maps to OpenClaw's /reset, /status, /compact commands)
builder.Services.AddSingleton<ChatCommandHandler>();

// ---------------------------------------------------------------------------
// SignalR (maps to OpenClaw's Gateway WebSocket control plane)
// ---------------------------------------------------------------------------
builder.Services.AddSignalR();

// ---------------------------------------------------------------------------
// Middleware pipeline (maps to OpenClaw's security + routing middleware)
// ---------------------------------------------------------------------------
builder.Services.AddSingleton(securityConfig);
builder.Services.AddSingleton<IMessageMiddleware, LoggingMiddleware>();
builder.Services.AddSingleton<IMessageMiddleware, RateLimitingMiddleware>();
builder.Services.AddSingleton<DmPairingMiddleware>();
builder.Services.AddSingleton<IMessageMiddleware>(sp => sp.GetRequiredService<DmPairingMiddleware>());

// ---------------------------------------------------------------------------
// Channel adapters (maps to OpenClaw's multi-channel inbox)
// ---------------------------------------------------------------------------

// WebChat (always enabled — uses SignalR, no external API)
builder.Services.AddSingleton<WebChatChannel>();
builder.Services.AddSingleton<IChannelAdapter>(sp => sp.GetRequiredService<WebChatChannel>());

// Telegram (enabled when bot token is configured)
if (!string.IsNullOrEmpty(telegramConfig.BotToken))
{
    builder.Services.AddSingleton(telegramConfig);
    builder.Services.AddSingleton<TelegramChannel>();
    builder.Services.AddSingleton<IChannelAdapter>(sp => sp.GetRequiredService<TelegramChannel>());
}

// Discord (enabled when bot token is configured)
if (!string.IsNullOrEmpty(discordConfig.BotToken))
{
    builder.Services.AddSingleton(discordConfig);
    builder.Services.AddSingleton<DiscordChannel>();
    builder.Services.AddSingleton<IChannelAdapter>(sp => sp.GetRequiredService<DiscordChannel>());
}

// Slack (enabled when both tokens are configured)
if (!string.IsNullOrEmpty(slackConfig.BotToken) && !string.IsNullOrEmpty(slackConfig.AppToken))
{
    builder.Services.AddSingleton(slackConfig);
    builder.Services.AddSingleton<SlackChannel>();
    builder.Services.AddSingleton<IChannelAdapter>(sp => sp.GetRequiredService<SlackChannel>());
}

// Channel router (routes messages → middleware → agent, drains proactive message queue)
builder.Services.AddSingleton<ChannelRouter>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ChannelRouter>());

var app = builder.Build();

// Connect SessionTools to SessionManager (late binding for circular dependency with AIAgent).
var sessionManager = app.Services.GetRequiredService<SessionManager>();

// Restore persisted sessions from disk (maps to OpenClaw's session restoration on boot).
await sessionManager.InitAsync();

// ---------------------------------------------------------------------------
// Static files (serves wwwroot/index.html as the WebChat UI)
// ---------------------------------------------------------------------------
app.UseDefaultFiles();
app.UseStaticFiles();

// ---------------------------------------------------------------------------
// Endpoints
// ---------------------------------------------------------------------------

// Gateway control plane hub (maps to ws://127.0.0.1:18789 in OpenClaw)
app.MapHub<GatewayHub>("/gateway");

// WebChat hub with streaming (maps to OpenClaw's WebChat channel)
app.MapHub<WebChatHub>("/webchat");

// Health check (maps to OpenClaw's health endpoint)
app.MapGet("/health", () => Results.Ok(new
{
    Status = "healthy",
    Timestamp = DateTimeOffset.UtcNow,
    Version = "0.2.0"
}));

// Status endpoint (maps to OpenClaw's /status command)
app.MapGet("/status", (SessionManager sessionManager) =>
{
    var sessions = sessionManager.GetActiveSessions();
    return Results.Ok(new
    {
        ActiveSessions = sessions.Count,
        Sessions = sessions
    });
});

// Pairing admin endpoint (maps to `openclaw pairing approve`)
app.MapPost("/pairing/approve/{senderId}", (string senderId, DmPairingMiddleware pairing) =>
{
    pairing.ApproveSender(senderId);
    return Results.Ok(new { Approved = senderId });
});

app.MapGet("/pairing/pending", (DmPairingMiddleware pairing) =>
{
    return Results.Ok(pairing.GetPendingCodes());
});

app.Logger.LogInformation("OpenClaw Assistant Gateway starting on port {Port}", gatewayConfig.Port);
app.Logger.LogInformation("  Workspace:  {Path}", WorkspacePaths.Root);
app.Logger.LogInformation("  UI:         / (WebChat)");
app.Logger.LogInformation("  WebChat:    /webchat (SignalR, streaming)");
app.Logger.LogInformation("  Gateway:    /gateway (SignalR)");
app.Logger.LogInformation("  Health:     /health");
app.Logger.LogInformation("  Status:     /status");
app.Logger.LogInformation("  Pairing:    /pairing/pending, /pairing/approve/{{senderId}}");
app.Logger.LogInformation("  Channels:   webchat{0}{1}{2}",
    string.IsNullOrEmpty(telegramConfig.BotToken) ? "" : ", telegram",
    string.IsNullOrEmpty(discordConfig.BotToken) ? "" : ", discord",
    string.IsNullOrEmpty(slackConfig.BotToken) ? "" : ", slack");

app.Logger.LogInformation("  History:    max {Max} messages per session", agentConfig.MaxHistoryMessages);
app.Logger.LogInformation("  Security:   DM policy={Policy}, rate limit={Rate}/min",
    securityConfig.DmPolicy, securityConfig.RateLimitPerMinute);

app.Run();
