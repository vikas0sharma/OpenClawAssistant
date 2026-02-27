namespace OpenClawAssistant.Core.Models;

/// <summary>
/// Gateway configuration. Maps to OpenClaw's openclaw.json structure.
/// </summary>
public sealed class GatewayConfig
{
    public int Port { get; set; } = 18789;
    public string Bind { get; set; } = "loopback";
}

/// <summary>
/// Agent configuration. Maps to OpenClaw's agent section.
/// </summary>
public sealed class AgentConfig
{
    public string Model { get; set; } = "gpt-4o-mini";
    public string Instructions { get; set; } = "You are a helpful personal AI assistant.";

    /// <summary>
    /// Max messages to keep in history before pruning (maps to OpenClaw's session compaction).
    /// 0 = unlimited.
    /// </summary>
    public int MaxHistoryMessages { get; set; } = 50;

    /// <summary>Custom workspace path (default: ~/.openclaw-assistant/workspace/).</summary>
    public string? WorkspacePath { get; set; }
}

/// <summary>
/// Azure OpenAI configuration.
/// </summary>
public sealed class AzureOpenAIConfig
{
    public string Endpoint { get; set; } = "";
    public string DeploymentName { get; set; } = "gpt-4o-mini";
}

/// <summary>
/// Security configuration. Maps to OpenClaw's DM pairing + allowlist model.
/// </summary>
public sealed class SecurityConfig
{
    /// <summary>DM policy: "pairing" (default) or "open".</summary>
    public string DmPolicy { get; set; } = "pairing";

    /// <summary>Max messages per sender per minute (0 = unlimited).</summary>
    public int RateLimitPerMinute { get; set; } = 30;

    /// <summary>Global allowlist of sender IDs that bypass pairing.</summary>
    public List<string> AllowFrom { get; set; } = [];
}

/// <summary>
/// Telegram channel configuration.
/// </summary>
public sealed class TelegramConfig
{
    public string BotToken { get; set; } = "";
    public List<string> AllowFrom { get; set; } = [];
}

/// <summary>
/// Discord channel configuration.
/// </summary>
public sealed class DiscordConfig
{
    public string BotToken { get; set; } = "";
    public List<string> AllowFrom { get; set; } = [];
}

/// <summary>
/// Slack channel configuration.
/// </summary>
public sealed class SlackConfig
{
    public string BotToken { get; set; } = "";
    public string AppToken { get; set; } = "";
    public List<string> AllowFrom { get; set; } = [];
}
