using Microsoft.Extensions.AI;
using System.ComponentModel;

namespace OpenClawAssistant.Agent.Tools;

/// <summary>
/// File operation tools.
/// Maps to OpenClaw's read, write, edit tools available to the agent.
/// </summary>
public class FileTools : ITools
{
    [Description("Read the contents of a file. Returns the text content or an error message.")]
    public string ReadFile(
        [Description("Absolute or relative path to the file")] string path)
    {
        try
        {
            if (!File.Exists(path))
                return $"error: file not found: {path}";

            var content = File.ReadAllText(path);
            return content.Length > 8000
                ? content[..8000] + "\n... (truncated, file is " + content.Length + " chars)"
                : content;
        }
        catch (Exception ex)
        {
            return $"error: {ex.Message}";
        }
    }

    [Description("Write text content to a file. Creates the file if it doesn't exist, overwrites if it does.")]
    public string WriteFile(
        [Description("Absolute or relative path to the file")] string path,
        [Description("The text content to write")] string content)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(path, content);
            return $"ok: wrote {content.Length} chars to {path}";
        }
        catch (Exception ex)
        {
            return $"error: {ex.Message}";
        }
    }

    [Description("List files and directories at the given path.")]
    public string ListDirectory(
        [Description("Directory path to list")] string path,
        [Description("Search pattern (default: *)")] string pattern = "*")
    {
        try
        {
            if (!Directory.Exists(path))
                return $"error: directory not found: {path}";

            var dirs = Directory.GetDirectories(path, pattern)
                .Select(d => $"[dir]  {Path.GetFileName(d)}/");
            var files = Directory.GetFiles(path, pattern)
                .Select(f =>
                {
                    var info = new FileInfo(f);
                    return $"[file] {info.Name} ({info.Length} bytes)";
                });

            var entries = dirs.Concat(files).ToList();
            return entries.Count == 0
                ? "(empty directory)"
                : string.Join("\n", entries.Take(100));
        }
        catch (Exception ex)
        {
            return $"error: {ex.Message}";
        }
    }

    Task<IEnumerable<AITool>> ITools.GetToolsAsync(CancellationToken token)
    {
        return Task.FromResult<IEnumerable<AITool>>([
            AIFunctionFactory.Create(this.ReadFile),
            AIFunctionFactory.Create(this.WriteFile),
            AIFunctionFactory.Create(this.ListDirectory)
        ]);
    }
}
