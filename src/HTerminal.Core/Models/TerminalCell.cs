// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

namespace HTerminal.Core.Models;

[Flags]
public enum CellAttributes : ushort
{
    None = 0,
    Bold = 1 << 0,
    Dim = 1 << 1,
    Italic = 1 << 2,
    Underline = 1 << 3,
    Blink = 1 << 4,
    Reverse = 1 << 5,
    Hidden = 1 << 6,
    Strikethrough = 1 << 7,
    DoubleUnderline = 1 << 8,
    WideContinuation = 1 << 9
}

/// <summary>
/// Represents a single logical terminal cell storing Unicode scalar/cluster data
/// without mutating or reversing logical text order.
/// </summary>
public struct TerminalCell
{
    public string Content;
    public TerminalColor Foreground;
    public TerminalColor Background;
    public CellAttributes Attributes;
    public int HyperlinkId;
    public byte Width;

    public static TerminalCell Empty => new()
    {
        Content = " ",
        Foreground = TerminalColor.Default,
        Background = TerminalColor.Default,
        Attributes = CellAttributes.None,
        HyperlinkId = 0,
        Width = 1
    };

    public static TerminalCell CreateContinuation(TerminalColor background, int hyperlinkId = 0) => new()
    {
        Content = string.Empty,
        Foreground = TerminalColor.Default,
        Background = background,
        Attributes = CellAttributes.WideContinuation,
        HyperlinkId = hyperlinkId,
        Width = 0
    };

    public readonly bool IsWideContinuation => (Attributes & CellAttributes.WideContinuation) != 0;

    public readonly bool IsEmpty =>
        (string.IsNullOrEmpty(Content) || Content == " ") &&
        Attributes == CellAttributes.None &&
        Foreground.Kind == ColorKind.Default &&
        Background.Kind == ColorKind.Default &&
        HyperlinkId == 0;
}

public readonly record struct TerminalCoordinate(int Row, int Column);

public readonly record struct TerminalSelection(TerminalCoordinate Start, TerminalCoordinate End)
{
    public bool IsEmpty => Start == End;

    public (TerminalCoordinate TopLeft, TerminalCoordinate BottomRight) Normalized()
    {
        if (Start.Row < End.Row || (Start.Row == End.Row && Start.Column <= End.Column))
            return (Start, End);
        return (End, Start);
    }
}
