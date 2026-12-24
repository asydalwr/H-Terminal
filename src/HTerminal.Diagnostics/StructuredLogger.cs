// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.InteropServices;
using System.Text;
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
/// Thread-safe local structured JSON-lines logger with bounded memory buffer,
/// log rotation (5 MB x 3 files), user-only POSIX permissions, and crash recovery reporting.
/// Never transmits logs over any network.
/// </summary>
public sealed class StructuredLogger
{
    private const int MaxBufferedEntries = 500;
    private const long MaxLogFileBytes = 5 * 1024 * 1024;
    private const int MaxRotatedFiles = 3;

    private readonly string _logDirectory;
    private readonly System.Collections.Concurrent.ConcurrentQueue<DiagnosticLogEntry> _recentEntries = new();
    private readonly object _fileLock = new();
    private readonly object _queueLock = new();

    public static StructuredLogger Default { get; } = new();

    public StructuredLogger(string? customDirectory = null)
    {
        _logDirectory = customDirectory ?? AppPaths.GetLogsDirectory();
    }

    public void LogDebug(string category, string message) => Write(LogLevel.Debug, category, message);
    public void LogInfo(string category, string message) => Write(LogLevel.Info, category, message);
    public void LogWarning(string category, string message) => Write(LogLevel.Warning, category, message);
    public void LogError(string category, string message, Exception? ex = null) =>
        Write(LogLevel.Error, category, message, ex?.ToString());

    public void RecordCrashRecovery(string context, Exception ex)
    {
        Write(LogLevel.Critical, context, ex.Message, ex.ToString());
        try
        {
            string safeContext = SanitizePlainText(context);
            string safeEx = SanitizePlainText(ex.ToString());
            string content = $"{DateTimeOffset.UtcNow:O} [{safeContext}]{Environment.NewLine}{safeEx}{Environment.NewLine}";
            lock (_fileLock)
            {
                EnsureSafeDirectory();
                string path = Path.Combine(_logDirectory, "last-error.log");
                if (AppPaths.IsSymlinkOrReparsePoint(path))
                    return;
                File.WriteAllText(path, content, Encoding.UTF8);
                AppPaths.RestrictFilePermissionsToUser(path);
            }
        }
        catch { }
    }

    public IReadOnlyList<DiagnosticLogEntry> GetRecentEntries() => _recentEntries.ToArray();

    public void Write(LogLevel level, string category, string message, string? exceptionDetail = null)
    {
        var now = DateTimeOffset.UtcNow;
        var entry = new DiagnosticLogEntry(
            now,
            level.ToString(),
            category,
            message,
            exceptionDetail);

        lock (_queueLock)
        {
            _recentEntries.Enqueue(entry);
            while (_recentEntries.Count > MaxBufferedEntries)
                _recentEntries.TryDequeue(out _);
        }

        try
        {
            string file = Path.Combine(_logDirectory, $"hterminal-{now:yyyyMMdd}.jsonl");
            string line = JsonSerializer.Serialize(entry) + Environment.NewLine;
            lock (_fileLock)
            {
                EnsureSafeDirectory();
                if (AppPaths.IsSymlinkOrReparsePoint(file))
                    return;

                RotateIfOversized(file);
                File.AppendAllText(file, line, Encoding.UTF8);
                AppPaths.RestrictFilePermissionsToUser(file);
            }
        }
        catch { }
    }

    private void EnsureSafeDirectory()
    {
        Directory.CreateDirectory(_logDirectory);
        AppPaths.RestrictDirectoryPermissionsToUser(_logDirectory);
    }

    private static void RotateIfOversized(string filePath)
    {
        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length < MaxLogFileBytes)
                return;

            for (int i = MaxRotatedFiles; i >= 1; i--)
            {
                string target = $"{filePath}.{i}";
                string prev = i == 1 ? filePath : $"{filePath}.{i - 1}";
                if (File.Exists(target))
                    File.Delete(target);
                if (File.Exists(prev) && !AppPaths.IsSymlinkOrReparsePoint(prev))
                    File.Move(prev, target);
            }
        }
        catch { }
    }

    private static string SanitizePlainText(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (c is '\n' or '\r' or '\t')
                sb.Append(c);
            else if (char.IsControl(c))
                sb.Append($"\\x{(int)c:X2}");
            else
                sb.Append(c);
        }
        return sb.ToString();
    }
}
