// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

namespace HTerminal.Core.Models;

public sealed class TerminalProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "PowerShell";
    public string CommandLine { get; set; } = "powershell.exe";
    public string Arguments { get; set; } = "-NoLogo";
    public string WorkingDirectory { get; set; } = "%USERPROFILE%";
    public string IconGlyph { get; set; } = "";
    public string? StartupCommand { get; set; }
    public string? ThemeId { get; set; }
    public Dictionary<string, string> EnvironmentVariables { get; set; } = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    public bool IsAutoDiscovered { get; set; }
    public bool IsDefault { get; set; }
}

public sealed class TerminalTheme
{
    public string Id { get; set; } = "dark-fluent";
    public string Name { get; set; } = "H-Terminal Dark";
    public bool IsDark { get; set; } = true;
    public string BackgroundHex { get; set; } = "#060A13";
    public string SurfaceHex { get; set; } = "#131C31";
    public string ChromeHex { get; set; } = "#0A0F1C";
    public string ForegroundHex { get; set; } = "#F8FAFC";
    public string MutedForegroundHex { get; set; } = "#94A3B8";
    public string AccentHex { get; set; } = "#38BDF8";
    public string BorderHex { get; set; } = "#1E293B";
    public string CursorHex { get; set; } = "#22D3EE";
    public string SelectionHex { get; set; } = "#1E3A5F";
    public string[] Ansi16Hex { get; set; } =
    [
        "#18181E", "#EF4444", "#22C55E", "#EAB308",
        "#3B82F6", "#A855F7", "#06B6D4", "#E2E8F0",
        "#64748B", "#F87171", "#4ADE80", "#FACC15",
        "#60A5FA", "#C084FC", "#22D3EE", "#F8FAFC"
    ];

    public TerminalTheme Clone() => new()
    {
        Id = Id,
        Name = Name,
        IsDark = IsDark,
        BackgroundHex = BackgroundHex,
        SurfaceHex = SurfaceHex,
        ChromeHex = ChromeHex,
        ForegroundHex = ForegroundHex,
        MutedForegroundHex = MutedForegroundHex,
        AccentHex = AccentHex,
        BorderHex = BorderHex,
        CursorHex = CursorHex,
        SelectionHex = SelectionHex,
        Ansi16Hex = Ansi16Hex is not null ? (string[])Ansi16Hex.Clone() : []
    };

    public ColorPalette ToPalette()
    {
        var fallback = new ColorPalette();
        var ansi = new (byte, byte, byte)[16];
        var srcAnsi = Ansi16Hex ?? [];
        for (int i = 0; i < 16; i++)
        {
            if (i < srcAnsi.Length)
            {
                var c = TerminalColor.FromHex(srcAnsi[i]);
                ansi[i] = c.Kind == ColorKind.Rgb ? (c.R, c.G, c.B) : fallback.Ansi16[i];
            }
            else
            {
                ansi[i] = fallback.Ansi16[i];
            }
        }

        var fg = TerminalColor.FromHex(ForegroundHex);
        var bg = TerminalColor.FromHex(BackgroundHex);
        var cur = TerminalColor.FromHex(CursorHex);
        var sel = TerminalColor.FromHex(SelectionHex);

        return new ColorPalette
        {
            Foreground = fg.Kind == ColorKind.Rgb ? (fg.R, fg.G, fg.B) : fallback.Foreground,
            Background = bg.Kind == ColorKind.Rgb ? (bg.R, bg.G, bg.B) : fallback.Background,
            Cursor = cur.Kind == ColorKind.Rgb ? (cur.R, cur.G, cur.B) : fallback.Cursor,
            Selection = sel.Kind == ColorKind.Rgb ? (sel.R, sel.G, sel.B) : fallback.Selection,
            Ansi16 = ansi
        };
    }
}

public sealed class KeyBindingConfig
{
    public string Action { get; set; } = string.Empty;
    public string Gesture { get; set; } = string.Empty;
}

public sealed class CommandHistoryEntry
{
    public string Command { get; set; } = string.Empty;
    public string ProfileId { get; set; } = string.Empty;
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
    public int UseCount { get; set; } = 1;
}

public enum BackdropMaterial
{
    None,
    Mica,
    MicaAlt,
    Acrylic
}

public enum CursorShape
{
    Bar,
    Block,
    Underline
}

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 2;
    public string ActiveThemeId { get; set; } = "oled-dark";
    public string DefaultProfileId { get; set; } = OperatingSystem.IsWindows() ? "pwsh-default" : "bash-default";
    public string FontFamily { get; set; } = OperatingSystem.IsWindows()
        ? "Cascadia Mono, JetBrains Mono, Consolas, Segoe UI"
        : "JetBrains Mono, DejaVu Sans Mono, Liberation Mono";
    public string ArabicFallbackFontFamily { get; set; } = OperatingSystem.IsWindows()
        ? "IBM Plex Sans Arabic, Segoe UI, Tahoma, Arial"
        : "IBM Plex Sans Arabic, Noto Sans Arabic, Noto Naskh Arabic, DejaVu Sans";
    public double FontSize { get; set; } = 14.0;
    public double LineHeightMultiplier { get; set; } = 1.3;
    public double BackgroundOpacity { get; set; } = 0.94;
    public string? BackgroundImagePath { get; set; }
    public double BackgroundImageOpacity { get; set; } = 0.25;
    public BackdropMaterial Backdrop { get; set; } = OperatingSystem.IsWindows() ? BackdropMaterial.Mica : BackdropMaterial.None;
    public CursorShape CursorShape { get; set; } = CursorShape.Bar;
    public bool CopyOnSelect { get; set; } = false;
    public bool WarnOnMultiLinePaste { get; set; } = true;
    public bool WarnOnLargePaste { get; set; } = true;
    public int LargePasteThresholdChars { get; set; } = 1024;
    public bool EnableArabicShaping { get; set; } = true;
    public bool EnableBidiLayout { get; set; } = true;
    public bool EnableClickableUrls { get; set; } = true;
    public bool EnableCommandSuggestions { get; set; } = true;
    public bool ShowQuickCommandBar { get; set; } = true;
    public bool RestoreSessionsOnStartup { get; set; } = true;
    public int ScrollbackLines { get; set; } = 10000;
    public bool TelemetryEnabled { get; set; } = false; // Strictly off by default
    public List<string> VisibleToolbarItems { get; set; } = ["Search", "Palette", "SplitV", "SplitH", "NewWindow", "Settings", "About"];
    public List<string> TrustedPluginHashes { get; set; } = [];
    public List<TerminalProfile> Profiles { get; set; } = [];
    public List<TerminalTheme> CustomThemes { get; set; } = [];
    public List<KeyBindingConfig> KeyBindings { get; set; } = [];
}
