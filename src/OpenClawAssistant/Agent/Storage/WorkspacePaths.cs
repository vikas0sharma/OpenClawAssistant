namespace OpenClawAssistant.Agent.Storage;

/// <summary>
/// Workspace directory structure.
/// Maps to OpenClaw's workspace layout:
///   ~/.openclaw/workspace/
///     ├── sessions/         ← persisted session files
///     ├── skills/           ← dynamic skill assemblies
///     └── prompts/          ← AGENTS.md, SOUL.md, etc.
/// </summary>
public static class WorkspacePaths
{
    private static string? _root;

    /// <summary>The workspace root directory.</summary>
    public static string Root => _root ??= GetDefaultRoot();

    /// <summary>Sessions directory (persisted AgentSession JSON files).</summary>
    public static string Sessions => Path.Combine(Root, "sessions");

    /// <summary>Skills directory (dynamic skill assemblies).</summary>
    public static string Skills => Path.Combine(Root, "skills");

    /// <summary>Prompts directory (AGENTS.md, SOUL.md, etc.).</summary>
    public static string Prompts => Path.Combine(Root, "prompts");

    /// <summary>Override the workspace root (for testing or custom config).</summary>
    public static void SetRoot(string path)
    {
        _root = path;
        EnsureDirectories();
    }

    /// <summary>Create all workspace directories if they don't exist.</summary>
    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Sessions);
        Directory.CreateDirectory(Skills);
        Directory.CreateDirectory(Prompts);
    }

    private static string GetDefaultRoot()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var root = Path.Combine(home, ".openclaw-assistant", "workspace");
        Directory.CreateDirectory(root);
        return root;
    }
}
