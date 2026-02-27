using OpenClawAssistant.Agent.Storage;

namespace OpenClawAssistant.Agent;

/// <summary>
/// Loads prompt files from the workspace directory and builds
/// the combined system instructions for the agent.
/// Maps to OpenClaw's workspace prompt injection:
///   ~/.openclaw/workspace/AGENTS.md  — agent behavior/instructions
///   ~/.openclaw/workspace/SOUL.md    — personality/identity
///   ~/.openclaw/workspace/TOOLS.md   — tool usage guidance
/// </summary>
public static class WorkspacePromptLoader
{
    private static readonly string[] PromptFiles = ["AGENTS.md", "SOUL.md", "TOOLS.md"];

    /// <summary>
    /// Build the full system instructions by combining the base instructions
    /// with any prompt files found in the workspace prompts directory.
    /// </summary>
    public static string BuildInstructions(string baseInstructions)
    {
        var parts = new List<string> { baseInstructions };

        foreach (var fileName in PromptFiles)
        {
            var filePath = Path.Combine(WorkspacePaths.Prompts, fileName);
            if (File.Exists(filePath))
            {
                var content = File.ReadAllText(filePath).Trim();
                if (content.Length > 0)
                {
                    parts.Add($"# {Path.GetFileNameWithoutExtension(fileName)}\n{content}");
                }
            }
        }

        return string.Join("\n\n", parts);
    }
}
