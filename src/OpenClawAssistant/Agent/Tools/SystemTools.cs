using Microsoft.Extensions.AI;
using System.ComponentModel;

namespace OpenClawAssistant.Agent.Tools;

/// <summary>
/// System tools for the agent.
/// Maps to OpenClaw's datetime, system info, and utility tools.
/// </summary>
public class SystemTools : ITools
{
    [Description("Get the current date and time with timezone offset.")]
    public string GetDateTime() => DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz");

    [Description("Get basic system information (OS, machine name, runtime).")]
    public string GetSystemInfo() =>
        $"OS: {Environment.OSVersion}, Machine: {Environment.MachineName}, Runtime: {Environment.Version}";

    Task<IEnumerable<AITool>> ITools.GetToolsAsync(CancellationToken token)
    {
        return Task.FromResult<IEnumerable<AITool>>([
            AIFunctionFactory.Create(this.GetDateTime),
            AIFunctionFactory.Create(this.GetSystemInfo)
        ]);
    }
}
