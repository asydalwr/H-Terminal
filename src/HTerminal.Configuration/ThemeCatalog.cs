// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using HTerminal.Core.Models;

namespace HTerminal.Configuration;

public static class ThemeCatalog
{
    public static IReadOnlyList<TerminalTheme> BuiltInThemes { get; } =
    [
        new TerminalTheme
        {
            Id = "oled-dark",
            Name = "H-Terminal OLED Dark (v2.0)",
            IsDark = true,
            BackgroundHex = "#060A13",
            SurfaceHex = "#131C31",
            ChromeHex = "#0A0F1C",
            ForegroundHex = "#F8FAFC",
            MutedForegroundHex = "#94A3B8",
            AccentHex = "#38BDF8",
            BorderHex = "#1E293B",
            CursorHex = "#22D3EE",
            SelectionHex = "#1E3A5F"
        },
        new TerminalTheme
        {
            Id = "dark-fluent",
            Name = "H-Terminal Dark (Fluent)",
            IsDark = true,
            BackgroundHex = "#12141A",
            SurfaceHex = "#1B1F2A",
            ChromeHex = "#0D0F14",
            ForegroundHex = "#E8ECF2",
            MutedForegroundHex = "#94A3B8",
            AccentHex = "#3B82F6",
            BorderHex = "#2A3142",
            CursorHex = "#60A5FA",
            SelectionHex = "#2563EB"
        },
        new TerminalTheme
        {
            Id = "oled-black",
            Name = "OLED Pure Black",
            IsDark = true,
            BackgroundHex = "#000000",
            SurfaceHex = "#0A0A0D",
            ChromeHex = "#000000",
            ForegroundHex = "#F1F5F9",
            MutedForegroundHex = "#8B95A5",
            AccentHex = "#06B6D4",
            BorderHex = "#1E222B",
            CursorHex = "#22D3EE",
            SelectionHex = "#0891B2"
        },
        new TerminalTheme
        {
            Id = "light-fluent",
            Name = "H-Terminal Light (Fluent)",
            IsDark = false,
            BackgroundHex = "#F8FAFC",
            SurfaceHex = "#FFFFFF",
            ChromeHex = "#E2E8F0",
            ForegroundHex = "#0F172A",
            MutedForegroundHex = "#475569",
            AccentHex = "#2563EB",
            BorderHex = "#CBD5E1",
            CursorHex = "#2563EB",
            SelectionHex = "#BFDBFE",
            Ansi16Hex =
            [
                "#0F172A", "#DC2626", "#16A34A", "#CA8A04",
                "#2563EB", "#9333EA", "#0891B2", "#475569",
                "#64748B", "#EF4444", "#22C55E", "#EAB308",
                "#3B82F6", "#A855F7", "#06B6D4", "#1E293B"
            ]
        },
        new TerminalTheme
        {
            Id = "arabic-midnight",
            Name = "Arabic Midnight Gold",
            IsDark = true,
            BackgroundHex = "#0F172A",
            SurfaceHex = "#1E293B",
            ChromeHex = "#090E1A",
            ForegroundHex = "#F8FAFC",
            MutedForegroundHex = "#94A3B8",
            AccentHex = "#F59E0B",
            BorderHex = "#334155",
            CursorHex = "#FBBF24",
            SelectionHex = "#B45309"
        }
    ];

    public static TerminalTheme ResolveTheme(AppSettings settings, string? themeId = null)
    {
        string targetId = string.IsNullOrWhiteSpace(themeId) ? settings.ActiveThemeId : themeId;
        var custom = settings.CustomThemes?.FirstOrDefault(t => t is not null && string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (custom is not null) return custom.Clone();

        var builtIn = BuiltInThemes.FirstOrDefault(t => string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase));
        return (builtIn ?? BuiltInThemes[0]).Clone();
    }
}
