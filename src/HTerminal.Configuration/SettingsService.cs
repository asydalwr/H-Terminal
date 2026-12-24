// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text.Json;
using HTerminal.Core;
using HTerminal.Core.Models;

namespace HTerminal.Configuration;

public sealed class SettingsService
{
    private const long MaxImportBytes = 5 * 1024 * 1024;
    private static readonly object FileLock = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string SettingsDirectory { get; }
    public string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    public SettingsService(string? customDirectory = null)
    {
        SettingsDirectory = customDirectory ?? AppPaths.GetConfigDirectory();
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath) && !AppPaths.IsSymlinkOrReparsePoint(SettingsFilePath))
            {
                string json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    EnsureDefaults(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // Back up corrupt settings before falling back so user data is never silently lost.
            try
            {
                if (File.Exists(SettingsFilePath) && !AppPaths.IsSymlinkOrReparsePoint(SettingsFilePath))
                {
                    string backupPath = $"{SettingsFilePath}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}.bak";
                    File.Copy(SettingsFilePath, backupPath, overwrite: true);
                    AppPaths.RestrictFilePermissionsToUser(backupPath);
                }
            }
            catch { }
        }

        var defaults = CreateDefaultSettings();
        EnsureDefaults(defaults);
        return defaults;
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        EnsureDefaults(settings);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        WriteAtomic(SettingsFilePath, json);
    }

    public void ExportSettings(AppSettings settings, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ArgumentException("Destination path cannot be empty.", nameof(destinationPath));

        EnsureDefaults(settings);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        WriteAtomic(destinationPath, json);
    }

    public AppSettings ImportSettings(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            throw new FileNotFoundException("Settings file not found.", sourcePath);
        if (AppPaths.IsSymlinkOrReparsePoint(sourcePath))
            throw new InvalidDataException("Refusing to import settings from a symbolic link.");

        var info = new FileInfo(sourcePath);
        if (info.Length <= 0 || info.Length > MaxImportBytes)
            throw new InvalidDataException($"Settings file exceeds allowed size limit ({MaxImportBytes:N0} bytes).");

        string json = File.ReadAllText(sourcePath);
        var imported = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
            ?? throw new InvalidDataException("Invalid H-Terminal settings JSON.");

        EnsureDefaults(imported);
        SanitizeImportedSettings(imported);
        Save(imported);
        return imported;
    }

    private static void SanitizeImportedSettings(AppSettings imported)
    {
        // Strip potentially dangerous StartupCommand / malicious profiles and unsafe image paths on import.
        imported.Profiles = imported.Profiles
            .Where(p => p is not null && IsSafeImportedCommand(p.CommandLine) && IsSafeImportedPath(p.WorkingDirectory))
            .Select(p =>
            {
                p.StartupCommand = null; // Never auto-execute untrusted StartupCommand from imported JSON.
                return p;
            })
            .ToList();

        if (!string.IsNullOrWhiteSpace(imported.BackgroundImagePath) && !IsSafeImportedPath(imported.BackgroundImagePath))
            imported.BackgroundImagePath = null;

        // Never silently import trusted plugin hashes from an external JSON file.
        imported.TrustedPluginHashes.Clear();
    }

    private static bool IsSafeImportedCommand(string? cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;
        if (cmd.StartsWith(@"\\", StringComparison.Ordinal) || cmd.StartsWith("//", StringComparison.Ordinal))
            return false;
        return cmd.IndexOfAny(['|', '&', ';', '>', '<', '`', '\r', '\n', '\0']) < 0
               && !cmd.Contains("$(", StringComparison.Ordinal);
    }

    private static bool IsSafeImportedPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            return false;
        return path.IndexOfAny(['|', '&', ';', '>', '<', '`', '\r', '\n', '\0']) < 0
               && !path.Contains("$(", StringComparison.Ordinal);
    }

    private static void WriteAtomic(string destinationPath, string contents)
    {
        string? dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            AppPaths.RestrictDirectoryPermissionsToUser(dir);
        }

        string tempPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp";
        lock (FileLock)
        {
            try
            {
                File.WriteAllText(tempPath, contents);
                AppPaths.RestrictFilePermissionsToUser(tempPath);
                File.Move(tempPath, destinationPath, overwrite: true);
                AppPaths.RestrictFilePermissionsToUser(destinationPath);
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }
    }

    public static AppSettings Clone(AppSettings source)
    {
        string json = JsonSerializer.Serialize(source, JsonOptions);
        var copy = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? CreateDefaultSettings();
        EnsureDefaults(copy);
        return copy;
    }

    public static AppSettings CreateDefaultSettings()
    {
        var settings = new AppSettings();
        EnsureDefaults(settings);
        return settings;
    }

    public static List<KeyBindingConfig> CreateDefaultKeyBindings() =>
    [
        new KeyBindingConfig { Action = "NewTab", Gesture = "Ctrl+Shift+T" },
        new KeyBindingConfig { Action = "ClosePane", Gesture = "Ctrl+Shift+W" },
        new KeyBindingConfig { Action = "NextTab", Gesture = "Ctrl+Tab" },
        new KeyBindingConfig { Action = "PreviousTab", Gesture = "Ctrl+Shift+Tab" },
        new KeyBindingConfig { Action = "SplitVertical", Gesture = "Alt+Shift+D" },
        new KeyBindingConfig { Action = "SplitHorizontal", Gesture = "Alt+Shift+E" },
        new KeyBindingConfig { Action = "CommandPalette", Gesture = "Ctrl+Shift+P" },
        new KeyBindingConfig { Action = "Find", Gesture = "Ctrl+Shift+F" },
        new KeyBindingConfig { Action = "Copy", Gesture = "Ctrl+Shift+C" },
        new KeyBindingConfig { Action = "Paste", Gesture = "Ctrl+Shift+V" },
        new KeyBindingConfig { Action = "Settings", Gesture = "Ctrl+," },
        new KeyBindingConfig { Action = "ZoomIn", Gesture = "Ctrl+Plus" },
        new KeyBindingConfig { Action = "ZoomOut", Gesture = "Ctrl+Minus" },
        new KeyBindingConfig { Action = "ZoomReset", Gesture = "Ctrl+0" },
        new KeyBindingConfig { Action = "ClearBuffer", Gesture = "Ctrl+Shift+L" }
    ];

    private static double SafeClamp(double value, double min, double max, double fallback)
        => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    private static void EnsureDefaults(AppSettings settings)
    {
        settings.FontSize = SafeClamp(settings.FontSize, 8.0, 48.0, 14.0);
        settings.LineHeightMultiplier = SafeClamp(settings.LineHeightMultiplier, 1.0, 2.0, 1.3);
        settings.BackgroundOpacity = SafeClamp(settings.BackgroundOpacity, 0.3, 1.0, 0.94);
        settings.BackgroundImageOpacity = SafeClamp(settings.BackgroundImageOpacity, 0.05, 0.9, 0.25);
        settings.LargePasteThresholdChars = Math.Clamp(settings.LargePasteThresholdChars, 128, 100000);
        settings.ScrollbackLines = Math.Clamp(settings.ScrollbackLines, 500, 100000);

        if (string.IsNullOrWhiteSpace(settings.FontFamily))
        {
            settings.FontFamily = OperatingSystem.IsWindows()
                ? "Cascadia Mono, JetBrains Mono, Consolas, Segoe UI"
                : "JetBrains Mono, DejaVu Sans Mono, Liberation Mono";
        }
        if (string.IsNullOrWhiteSpace(settings.ArabicFallbackFontFamily))
        {
            settings.ArabicFallbackFontFamily = OperatingSystem.IsWindows()
                ? "IBM Plex Sans Arabic, Segoe UI, Tahoma, Arial"
                : "IBM Plex Sans Arabic, Noto Sans Arabic, Noto Naskh Arabic, DejaVu Sans";
        }

        settings.VisibleToolbarItems ??= ["Search", "Palette", "SplitV", "SplitH", "NewWindow", "Settings", "About"];
        settings.TrustedPluginHashes ??= [];
        settings.Profiles = (settings.Profiles ?? []).Where(p => p is not null).ToList();
        settings.CustomThemes = (settings.CustomThemes ?? []).Where(t => t is not null).ToList();
        settings.KeyBindings = (settings.KeyBindings ?? []).Where(k => k is not null && !string.IsNullOrWhiteSpace(k.Action)).ToList();

        var defaults = CreateDefaultKeyBindings();
        if (settings.KeyBindings.Count == 0)
        {
            settings.KeyBindings = defaults;
        }
        else
        {
            foreach (var def in defaults)
            {
                if (!settings.KeyBindings.Any(k => string.Equals(k.Action, def.Action, StringComparison.OrdinalIgnoreCase)))
                    settings.KeyBindings.Add(def);
            }
        }
    }
}
