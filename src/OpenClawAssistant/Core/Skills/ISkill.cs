using Microsoft.Extensions.AI;

namespace OpenClawAssistant.Core.Skills;

/// <summary>
/// A loadable skill that provides additional tools to the agent.
/// Maps to OpenClaw's skills platform (~/.openclaw/workspace/skills/).
/// Each skill bundles a set of related tools with metadata.
/// </summary>
public interface ISkill
{
    /// <summary>Unique skill name (e.g., "web-search", "github").</summary>
    string Name { get; }

    /// <summary>Human-readable description.</summary>
    string Description { get; }

    /// <summary>Whether this skill is currently enabled.</summary>
    bool Enabled { get; }

    /// <summary>Return the tools this skill provides.</summary>
    IReadOnlyList<AITool> GetTools();
}
