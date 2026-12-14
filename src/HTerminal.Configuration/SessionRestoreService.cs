// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text.Json;
using HTerminal.Core;

namespace HTerminal.Configuration;

public sealed class SavedPaneState
{
    public bool IsLeaf { get; set; } = true;
    public string ProfileId { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = "%USERPROFILE%";
    public string SplitOrientation { get; set; } = "Horizontal";
    public double SplitRatio { get; set; } = 0.5;
    public SavedPaneState? FirstChild { get; set; }
    public SavedPaneState? SecondChild { get; set; }
}

public sealed class SavedTabState
{
    public string Title { get; set; } = string.Empty;
    public string ProfileId { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = "%USERPROFILE%";
    public bool IsPinned { get; set; }
    public SavedPaneState? RootPane { get; set; }
}

public sealed class SavedSessionSnapshot
{
    public List<SavedSessionSnapshot> AdditionalWindows { get; set; } = [];
    public DateTimeOffset SavedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public int ActiveTabIndex { get; set; }
    public List<SavedTabState> Tabs { get; set; } = [];
}

public sealed class SessionRestoreService
{
    private readonly string _filePath;
    private static readonly Dictionary<string, List<SavedSessionSnapshot>> Closed = new();

    // Called on the desktop dispatcher. The last window becomes the next primary.
    public void SaveWindow(SavedSessionSnapshot snapshot)
    {
        if (!Closed.TryGetValue(_filePath, out var previous))
            Closed[_filePath] = previous = new();
        if (snapshot.Tabs.Count == 0 && previous.Count > 0) return;
        snapshot.AdditionalWindows = previous.ToList();
        Save(snapshot);
        snapshot.AdditionalWindows = new();
        if (snapshot.Tabs.Count > 0) previous.Add(snapshot);
    }

    public SessionRestoreService(string? directory = null)
    {
        string dir = directory ?? AppPaths.GetDataDirectory();
        _filePath = Path.Combine(dir, "session.json");
    }

    public void Save(SavedSessionSnapshot snapshot)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            string tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, _filePath, overwrite: true);
        }
        catch { }
    }

    public SavedSessionSnapshot? Load()
    {
        try
        {
            if (!File.Exists(_filePath)) return null;
            return JsonSerializer.Deserialize<SavedSessionSnapshot>(File.ReadAllText(_filePath));
        }
        catch
        {
            return null;
        }
    }
}
