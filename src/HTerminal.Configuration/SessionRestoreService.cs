// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text.Json;
using HTerminal.Core;

namespace HTerminal.Configuration;

public sealed class SavedPaneState
{
    public bool IsLeaf { get; set; } = true;
    public string ProfileId { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = OperatingSystem.IsWindows() ? "%USERPROFILE%" : "$HOME";
    public string SplitOrientation { get; set; } = "Horizontal";
    public double SplitRatio { get; set; } = 0.5;
    public SavedPaneState? FirstChild { get; set; }
    public SavedPaneState? SecondChild { get; set; }
}

public sealed class SavedTabState
{
    public string Title { get; set; } = string.Empty;
    public string ProfileId { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = OperatingSystem.IsWindows() ? "%USERPROFILE%" : "$HOME";
    public bool IsPinned { get; set; }
    public SavedPaneState? RootPane { get; set; }
}

public sealed class SavedSessionSnapshot
{
    public DateTimeOffset SavedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public int ActiveTabIndex { get; set; }
    public List<SavedTabState> Tabs { get; set; } = [];
}

public sealed class SessionRestoreService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly object FileLock = new();
    private readonly string _filePath;

    public SessionRestoreService(string? directory = null)
    {
        string dir = directory ?? AppPaths.GetDataDirectory();
        _filePath = Path.Combine(dir, "session.json");
    }

    public void Save(SavedSessionSnapshot snapshot)
    {
        if (snapshot is null) return;
        SanitizeSnapshot(snapshot);

        string tmp = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
                AppPaths.RestrictDirectoryPermissionsToUser(dir);
            }

            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            lock (FileLock)
            {
                if (AppPaths.IsSymlinkOrReparsePoint(_filePath))
                    return;
                File.WriteAllText(tmp, json);
                AppPaths.RestrictFilePermissionsToUser(tmp);
                File.Move(tmp, _filePath, overwrite: true);
                AppPaths.RestrictFilePermissionsToUser(_filePath);
            }
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    public SavedSessionSnapshot? Load()
    {
        try
        {
            if (!File.Exists(_filePath) || AppPaths.IsSymlinkOrReparsePoint(_filePath))
                return null;
            var snapshot = JsonSerializer.Deserialize<SavedSessionSnapshot>(File.ReadAllText(_filePath), JsonOptions);
            if (snapshot is null) return null;
            SanitizeSnapshot(snapshot);
            return snapshot;
        }
        catch
        {
            return null;
        }
    }

    private static void SanitizeSnapshot(SavedSessionSnapshot snapshot)
    {
        snapshot.Tabs = (snapshot.Tabs ?? []).Where(t => t is not null).ToList();
        if (snapshot.Tabs.Count == 0)
            snapshot.ActiveTabIndex = 0;
        else
            snapshot.ActiveTabIndex = Math.Clamp(snapshot.ActiveTabIndex, 0, snapshot.Tabs.Count - 1);

        foreach (var tab in snapshot.Tabs)
            SanitizePane(tab.RootPane);
    }

    private static void SanitizePane(SavedPaneState? pane)
    {
        if (pane is null) return;
        pane.SplitRatio = double.IsFinite(pane.SplitRatio) ? Math.Clamp(pane.SplitRatio, 0.1, 0.9) : 0.5;
        SanitizePane(pane.FirstChild);
        SanitizePane(pane.SecondChild);
    }
}
