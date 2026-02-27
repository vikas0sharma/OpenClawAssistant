using Microsoft.Extensions.AI;
using System.ComponentModel;
using System.Diagnostics;

namespace OpenClawAssistant.Agent.Tools;

/// <summary>
/// Bash/command execution tools.
/// Maps to OpenClaw's bash tool and system.run node command.
/// Runs commands on the host and returns stdout/stderr/exit code.
/// </summary>
public class BashTools : ITools
{
    [Description("Execute a shell command on the host and return stdout, stderr, and exit code. Use for file operations, git, package management, etc.")]
    public async Task<string> ExecuteCommand(
        [Description("The shell command to execute")] string command
        //[Description("Working directory (optional, defaults to current directory)")] string? workingDirectory = ""
        )
    {
        try
        {
            var isWindows = OperatingSystem.IsWindows();
            var psi = new ProcessStartInfo
            {
                FileName = isWindows ? "cmd.exe" : "/bin/bash",
                Arguments = isWindows ? $"/c {command}" : $"-c \"{command.Replace("\"", "\\\"")}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Directory.GetCurrentDirectory() //string.IsNullOrEmpty(workingDirectory) ? Directory.GetCurrentDirectory(): workingDirectory
            };

            using var process = Process.Start(psi)!;
            var stdout = await process.StandardOutput.ReadToEndAsync();
            var stderr = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            var result = $"exit_code: {process.ExitCode}";
            if (!string.IsNullOrWhiteSpace(stdout))
                result += $"\nstdout:\n{Truncate(stdout)}";
            if (!string.IsNullOrWhiteSpace(stderr))
                result += $"\nstderr:\n{Truncate(stderr)}";

            return result;
        }
        catch (Exception ex)
        {
            return $"error: {ex.Message}";
        }
    }

    private static string Truncate(string text, int maxLength = 4000) =>
        text.Length > maxLength ? text[..maxLength] + "\n... (truncated)" : text;

    Task<IEnumerable<AITool>> ITools.GetToolsAsync(CancellationToken token) =>
        Task.FromResult<IEnumerable<AITool>>([AIFunctionFactory.Create(this.ExecuteCommand)]);

}
