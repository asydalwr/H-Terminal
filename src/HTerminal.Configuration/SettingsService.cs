// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text.Json;
using HTerminal.Core;
using HTerminal.Core.Models;

namespace HTerminal.Configuration;

public sealed class SettingsService
{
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
            if (File.Exists(SettingsFilePath))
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
            // Fall back to safe defaults if settings file is corrupted
        }

        var defaults = CreateDefaultSettings();
        EnsureDefaults(defaults);
        return defaults;
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        EnsureDefaults(settings);
        Directory.CreateDirectory(SettingsDirectory);

        string tempPath = SettingsFilePath + ".tmp";
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, SettingsFilePath, overwrite: true);
    }

    public void ExportSettings(AppSettings settings, string destinationPath)
    {
        EnsureDefaults(settings);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(destinationPath, json);
    }

    public AppSettings ImportSettings(string sourcePath)
    {
        string json = File.ReadAllText(sourcePath);
        var imported = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
            ?? throw new InvalidDataException("Invalid H-Terminal settings JSON.");
        EnsureDefaults(imported);
        Save(imported);
        return imported;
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
        new KeyBindingConfig { Action = "SplitVertical", Gesture = "Alt+Shift+Plus" },
        new KeyBindingConfig { Action = "SplitHorizontal", Gesture = "Alt+Shift+Minus" },
        new KeyBindingConfig { Action = "CommandPalette", Gesture = "Ctrl+Shift+P" },
        new KeyBindingConfig { Action = "Find", Gesture = "Ctrl+Shift+F" },
        new KeyBindingConfig { Action = "Copy", Gesture = "Ctrl+Shift+C" },
        new KeyBindingConfig { Action = "Paste", Gesture = "Ctrl+Shift+V" },
        new KeyBindingConfig { Action = "Settings", Gesture = "Ctrl+OemComma" },
        new KeyBindingConfig { Action = "ZoomIn", Gesture = "Ctrl+OemPlus" },
        new KeyBindingConfig { Action = "ZoomOut", Gesture = "Ctrl+OemMinus" },
        new KeyBindingConfig { Action = "ZoomReset", Gesture = "Ctrl+D0" },
        new KeyBindingConfig { Action = "ClearBuffer", Gesture = "Ctrl+Shift+L" }
    ];

    private static void EnsureDefaults(AppSettings settings)
    {
        settings.FontSize = Math.Clamp(settings.FontSize, 8.0, 48.0);
        settings.LineHeightMultiplier = Math.Clamp(settings.LineHeightMultiplier, 1.0, 2.0);
        settings.BackgroundOpacity = Math.Clamp(settings.BackgroundOpacity, 0.3, 1.0);
        settings.BackgroundImageOpacity = Math.Clamp(settings.BackgroundImageOpacity, 0.05, 0.9);
        settings.LargePasteThresholdChars = Math.Clamp(settings.LargePasteThresholdChars, 128, 100000);
        settings.ScrollbackLines = Math.Clamp(settings.ScrollbackLines, 500, 100000);

        if (string.IsNullOrWhiteSpace(settings.FontFamily))
            settings.FontFamily = "Cascadia Mono, Consolas, Segoe UI";
        if (string.IsNullOrWhiteSpace(settings.ArabicFallbackFontFamily))
            settings.ArabicFallbackFontFamily = "Courier New, Segoe UI, Tahoma";

        settings.Profiles ??= [];
        settings.CustomThemes ??= [];
        settings.KeyBindings ??= [];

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
