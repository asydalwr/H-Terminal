// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text.Json;
using System.Text.RegularExpressions;
using HTerminal.Core;
using HTerminal.Core.Models;

namespace HTerminal.Configuration;

/// <summary>
/// Local-only command history and suggestion engine.
/// Never transmits commands over the network and never auto-executes suggestions.
/// </summary>
public sealed partial class HistoryService
{
    private const int MaxEntries = 2000;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private readonly string _filePath;
    private readonly List<CommandHistoryEntry> _entries = [];
    private readonly object _lock = new();

    [GeneratedRegex(@"(?:^|\s)(?:-p|--password|--passwd|--token|--api[-_]?key|--secret|-u)\s+\S+", RegexOptions.IgnoreCase)]
    private static partial Regex SensitiveFlagRegex();

    [GeneratedRegex(@"://[^/\s:@]+:[^/\s@]+@", RegexOptions.IgnoreCase)]
    private static partial Regex UrlCredsRegex();

    public HistoryService(string? directory = null)
    {
        string dir = directory ?? AppPaths.GetDataDirectory();
        _filePath = Path.Combine(dir, "history.json");
        Load();
    }

    public void RecordCommand(string command, string profileId)
    {
        if (string.IsNullOrWhiteSpace(command))
            return;

        string trimmed = command.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || LooksSensitive(trimmed))
            return;

        string json;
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
                while (_entries.Count > MaxEntries)
                {
                    // Evict least-recently-used / lowest-count entry rather than blindly removing index 0.
                    int evictIdx = 0;
                    for (int i = 1; i < _entries.Count; i++)
                    {
                        if (_entries[i].UseCount < _entries[evictIdx].UseCount ||
                            (_entries[i].UseCount == _entries[evictIdx].UseCount &&
                             _entries[i].TimestampUtc < _entries[evictIdx].TimestampUtc))
                        {
                            evictIdx = i;
                        }
                    }
                    _entries.RemoveAt(evictIdx);
                }
            }
            json = JsonSerializer.Serialize(_entries, JsonOptions);
        }

        SaveAtomic(json);
    }

    public IReadOnlyList<string> GetSuggestions(string prefix, int maxResults = 6)
    {
        if (string.IsNullOrWhiteSpace(prefix))
            return Array.Empty<string>();

        lock (_lock)
        {
            return _entries
                .Where(e => !string.IsNullOrEmpty(e.Command) &&
                            e.Command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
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
        string json;
        lock (_lock)
        {
            _entries.Clear();
            json = "[]";
        }
        SaveAtomic(json);
    }

    private static bool LooksSensitive(string cmd)
    {
        if (UrlCredsRegex().IsMatch(cmd) || SensitiveFlagRegex().IsMatch(cmd))
            return true;

        string lower = cmd.ToLowerInvariant();
        return lower.Contains("password") ||
               lower.Contains("passwd") ||
               lower.Contains("secret") ||
               lower.Contains("apikey") ||
               lower.Contains("api_key") ||
               lower.Contains("api-key") ||
               lower.Contains("token=") ||
               lower.Contains("bearer ") ||
               lower.Contains("authorization:") ||
               lower.Contains("cookie:") ||
               lower.Contains("connectionstring") ||
               lower.Contains("database_url") ||
               lower.Contains("pwd=") ||
               lower.Contains("gh_token") ||
               lower.Contains("github_token") ||
               lower.Contains("npm_token") ||
               lower.Contains("aws_secret") ||
               lower.Contains("sshpass");
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_filePath) && !AppPaths.IsSymlinkOrReparsePoint(_filePath))
            {
                var list = JsonSerializer.Deserialize<List<CommandHistoryEntry>>(File.ReadAllText(_filePath));
                if (list is not null)
                {
                    var valid = list
                        .Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Command))
                        .OrderByDescending(e => e.TimestampUtc)
                        .Take(MaxEntries)
                        .Reverse();
                    _entries.AddRange(valid);
                }
            }
        }
        catch { }
    }

    private void SaveAtomic(string json)
    {
        string tmp = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
                AppPaths.RestrictDirectoryPermissionsToUser(dir);
            }
            if (AppPaths.IsSymlinkOrReparsePoint(_filePath))
                return;

            File.WriteAllText(tmp, json);
            AppPaths.RestrictFilePermissionsToUser(tmp);
            File.Move(tmp, _filePath, overwrite: true);
            AppPaths.RestrictFilePermissionsToUser(_filePath);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }
}
