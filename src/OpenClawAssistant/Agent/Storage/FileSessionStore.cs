using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenClawAssistant.Core.Storage;

namespace OpenClawAssistant.Agent.Storage;

/// <summary>
/// File-based session store.
/// Maps to OpenClaw's disk-based session persistence under ~/.openclaw/workspace/.
/// Each session is stored as a JSON file in the sessions directory.
/// </summary>
public sealed class FileSessionStore : ISessionStore
{
    private readonly string _sessionsDir;
    private readonly ILogger<FileSessionStore> _logger;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    public FileSessionStore(string workspacePath, ILogger<FileSessionStore> logger)
    {
        _sessionsDir = Path.Combine(workspacePath, "sessions");
        Directory.CreateDirectory(_sessionsDir);
        _logger = logger;
    }

    public async Task SaveAsync(string sessionKey, StoredSession data)
    {
        var filePath = GetFilePath(sessionKey);
        var json = JsonSerializer.Serialize(data, _jsonOptions);
        await File.WriteAllTextAsync(filePath, json);
        _logger.LogDebug("Saved session '{SessionKey}' to {Path}", sessionKey, filePath);
    }

    public async Task<StoredSession?> LoadAsync(string sessionKey)
    {
        var filePath = GetFilePath(sessionKey);
        if (!File.Exists(filePath))
            return null;

        try
        {
            var json = await File.ReadAllTextAsync(filePath);
            return JsonSerializer.Deserialize<StoredSession>(json);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load session '{SessionKey}' from {Path}", sessionKey, filePath);
            return null;
        }
    }

    public Task DeleteAsync(string sessionKey)
    {
        var filePath = GetFilePath(sessionKey);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
            _logger.LogInformation("Deleted session file for '{SessionKey}'", sessionKey);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListKeysAsync()
    {
        if (!Directory.Exists(_sessionsDir))
            return Task.FromResult<IReadOnlyList<string>>([]);

        var keys = Directory.GetFiles(_sessionsDir, "*.json")
            .Select(f => UnescapeKey(Path.GetFileNameWithoutExtension(f)))
            .ToList();

        return Task.FromResult<IReadOnlyList<string>>(keys);
    }

    private string GetFilePath(string sessionKey) =>
        Path.Combine(_sessionsDir, EscapeKey(sessionKey) + ".json");

    private static string EscapeKey(string key) =>
        key.Replace(':', '_').Replace('/', '_').Replace('\\', '_');

    private static string UnescapeKey(string fileName) =>
        fileName.Replace('_', ':');
}
