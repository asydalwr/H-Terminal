// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text.Json;
using HTerminal.Core;
using HTerminal.Core.Models;

namespace HTerminal.Configuration;

/// <summary>
/// Local-only command history and suggestion engine.
/// Never transmits commands over the network and never auto-executes suggestions.
/// </summary>
public sealed class HistoryService
{
    private const int MaxEntries = 2000;
    private readonly string _filePath;
    private readonly List<CommandHistoryEntry> _entries = [];
    private readonly object _lock = new();

    public HistoryService(string? directory = null)
    {
        string dir = directory ?? AppPaths.GetDataDirectory();
        _filePath = Path.Combine(dir, "quick-history.json");
        Load();
    }

    public void RecordCommand(string command, string profileId)
    {
        string trimmed = command.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || LooksSensitive(trimmed))
            return;

        lock (_lock)
        {
            var existing = _entries.FirstOrDefault(e => string.Equals(e.Command, trimmed, StringComparison.Ordinal));
            if (existing is not null)
            {
                existing.UseCount++;
                existing.TimestampUtc = DateTimeOffset.UtcNow;
                existing.ProfileId = profileId;
            }
            else
            {
                _entries.Add(new CommandHistoryEntry
                {
                    Command = trimmed,
                    ProfileId = profileId,
                    TimestampUtc = DateTimeOffset.UtcNow,
                    UseCount = 1
                });
                if (_entries.Count > MaxEntries)
                    _entries.RemoveAt(0);
            }
            SaveInternal();
        }
    }

    public IReadOnlyList<string> GetSuggestions(string prefix, int maxResults = 6)
    {
        if (string.IsNullOrWhiteSpace(prefix))
            return Array.Empty<string>();

        lock (_lock)
        {
            return _entries
                .Where(e => e.Command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(e.Command, prefix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(e => e.UseCount)
                .ThenByDescending(e => e.TimestampUtc)
                .Take(maxResults)
                .Select(e => e.Command)
                .ToList();
        }
    }

    public IReadOnlyList<CommandHistoryEntry> GetRecent(int count = 50)
    {
        lock (_lock)
        {
            return _entries
                .OrderByDescending(e => e.TimestampUtc)
                .Take(count)
                .ToList();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
            // Legacy releases recorded raw input. Never read or migrate it.
            try { File.Delete(Path.Combine(Path.GetDirectoryName(_filePath)!, "history.json")); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            SaveInternal();
        }
    }

    private static bool LooksSensitive(string cmd)
    {
        string lower = cmd.ToLowerInvariant();
        return lower.Contains("password") ||
               lower.Contains("passwd") ||
               lower.Contains("secret") ||
               lower.Contains("apikey") ||
               lower.Contains("api_key") ||
               lower.Contains("token=") ||
               lower.Contains("bearer ") ||
               lower.Contains("authorization:") ||
               lower.Contains("connectionstring") ||
               lower.Contains("pwd=") ||
               lower.Contains("gh_token") ||
               lower.Contains("aws_secret");
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var list = JsonSerializer.Deserialize<List<CommandHistoryEntry>>(File.ReadAllText(_filePath));
                if (list is not null) _entries.AddRange(list);
            }
        }
        catch { }
    }

    private void SaveInternal()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            string tmp = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var options = new FileStreamOptions { Access = FileAccess.Write, Mode = FileMode.CreateNew };
                if (!OperatingSystem.IsWindows())
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using (var stream = new FileStream(tmp, options))
                    JsonSerializer.Serialize(stream, _entries);
                File.Move(tmp, _filePath, true);
            }
            finally { File.Delete(tmp); }
        }
        catch { }
    }
}
