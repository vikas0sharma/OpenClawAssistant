using System.Collections.Concurrent;
using System.ComponentModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using OpenClawAssistant.Core.Messaging;

namespace OpenClawAssistant.Agent.Tools;

/// <summary>
/// Cron/scheduled task tools.
/// Maps to OpenClaw's cron + wakeups automation system.
///
/// CronTools knows nothing about messaging, channels, or routing.
/// When a job triggers it enqueues a <see cref="ProactiveMessage"/> on the
/// <see cref="ProactiveMessageQueue"/>. ChannelRouter drains the queue and
/// routes the instruction through the normal session → agent → channel pipeline.
/// </summary>
public sealed class CronTools : ITools, IDisposable
{
    private readonly ConcurrentDictionary<string, CronEntry> _jobs = new();
    private readonly ProactiveMessageQueue _messageQueue;
    private readonly ILogger<CronTools> _logger;

    public CronTools(ProactiveMessageQueue messageQueue, ILogger<CronTools> logger)
    {
        _messageQueue = messageQueue;
        _logger = logger;
    }

    [Description("Schedule a recurring task that will send reminders or execute instructions on a timer. The instruction will be run through the AI agent and the response sent back to you.")]
    public string ScheduleJob(
        [Description("Human-readable name for the job")] string name,
        [Description("Interval in seconds between executions")] int intervalSeconds,
        [Description("The message/instruction to execute on each trigger")] string instruction)
    {
        var sessionData = SessionContext.Current;
        if (sessionData is null)
        {
            _logger.LogWarning("Cannot schedule job — no active session context");
            return "Error: cannot schedule a job outside of an active session.";
        }

        var capturedSessionKey = sessionData.SessionKey;

        var id = Guid.NewGuid().ToString("N")[..8];
        var entry = new CronEntry
        {
            Id = id,
            Name = name,
            IntervalSeconds = intervalSeconds,
            Instruction = instruction,
            SessionKey = capturedSessionKey,
            CreatedAt = DateTimeOffset.UtcNow
        };

        entry.Timer = new Timer(
            _ => _ = FireJobTriggeredAsync(entry),
            null,
            TimeSpan.FromSeconds(intervalSeconds),
            TimeSpan.FromSeconds(intervalSeconds));

        _jobs[id] = entry;
        _logger.LogInformation(
            "Scheduled cron job '{Name}' ({Id}) every {Interval}s for session '{Session}'",
            name, id, intervalSeconds, capturedSessionKey);

        return $"Scheduled job '{name}' (id: {id}) every {intervalSeconds}s. I'll send you a message each time it triggers.";
    }

    [Description("Schedule a one-time reminder that fires once after a delay. The instruction will be run through the AI agent and the response sent back to you.")]
    public string ScheduleOnce(
        [Description("Human-readable name for the reminder")] string name,
        [Description("Delay in seconds before the reminder fires")] int delaySeconds,
        [Description("The message/instruction to execute when the reminder fires")] string instruction)
    {
        var sessionData = SessionContext.Current;
        if (sessionData is null)
        {
            _logger.LogWarning("Cannot schedule reminder — no active session context");
            return "Error: cannot schedule a reminder outside of an active session.";
        }

        var capturedSessionKey = sessionData.SessionKey;

        var id = Guid.NewGuid().ToString("N")[..8];
        var entry = new CronEntry
        {
            Id = id,
            Name = name,
            IntervalSeconds = 0,
            Instruction = instruction,
            SessionKey = capturedSessionKey,
            IsOneShot = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        entry.Timer = new Timer(
            _ => _ = FireJobTriggeredAsync(entry),
            null,
            TimeSpan.FromSeconds(delaySeconds),
            Timeout.InfiniteTimeSpan);

        _jobs[id] = entry;
        _logger.LogInformation(
            "Scheduled one-time reminder '{Name}' ({Id}) in {Delay}s for session '{Session}'",
            name, id, delaySeconds, capturedSessionKey);

        return $"Reminder '{name}' (id: {id}) set for {delaySeconds}s from now. I'll message you when it fires.";
    }

    [Description("List all scheduled cron jobs and reminders.")]
    public string ListJobs()
    {
        if (_jobs.IsEmpty)
            return "No scheduled jobs.";

        return string.Join("\n", _jobs.Values.Select(j =>
        {
            var type = j.IsOneShot ? "once" : $"every {j.IntervalSeconds}s";
            return $"- [{j.Id}] {j.Name}: {type}, triggered {j.TriggerCount}x, " +
                   $"last: {j.LastTriggeredAt?.ToString("HH:mm:ss") ?? "never"}, " +
                   $"session: {j.SessionKey}";
        }));
    }

    [Description("Cancel a scheduled cron job or reminder by its ID.")]
    public string CancelJob(
        [Description("The job ID to cancel")] string jobId)
    {
        if (_jobs.TryRemove(jobId, out var entry))
        {
            entry.Timer?.Dispose();
            return $"Cancelled job '{entry.Name}' ({jobId}).";
        }

        return $"Job '{jobId}' not found.";
    }

    private async Task FireJobTriggeredAsync(CronEntry entry)
    {
        entry.LastTriggeredAt = DateTimeOffset.UtcNow;
        entry.TriggerCount++;

        _logger.LogInformation(
            "Cron job '{Name}' ({Id}) triggered (count: {Count}), session '{Session}'",
            entry.Name, entry.Id, entry.TriggerCount, entry.SessionKey);

        try
        {
            await _messageQueue.EnqueueAsync(new ProactiveMessage
            {
                SessionKey = entry.SessionKey,
                Content = entry.Instruction,
                RunThroughAgent = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to enqueue cron job '{Name}' ({Id})",
                entry.Name, entry.Id);
        }

        if (entry.IsOneShot)
        {
            _jobs.TryRemove(entry.Id, out _);
            entry.Timer?.Dispose();
            _logger.LogInformation("One-time reminder '{Name}' ({Id}) completed and removed", entry.Name, entry.Id);
        }
    }

    public void Dispose()
    {
        foreach (var entry in _jobs.Values)
            entry.Timer?.Dispose();

        _jobs.Clear();
    }

    Task<IEnumerable<AITool>> ITools.GetToolsAsync(CancellationToken token)
    {
        return Task.FromResult<IEnumerable<AITool>>(
        [
            AIFunctionFactory.Create(this.ScheduleJob),
            AIFunctionFactory.Create(this.ScheduleOnce),
            AIFunctionFactory.Create(this.ListJobs),
            AIFunctionFactory.Create(this.CancelJob)
        ]);
    }

    private sealed class CronEntry
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required int IntervalSeconds { get; init; }
        public required string Instruction { get; init; }
        public required string SessionKey { get; init; }
        public required DateTimeOffset CreatedAt { get; init; }
        public bool IsOneShot { get; init; }
        public DateTimeOffset? LastTriggeredAt { get; set; }
        public int TriggerCount { get; set; }
        public Timer? Timer { get; set; }
    }
}
