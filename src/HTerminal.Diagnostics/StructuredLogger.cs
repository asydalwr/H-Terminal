// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Collections.Concurrent;
using System.Text.Json;
using HTerminal.Core;

namespace HTerminal.Diagnostics;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
    Critical
}

public sealed record DiagnosticLogEntry(
    DateTimeOffset TimestampUtc,
    string Level,
    string Category,
    string Message,
    string? ExceptionDetail = null);

/// <summary>
/// Thread-safe local structured JSON-lines logger with bounded memory buffer
/// and crash recovery reporting. Never transmits logs over any network.
/// </summary>
public sealed class StructuredLogger
{
    private const int MaxBufferedEntries = 500;
    private readonly string _logDirectory;
    private readonly ConcurrentQueue<DiagnosticLogEntry> _recentEntries = new();
    private readonly object _fileLock = new();

    public static StructuredLogger Default { get; } = new();

    public StructuredLogger(string? customDirectory = null)
    {
        _logDirectory = customDirectory ?? AppPaths.GetLogsDirectory();
    }

    public void LogInfo(string category, string message) => Write(LogLevel.Info, category, message);
    public void LogWarning(string category, string message) => Write(LogLevel.Warning, category, message);
    public void LogError(string category, string message, Exception? ex = null) =>
        Write(LogLevel.Error, category, message, ex?.ToString());

    public void RecordCrashRecovery(string context, Exception ex)
    {
        Write(LogLevel.Critical, context, ex.Message, ex.ToString());
        try
        {
            Directory.CreateDirectory(_logDirectory);
            File.WriteAllText(
                Path.Combine(_logDirectory, "last-error.log"),
                $"{DateTimeOffset.UtcNow:O} [{context}]{Environment.NewLine}{ex}");
        }
        catch { }
    }

    public IReadOnlyList<DiagnosticLogEntry> GetRecentEntries() => _recentEntries.ToArray();

    public void Write(LogLevel level, string category, string message, string? exceptionDetail = null)
    {
        var entry = new DiagnosticLogEntry(
            DateTimeOffset.UtcNow,
            level.ToString(),
            category,
            message,
            exceptionDetail);

        _recentEntries.Enqueue(entry);
        while (_recentEntries.Count > MaxBufferedEntries)
            _recentEntries.TryDequeue(out _);

        try
        {
            Directory.CreateDirectory(_logDirectory);
            string file = Path.Combine(_logDirectory, $"hterminal-{DateTime.UtcNow:yyyyMMdd}.jsonl");
            string line = JsonSerializer.Serialize(entry);
            lock (_fileLock)
            {
                File.AppendAllText(file, line + Environment.NewLine);
            }
        }
        catch { }
    }
}
