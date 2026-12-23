// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Globalization;

namespace HTerminal.Core.Models;

public enum ColorKind : byte
{
    Default = 0,
    Indexed16 = 1,
    Indexed256 = 2,
    Rgb = 3
}

public readonly record struct TerminalColor(ColorKind Kind, byte R, byte G, byte B, byte Index = 0)
{
    public static TerminalColor Default => new(ColorKind.Default, 0, 0, 0, 0);

    public static TerminalColor FromIndexed16(byte index) =>
        new(ColorKind.Indexed16, 0, 0, 0, (byte)(index & 0x0F));

    public static TerminalColor FromIndexed256(byte index) =>
        new(ColorKind.Indexed256, 0, 0, 0, index);

    public static TerminalColor FromRgb(byte r, byte g, byte b) =>
        new(ColorKind.Rgb, r, g, b, 0);

    public static TerminalColor FromHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return Default;

        var span = hex.AsSpan().Trim();
        if (span.StartsWith("#"))
            span = span[1..];

        if (span.Length == 3 &&
            byte.TryParse($"{span[0]}{span[0]}", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var sr) &&
            byte.TryParse($"{span[1]}{span[1]}", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var sg) &&
            byte.TryParse($"{span[2]}{span[2]}", NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var sb))
        {
            return FromRgb(sr, sg, sb);
        }

        if ((span.Length == 6 || span.Length == 8) &&
            byte.TryParse(span[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return FromRgb(r, g, b);
        }

        return Default;
    }

    public (byte R, byte G, byte B) Resolve(ColorPalette palette, bool isForeground)
    {
        return Kind switch
        {
            ColorKind.Default => isForeground ? palette.Foreground : palette.Background,
            ColorKind.Indexed16 => ResolveAnsi16(Index & 0x0F, palette),
            ColorKind.Indexed256 => Resolve256(Index, palette),
            ColorKind.Rgb => (R, G, B),
            _ => isForeground ? palette.Foreground : palette.Background
        };
    }

    private static (byte R, byte G, byte B) ResolveAnsi16(int index, ColorPalette palette)
    {
        if (palette.Ansi16 is { Length: > 0 } ansi && (uint)index < (uint)ansi.Length)
            return ansi[index];
        return palette.Foreground;
    }

    private static (byte R, byte G, byte B) Resolve256(byte index, ColorPalette palette)
    {
        if (index < 16)
            return ResolveAnsi16(index, palette);

        if (index >= 232)
        {
            byte gray = (byte)(8 + (index - 232) * 10);
            return (gray, gray, gray);
        }

        int n = index - 16;
        int b = n % 6;
        int g = (n / 6) % 6;
        int r = n / 36;
        return (CubeLevel(r), CubeLevel(g), CubeLevel(b));
    }

    private static byte CubeLevel(int v) => v == 0 ? (byte)0 : (byte)(55 + v * 40);
}

public sealed class ColorPalette
{
    public (byte R, byte G, byte B) Foreground { get; init; } = (232, 236, 242);
    public (byte R, byte G, byte B) Background { get; init; } = (18, 20, 26);
    public (byte R, byte G, byte B) Cursor { get; init; } = (96, 165, 250);
    public (byte R, byte G, byte B) Selection { get; init; } = (59, 130, 246);

    public (byte R, byte G, byte B)[] Ansi16 { get; init; } =
    [
        (24, 24, 30),    // 0 Black
        (239, 68, 68),   // 1 Red
        (34, 197, 94),   // 2 Green
        (234, 179, 8),   // 3 Yellow
        (59, 130, 246),  // 4 Blue
        (168, 85, 247),  // 5 Magenta
        (6, 182, 212),   // 6 Cyan
        (226, 232, 240), // 7 White
        (100, 116, 139), // 8 Bright Black
        (248, 113, 113), // 9 Bright Red
        (74, 222, 128),  // 10 Bright Green
        (250, 204, 21),  // 11 Bright Yellow
        (96, 165, 250),  // 12 Bright Blue
        (192, 132, 252), // 13 Bright Magenta
        (34, 211, 238),  // 14 Bright Cyan
        (248, 250, 252)  // 15 Bright White
    ];
}
