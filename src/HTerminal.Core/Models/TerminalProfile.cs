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
    public Dictionary<string, string> EnvironmentVariables { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsAutoDiscovered { get; set; }
    public bool IsDefault { get; set; }
}

public sealed class TerminalTheme
{
    public string Id { get; set; } = "dark-fluent";
    public string Name { get; set; } = "H-Terminal Dark";
    public bool IsDark { get; set; } = true;
    public string BackgroundHex { get; set; } = "#12141A";
    public string SurfaceHex { get; set; } = "#1B1F2A";
    public string ChromeHex { get; set; } = "#0E1015";
    public string ForegroundHex { get; set; } = "#E8ECF2";
    public string MutedForegroundHex { get; set; } = "#94A3B8";
    public string AccentHex { get; set; } = "#3B82F6";
    public string BorderHex { get; set; } = "#2A3142";
    public string CursorHex { get; set; } = "#60A5FA";
    public string SelectionHex { get; set; } = "#2563EB";
    public string[] Ansi16Hex { get; set; } =
    [
        "#18181E", "#EF4444", "#22C55E", "#EAB308",
        "#3B82F6", "#A855F7", "#06B6D4", "#E2E8F0",
        "#64748B", "#F87171", "#4ADE80", "#FACC15",
        "#60A5FA", "#C084FC", "#22D3EE", "#F8FAFC"
    ];

    public ColorPalette ToPalette()
    {
        var ansi = new (byte, byte, byte)[16];
        for (int i = 0; i < 16; i++)
        {
            var c = i < Ansi16Hex.Length ? TerminalColor.FromHex(Ansi16Hex[i]) : TerminalColor.FromRgb(200, 200, 200);
            ansi[i] = (c.R, c.G, c.B);
        }

        var fg = TerminalColor.FromHex(ForegroundHex);
        var bg = TerminalColor.FromHex(BackgroundHex);
        var cur = TerminalColor.FromHex(CursorHex);
        var sel = TerminalColor.FromHex(SelectionHex);

        return new ColorPalette
        {
            Foreground = (fg.R, fg.G, fg.B),
            Background = (bg.R, bg.G, bg.B),
            Cursor = (cur.R, cur.G, cur.B),
            Selection = (sel.R, sel.G, sel.B),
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
    public int SchemaVersion { get; set; } = 1;
    public string ActiveThemeId { get; set; } = "dark-fluent";
    public string DefaultProfileId { get; set; } = "pwsh-default";
    public string FontFamily { get; set; } = "Cascadia Mono, Consolas, Segoe UI";
    public string ArabicFallbackFontFamily { get; set; } = "Segoe UI, Tahoma, Arial";
    public double FontSize { get; set; } = 14.0;
    public double LineHeightMultiplier { get; set; } = 1.25;
    public double BackgroundOpacity { get; set; } = 0.94;
    public string? BackgroundImagePath { get; set; }
    public double BackgroundImageOpacity { get; set; } = 0.25;
    public BackdropMaterial Backdrop { get; set; } = BackdropMaterial.Mica;
    public CursorShape CursorShape { get; set; } = CursorShape.Bar;
    public bool CopyOnSelect { get; set; } = false;
    public bool WarnOnMultiLinePaste { get; set; } = true;
    public bool WarnOnLargePaste { get; set; } = true;
    public int LargePasteThresholdChars { get; set; } = 1024;
    public bool EnableArabicShaping { get; set; } = true;
    public bool EnableBidiLayout { get; set; } = true;
    public bool EnableClickableUrls { get; set; } = true;
    public bool EnableCommandSuggestions { get; set; } = true;
    public bool RestoreSessionsOnStartup { get; set; } = true;
    public int ScrollbackLines { get; set; } = 10000;
    public bool TelemetryEnabled { get; set; } = false; // Strictly off by default
    public List<string> VisibleToolbarItems { get; set; } = ["Search", "Palette", "SplitV", "SplitH", "NewWindow", "Settings", "About"];
    public List<TerminalProfile> Profiles { get; set; } = [];
    public List<TerminalTheme> CustomThemes { get; set; } = [];
    public List<KeyBindingConfig> KeyBindings { get; set; } = [];
}
