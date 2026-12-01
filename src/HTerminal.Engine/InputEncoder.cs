// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;

namespace HTerminal.Engine;

public enum TerminalKey
{
    Enter,
    Backspace,
    Tab,
    Escape,
    Up,
    Down,
    Right,
    Left,
    Home,
    End,
    Insert,
    Delete,
    PageUp,
    PageDown,
    Break,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12
}

[Flags]
public enum TerminalModifiers
{
    None = 0,
    Shift = 1,
    Alt = 2,
    Control = 4
}

/// <summary>
/// Encodes keyboard input, mouse reports, and pasted text into VT sequences and UTF-8 bytes.
/// Strictly preserves logical Arabic text without reversing or altering commands.
/// </summary>
public static class InputEncoder
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static byte[] EncodeText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return Array.Empty<byte>();
        return Utf8NoBom.GetBytes(text);
    }

    public static byte[] EncodePaste(string pastedText, bool bracketedPasteEnabled)
    {
        if (string.IsNullOrEmpty(pastedText))
            return Array.Empty<byte>();

        // Normalize CRLF/LF -> CR for terminal shells while keeping exact Arabic logical order
        string normalized = pastedText.Replace("\r\n", "\r").Replace("\n", "\r");
        if (!bracketedPasteEnabled)
            return Utf8NoBom.GetBytes(normalized);

        return Utf8NoBom.GetBytes($"\x1b[200~{normalized}\x1b[201~");
    }

    public static byte[] EncodeControlChar(char asciiLetter)
    {
        char upper = char.ToUpperInvariant(asciiLetter);
        if (upper >= 'A' && upper <= 'Z')
            return [(byte)(upper - 'A' + 1)];
        return Array.Empty<byte>();
    }

    public static byte[] EncodeSpecialKey(TerminalKey key, TerminalModifiers mods, bool applicationCursorKeys)
    {
        int xtermMod = GetXtermModifierParam(mods);

        if (key == TerminalKey.Break)
            return [0x03]; // Interrupt signal (ETX) for ConPTY processes

        string seq = key switch
        {
            TerminalKey.Enter => (mods & TerminalModifiers.Alt) != 0 ? "\x1b\r" : "\r",
            TerminalKey.Backspace => (mods & TerminalModifiers.Alt) != 0
                ? "\x1b\x7f"
                : ((mods & TerminalModifiers.Control) != 0 ? "\x08" : "\x7f"),
            TerminalKey.Tab => (mods & TerminalModifiers.Shift) != 0 ? "\x1b[Z" : "\t",
            TerminalKey.Escape => "\x1b",
            TerminalKey.Up => FormatCursorOrHomeEnd('A', xtermMod, applicationCursorKeys),
            TerminalKey.Down => FormatCursorOrHomeEnd('B', xtermMod, applicationCursorKeys),
            TerminalKey.Right => FormatCursorOrHomeEnd('C', xtermMod, applicationCursorKeys),
            TerminalKey.Left => FormatCursorOrHomeEnd('D', xtermMod, applicationCursorKeys),
            TerminalKey.Home => FormatCursorOrHomeEnd('H', xtermMod, applicationCursorKeys),
            TerminalKey.End => FormatCursorOrHomeEnd('F', xtermMod, applicationCursorKeys),
            TerminalKey.Insert => FormatTildeKey(2, xtermMod),
            TerminalKey.Delete => FormatTildeKey(3, xtermMod),
            TerminalKey.PageUp => FormatTildeKey(5, xtermMod),
            TerminalKey.PageDown => FormatTildeKey(6, xtermMod),
            TerminalKey.F1 => FormatF1ToF4('P', xtermMod),
            TerminalKey.F2 => FormatF1ToF4('Q', xtermMod),
            TerminalKey.F3 => FormatF1ToF4('R', xtermMod),
            TerminalKey.F4 => FormatF1ToF4('S', xtermMod),
            TerminalKey.F5 => FormatTildeKey(15, xtermMod),
            TerminalKey.F6 => FormatTildeKey(17, xtermMod),
            TerminalKey.F7 => FormatTildeKey(18, xtermMod),
            TerminalKey.F8 => FormatTildeKey(19, xtermMod),
            TerminalKey.F9 => FormatTildeKey(20, xtermMod),
            TerminalKey.F10 => FormatTildeKey(21, xtermMod),
            TerminalKey.F11 => FormatTildeKey(23, xtermMod),
            TerminalKey.F12 => FormatTildeKey(24, xtermMod),
            _ => string.Empty
        };

        return string.IsNullOrEmpty(seq) ? Array.Empty<byte>() : Encoding.ASCII.GetBytes(seq);
    }

    public static byte[] EncodeMouseSgr(int buttonCode, int oneBasedCol, int oneBasedRow, bool isPressed)
    {
        char suffix = isPressed ? 'M' : 'm';
        return Encoding.ASCII.GetBytes($"\x1b[<{buttonCode};{Math.Max(1, oneBasedCol)};{Math.Max(1, oneBasedRow)}{suffix}");
    }

    private static int GetXtermModifierParam(TerminalModifiers mods)
    {
        if (mods == TerminalModifiers.None) return 0;
        int code = 1;
        if ((mods & TerminalModifiers.Shift) != 0) code += 1;
        if ((mods & TerminalModifiers.Alt) != 0) code += 2;
        if ((mods & TerminalModifiers.Control) != 0) code += 4;
        return code;
    }

    private static string FormatCursorOrHomeEnd(char finalChar, int xtermMod, bool appCursor)
    {
        if (xtermMod > 1)
            return $"\x1b[1;{xtermMod}{finalChar}";
        return appCursor ? $"\x1bO{finalChar}" : $"\x1b[{finalChar}";
    }

    private static string FormatTildeKey(int keyNum, int xtermMod) =>
        xtermMod > 1 ? $"\x1b[{keyNum};{xtermMod}~" : $"\x1b[{keyNum}~";

    private static string FormatF1ToF4(char finalChar, int xtermMod) =>
        xtermMod > 1 ? $"\x1b[1;{xtermMod}{finalChar}" : $"\x1bO{finalChar}";
}
