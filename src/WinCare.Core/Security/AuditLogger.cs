using System.Collections.Concurrent;
using System.Text.Json;
using WinCare.Core.Models;

namespace WinCare.Core.Security;

/// <summary>
/// Local-only structured audit log storing every system modification transparently
/// in %LOCALAPPDATA%\WinCareStudio\logs\audit.jsonl.
/// </summary>
public sealed class AuditLogger
{
    private readonly string _logFilePath;
    private readonly ConcurrentQueue<AuditEntry> _recent = new();
    private readonly object _fileLock = new();
    private const int MaxInMemoryEntries = 200;

    public AuditLogger(string? customDirectory = null)
    {
        var baseDir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinCareStudio",
            "logs");

        Directory.CreateDirectory(baseDir);
        _logFilePath = Path.Combine(baseDir, "audit.jsonl");
        LoadRecentTail();
    }

    public AuditEntry Record(string category, string action, bool success, string details, string severity = "info")
    {
        var entry = new AuditEntry(
            Id: Guid.NewGuid().ToString("N")[..10],
            Timestamp: DateTimeOffset.UtcNow,
            Category: category,
            Action: action,
            Severity: severity,
            Success: success,
            Details: details);

        _recent.Enqueue(entry);
        while (_recent.Count > MaxInMemoryEntries && _recent.TryDequeue(out _)) { }

        try
        {
            var line = JsonSerializer.Serialize(entry);
            lock (_fileLock)
            {
                File.AppendAllText(_logFilePath, line + Environment.NewLine);
            }
        }
        catch
        {
            // Logging must never crash primary workflows
        }

        return entry;
    }

    public IReadOnlyList<AuditEntry> GetRecent(int limit = 80) =>
        _recent.Reverse().Take(Math.Clamp(limit, 1, MaxInMemoryEntries)).ToList();

    public string LogFilePath => _logFilePath;

    private void LoadRecentTail()
    {
        try
        {
            if (!File.Exists(_logFilePath)) return;
            var lines = File.ReadLines(_logFilePath).TakeLast(MaxInMemoryEntries);
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var entry = JsonSerializer.Deserialize<AuditEntry>(line);
                if (entry != null) _recent.Enqueue(entry);
            }
        }
        catch
        {
            // Ignore malformed legacy log lines
        }
    }
}
