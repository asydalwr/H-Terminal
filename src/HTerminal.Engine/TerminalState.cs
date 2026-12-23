// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Globalization;
using System.Text;
using HTerminal.Arabic;
using HTerminal.Core.Models;

namespace HTerminal.Engine;

/// <summary>
/// Full VT/ANSI terminal emulator state machine applying parsed actions to primary/alternate screen buffers.
/// </summary>
public sealed class TerminalState : IVtActionHandler
{
    private readonly TerminalBuffer _primaryBuffer;
    private readonly TerminalBuffer _alternateBuffer;
    private bool _useAlternateBuffer;

    private int _savedRow;
    private int _savedCol;
    private TerminalColor _savedFg = TerminalColor.Default;
    private TerminalColor _savedBg = TerminalColor.Default;
    private CellAttributes _savedAttrs = CellAttributes.None;
    private bool _savedWrapPending;
    private bool _wrapPending;

    private bool _g0LineDrawing;
    private bool _g1LineDrawing;
    private bool _useG1;
    private string _lastPrintedGrapheme = " ";

    private const int MaxHyperlinks = 2048;
    private const int MaxCellContentChars = 32;

    private readonly Dictionary<int, string> _hyperlinks = new();
    private readonly Dictionary<string, int> _hyperlinkIdsByUrl = new(StringComparer.Ordinal);
    private readonly Queue<int> _hyperlinkOrder = new();
    private int _nextHyperlinkId = 1;
    private int _activeHyperlinkId;

    private bool _altSavedValid;
    private int _altSavedRow;
    private int _altSavedCol;
    private TerminalColor _altSavedFg = TerminalColor.Default;
    private TerminalColor _altSavedBg = TerminalColor.Default;
    private CellAttributes _altSavedAttrs = CellAttributes.None;
    private bool _altSavedWrapPending;

    public TerminalBuffer ActiveBuffer => _useAlternateBuffer ? _alternateBuffer : _primaryBuffer;
    public bool IsAlternateScreen => _useAlternateBuffer;

    public int CursorRow { get; private set; }
    public int CursorCol { get; private set; }
    public bool CursorVisible { get; private set; } = true;
    public CursorShape PreferredCursorShape { get; private set; } = CursorShape.Bar;
    public bool ApplicationCursorKeys { get; private set; }
    public bool ApplicationKeypadMode { get; private set; }
    public bool BracketedPasteMode { get; private set; }
    public bool AutoWrapMode { get; private set; } = true;
    public bool FocusReportingMode { get; private set; }
    public bool SynchronizedOutputMode { get; private set; }
    public bool SgrMouseMode { get; private set; }
    public int MouseTrackingMode { get; private set; }

    public TerminalColor CurrentForeground { get; private set; } = TerminalColor.Default;
    public TerminalColor CurrentBackground { get; private set; } = TerminalColor.Default;
    public CellAttributes CurrentAttributes { get; private set; } = CellAttributes.None;
    public string WindowTitle { get; private set; } = "H-Terminal";
    public string? CurrentWorkingDirectory { get; private set; }

    public event EventHandler<string>? TitleChanged;
    public event EventHandler<string>? WorkingDirectoryChanged;
    public event EventHandler<byte[]>? ResponseGenerated;
    public event EventHandler? BellRang;
    public event EventHandler? BufferMutated;

    public TerminalState(int columns = 120, int rows = 32, int maxScrollback = 10000)
    {
        _primaryBuffer = new TerminalBuffer(columns, rows, maxScrollback);
        _alternateBuffer = new TerminalBuffer(columns, rows, maxScrollback: 0);
    }

    public string? GetHyperlinkUrl(int hyperlinkId) =>
        hyperlinkId > 0 && _hyperlinks.TryGetValue(hyperlinkId, out var url) ? url : null;

    public void Resize(int columns, int rows)
    {
        _primaryBuffer.Resize(columns, rows);
        _alternateBuffer.Resize(columns, rows);
        CursorRow = Math.Clamp(CursorRow, 0, ActiveBuffer.Rows - 1);
        CursorCol = Math.Clamp(CursorCol, 0, ActiveBuffer.Columns - 1);
        _wrapPending = false;
        BufferMutated?.Invoke(this, EventArgs.Empty);
    }

    public void Print(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        // Fast batch path for multi-character printable ASCII runs
        if (text.Length > 1 && IsPurePrintableAscii(text))
        {
            bool activeLineDrawing = _useG1 ? _g1LineDrawing : _g0LineDrawing;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = activeLineDrawing ? MapDecLineDrawing(text[i]) : text[i];
                PrintSingleCell(ch.ToString(), width: 1);
            }
            _lastPrintedGrapheme = text[^1].ToString();
            BufferMutated?.Invoke(this, EventArgs.Empty);
            return;
        }

        // Attach Arabic diacritics / Unicode combining marks / variation selectors / ZWJ to the previous cell
        if (IsZeroWidthAttachment(text))
        {
            int targetCol = _wrapPending ? ActiveBuffer.Columns - 1 : Math.Max(0, CursorCol - 1);
            var line = ActiveBuffer.GetScreenLine(CursorRow);
            if (targetCol > 0 && line.Cells[targetCol].IsWideContinuation)
                targetCol--;

            ref var cell = ref line.Cells[targetCol];
            string existing = cell.Content ?? string.Empty;
            // Cap combining marks per cell to prevent memory/shaping DoS bombs.
            if (existing.Length + text.Length <= MaxCellContentChars)
            {
                cell.Content = existing + text;
                line.Revision++;
                BufferMutated?.Invoke(this, EventArgs.Empty);
            }
            return;
        }

        string mapped = text;
        if (text.Length == 1 && (_useG1 ? _g1LineDrawing : _g0LineDrawing))
            mapped = MapDecLineDrawing(text[0]).ToString();

        byte width = IsWideGrapheme(mapped) ? (byte)2 : (byte)1;
        PrintSingleCell(mapped, width);
        _lastPrintedGrapheme = mapped;
        BufferMutated?.Invoke(this, EventArgs.Empty);
    }

    private void PrintSingleCell(string grapheme, byte width)
    {
        if (width == 2 && CursorCol >= ActiveBuffer.Columns - 1 && AutoWrapMode)
        {
            // Wide character doesn't fit in the last column: pad last cell and wrap
            ActiveBuffer.SetCell(CursorRow, CursorCol, TerminalCell.Empty);
            ActiveBuffer.GetScreenLine(CursorRow).IsWrapped = true;
            CursorCol = 0;
            LineFeed();
            _wrapPending = false;
        }
        else if (_wrapPending && AutoWrapMode)
        {
            ActiveBuffer.GetScreenLine(CursorRow).IsWrapped = true;
            CursorCol = 0;
            LineFeed();
            _wrapPending = false;
        }

        var newCell = new TerminalCell
        {
            Content = grapheme,
            Foreground = CurrentForeground,
            Background = CurrentBackground,
            Attributes = CurrentAttributes,
            HyperlinkId = _activeHyperlinkId,
            Width = width
        };

        ActiveBuffer.SetCell(CursorRow, CursorCol, newCell);

        if (width == 2 && CursorCol + 1 < ActiveBuffer.Columns)
        {
            ActiveBuffer.SetCell(CursorRow, CursorCol + 1, TerminalCell.CreateContinuation(CurrentBackground, _activeHyperlinkId));
            if (CursorCol + 1 >= ActiveBuffer.Columns - 1)
            {
                CursorCol = ActiveBuffer.Columns - 1;
                _wrapPending = true;
            }
            else
            {
                CursorCol += 2;
            }
        }
        else if (CursorCol >= ActiveBuffer.Columns - 1)
        {
            _wrapPending = true;
        }
        else
        {
            CursorCol++;
        }
    }

    public void Execute(byte controlCode)
    {
        switch (controlCode)
        {
            case 0x07: // BEL
                BellRang?.Invoke(this, EventArgs.Empty);
                break;
            case 0x08: // BS
                _wrapPending = false;
                if (CursorCol > 0) CursorCol--;
                break;
            case 0x09: // HT (Tab)
                _wrapPending = false;
                CursorCol = Math.Min(ActiveBuffer.Columns - 1, ((CursorCol / 8) + 1) * 8);
                break;
            case 0x0A: // LF
            case 0x0B: // VT
            case 0x0C: // FF
                _wrapPending = false;
                LineFeed();
                break;
            case 0x0D: // CR
                _wrapPending = false;
                CursorCol = 0;
                break;
            case 0x0E: // SO (Shift Out -> G1)
                _useG1 = true;
                break;
            case 0x0F: // SI (Shift In -> G0)
                _useG1 = false;
                break;
        }
        BufferMutated?.Invoke(this, EventArgs.Empty);
    }

    public void EscDispatch(ReadOnlySpan<byte> intermediates, char finalChar)
    {
        if (intermediates.Length == 1)
        {
            byte inter = intermediates[0];
            if (inter == (byte)'(')
            {
                _g0LineDrawing = finalChar == '0';
                return;
            }
            if (inter == (byte)')')
            {
                _g1LineDrawing = finalChar == '0';
                return;
            }
            // Ignore other ESC sequences with intermediates (e.g., ESC # 8 DECALN).
            return;
        }
        if (intermediates.Length > 1)
            return;

        switch (finalChar)
        {
            case '7': // DECSC Save Cursor
                SaveCursorState();
                break;
            case '8': // DECRC Restore Cursor
                RestoreCursorState();
                break;
            case 'D': // IND Index
                _wrapPending = false;
                LineFeed();
                break;
            case 'E': // NEL Next Line
                _wrapPending = false;
                CursorCol = 0;
                LineFeed();
                break;
            case 'M': // RI Reverse Index
                _wrapPending = false;
                if (CursorRow == ActiveBuffer.ScrollTop)
                    ActiveBuffer.ScrollDown(1);
                else if (CursorRow > 0)
                    CursorRow--;
                break;
            case '=': // DECKPAM
                ApplicationKeypadMode = true;
                break;
            case '>': // DECKPNM
                ApplicationKeypadMode = false;
                break;
            case 'c': // RIS Full Reset
                Reset();
                break;
        }
        BufferMutated?.Invoke(this, EventArgs.Empty);
    }

    public void CsiDispatch(ReadOnlySpan<int> parameters, ReadOnlySpan<byte> intermediates, byte privateMarker, char finalChar)
    {
        if (parameters.Length > 64)
            return;
        Span<byte> defaultSeps = stackalloc byte[parameters.Length];
        defaultSeps.Fill((byte)';');
        CsiDispatch(parameters, defaultSeps, intermediates, privateMarker, finalChar);
    }

    public void CsiDispatch(
        ReadOnlySpan<int> parameters,
        ReadOnlySpan<byte> separators,
        ReadOnlySpan<byte> intermediates,
        byte privateMarker,
        char finalChar)
    {
        if (privateMarker == (byte)'?')
        {
            if (intermediates.Length == 0)
            {
                HandleDecPrivateMode(parameters, finalChar);
                BufferMutated?.Invoke(this, EventArgs.Empty);
            }
            return;
        }

        if (privateMarker == (byte)'>')
        {
            if (intermediates.Length == 0 && finalChar == 'c')
                ResponseGenerated?.Invoke(this, Encoding.ASCII.GetBytes("\x1b[>0;10;1c"));
            return;
        }

        // Ignore unhandled CSI private markers ('<', '=', etc.) so they never fall through.
        if (privateMarker != 0)
            return;

        if (intermediates.Length == 1 && intermediates[0] == (byte)' ' && finalChar == 'q')
        {
            int shapeCode = parameters.Length > 0 ? parameters[0] : 0;
            PreferredCursorShape = shapeCode switch
            {
                1 or 2 => CursorShape.Block,
                3 or 4 => CursorShape.Underline,
                5 or 6 => CursorShape.Bar,
                _ => CursorShape.Bar
            };
            BufferMutated?.Invoke(this, EventArgs.Empty);
            return;
        }

        // Ignore unknown intermediate-bearing CSI sequences (e.g. CSI 1 $ r).
        if (intermediates.Length != 0)
            return;

        int p0 = parameters.Length > 0 ? parameters[0] : 0;
        int p1 = parameters.Length > 1 ? parameters[1] : 0;
        bool mutated = true;

        switch (finalChar)
        {
            case '@': // ICH Insert Characters
                ActiveBuffer.GetScreenLine(CursorRow).InsertBlankCells(CursorCol, Math.Max(1, p0), CurrentBackground);
                break;
            case 'A': // CUU Cursor Up
                _wrapPending = false;
                CursorRow = Math.Max(CursorRow >= ActiveBuffer.ScrollTop ? ActiveBuffer.ScrollTop : 0, CursorRow - Math.Max(1, p0));
                break;
            case 'B': // CUD Cursor Down
                _wrapPending = false;
                CursorRow = Math.Min(CursorRow <= ActiveBuffer.ScrollBottom ? ActiveBuffer.ScrollBottom : ActiveBuffer.Rows - 1, CursorRow + Math.Max(1, p0));
                break;
            case 'C': // CUF Cursor Forward
                _wrapPending = false;
                CursorCol = Math.Min(ActiveBuffer.Columns - 1, CursorCol + Math.Max(1, p0));
                break;
            case 'D': // CUB Cursor Back
                _wrapPending = false;
                CursorCol = Math.Max(0, CursorCol - Math.Max(1, p0));
                break;
            case 'E': // CNL Cursor Next Line
                _wrapPending = false;
                CursorCol = 0;
                CursorRow = Math.Min(CursorRow <= ActiveBuffer.ScrollBottom ? ActiveBuffer.ScrollBottom : ActiveBuffer.Rows - 1, CursorRow + Math.Max(1, p0));
                break;
            case 'F': // CPL Cursor Previous Line
                _wrapPending = false;
                CursorCol = 0;
                CursorRow = Math.Max(CursorRow >= ActiveBuffer.ScrollTop ? ActiveBuffer.ScrollTop : 0, CursorRow - Math.Max(1, p0));
                break;
            case 'G': // CHA Cursor Horizontal Absolute
            case '`': // HPA
                _wrapPending = false;
                CursorCol = Math.Clamp(Math.Max(1, p0) - 1, 0, ActiveBuffer.Columns - 1);
                break;
            case 'I': // CHT Cursor Forward Tab
                _wrapPending = false;
                for (int t = 0; t < Math.Max(1, p0); t++)
                    CursorCol = Math.Min(ActiveBuffer.Columns - 1, ((CursorCol / 8) + 1) * 8);
                break;
            case 'Z': // CBT Cursor Backward Tab
                _wrapPending = false;
                for (int t = 0; t < Math.Max(1, p0); t++)
                    CursorCol = CursorCol == 0 ? 0 : Math.Max(0, ((CursorCol - 1) / 8) * 8);
                break;
            case 'd': // VPA Vertical Position Absolute
                _wrapPending = false;
                CursorRow = Math.Clamp(Math.Max(1, p0) - 1, 0, ActiveBuffer.Rows - 1);
                break;
            case 'H': // CUP Cursor Position
            case 'f': // HVP
                _wrapPending = false;
                CursorRow = Math.Clamp(Math.Max(1, p0) - 1, 0, ActiveBuffer.Rows - 1);
                CursorCol = Math.Clamp(Math.Max(1, p1) - 1, 0, ActiveBuffer.Columns - 1);
                break;
            case 'J': // ED Erase in Display
                HandleEraseDisplay(p0);
                break;
            case 'K': // EL Erase in Line
                HandleEraseLine(p0);
                break;
            case 'L': // IL Insert Lines
                _wrapPending = false;
                ActiveBuffer.InsertLines(CursorRow, Math.Max(1, p0));
                break;
            case 'M': // DL Delete Lines
                _wrapPending = false;
                ActiveBuffer.DeleteLines(CursorRow, Math.Max(1, p0));
                break;
            case 'P': // DCH Delete Characters
                ActiveBuffer.GetScreenLine(CursorRow).DeleteCells(CursorCol, Math.Max(1, p0), CurrentBackground);
                break;
            case 'X': // ECH Erase Characters
                ActiveBuffer.GetScreenLine(CursorRow).ClearRange(CursorCol, CursorCol + Math.Max(1, p0), CurrentBackground);
                break;
            case 'S': // SU Scroll Up
                ActiveBuffer.ScrollUp(Math.Max(1, p0), pushToScrollback: !_useAlternateBuffer);
                break;
            case 'T': // SD Scroll Down
                ActiveBuffer.ScrollDown(Math.Max(1, p0));
                break;
            case 'b': // REP Repeat preceding graphic character
                int repCount = Math.Clamp(p0, 1, ActiveBuffer.Columns * 2);
                byte repWidth = IsWideGrapheme(_lastPrintedGrapheme) ? (byte)2 : (byte)1;
                for (int k = 0; k < repCount; k++)
                    PrintSingleCell(_lastPrintedGrapheme, repWidth);
                break;
            case 'c': // DA1 Primary Device Attributes
                mutated = false;
                if (p0 == 0)
                    ResponseGenerated?.Invoke(this, Encoding.ASCII.GetBytes("\x1b[?62;c"));
                break;
            case 'n': // DSR Device Status Report
                mutated = false;
                if (p0 == 5)
                    ResponseGenerated?.Invoke(this, Encoding.ASCII.GetBytes("\x1b[0n"));
                else if (p0 == 6)
                    ResponseGenerated?.Invoke(this, Encoding.ASCII.GetBytes($"\x1b[{CursorRow + 1};{CursorCol + 1}R"));
                break;
            case 'r': // DECSTBM Set Top and Bottom Margins
                int top = p0 <= 0 ? 0 : Math.Clamp(p0 - 1, 0, ActiveBuffer.Rows - 1);
                int bot = p1 <= 0 ? ActiveBuffer.Rows - 1 : Math.Clamp(p1 - 1, top, ActiveBuffer.Rows - 1);
                ActiveBuffer.ScrollTop = top;
                ActiveBuffer.ScrollBottom = bot;
                CursorRow = 0;
                CursorCol = 0;
                _wrapPending = false;
                break;
            case 'm': // SGR Select Graphic Rendition
                HandleSgr(parameters, separators);
                break;
            case 's':
                mutated = false;
                SaveCursorState();
                break;
            case 'u':
                RestoreCursorState();
                break;
            default:
                mutated = false;
                break;
        }

        if (mutated)
            BufferMutated?.Invoke(this, EventArgs.Empty);
    }

    public void OscDispatch(string payload)
    {
        if (string.IsNullOrEmpty(payload)) return;
        int sep = payload.IndexOf(';');
        if (sep < 0) return;

        string code = payload[..sep];
        string value = payload[(sep + 1)..];

        switch (code)
        {
            case "0":
            case "2":
                string cleanTitle = SanitizeOscText(value);
                if (!string.IsNullOrWhiteSpace(cleanTitle))
                {
                    WindowTitle = cleanTitle;
                    TitleChanged?.Invoke(this, cleanTitle);
                }
                break;
            case "7": // OSC 7 ; file://host/path
                if (Uri.TryCreate(value, UriKind.Absolute, out var fileUri) &&
                    fileUri.IsFile &&
                    (string.IsNullOrEmpty(fileUri.Host) ||
                     string.Equals(fileUri.Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(fileUri.Host, Environment.MachineName, StringComparison.OrdinalIgnoreCase)))
                {
                    string localPath = SanitizeOscText(fileUri.LocalPath);
                    if (!string.IsNullOrWhiteSpace(localPath) && !localPath.StartsWith(@"\\", StringComparison.Ordinal))
                    {
                        CurrentWorkingDirectory = localPath;
                        WorkingDirectoryChanged?.Invoke(this, localPath);
                    }
                }
                break;
            case "8": // OSC 8 ; params ; URI ST (Hyperlinks — deduplicated, bounded, http/https only)
                int secondSep = value.IndexOf(';');
                if (secondSep >= 0)
                {
                    string uriStr = value[(secondSep + 1)..].Trim();
                    if (string.IsNullOrEmpty(uriStr))
                    {
                        _activeHyperlinkId = 0;
                    }
                    else if (IsSafeHyperlinkUri(uriStr))
                    {
                        _activeHyperlinkId = InternHyperlink(uriStr);
                    }
                    else
                    {
                        _activeHyperlinkId = 0;
                    }
                }
                break;
            case "9": // ConPTY / Windows Terminal OSC 9;9;<cwd>
                if (value.StartsWith("9;", StringComparison.Ordinal))
                {
                    string cwd = SanitizeOscText(value[2..].Trim());
                    if (!string.IsNullOrWhiteSpace(cwd) &&
                        !cwd.StartsWith(@"\\", StringComparison.Ordinal) &&
                        !cwd.StartsWith("//", StringComparison.Ordinal))
                    {
                        CurrentWorkingDirectory = cwd;
                        WorkingDirectoryChanged?.Invoke(this, cwd);
                    }
                }
                break;
        }
    }

    private int InternHyperlink(string uri)
    {
        if (_hyperlinkIdsByUrl.TryGetValue(uri, out int existingId))
            return existingId;

        if (_hyperlinks.Count >= MaxHyperlinks && _hyperlinkOrder.Count > 0)
        {
            int evictedId = _hyperlinkOrder.Dequeue();
            if (_hyperlinks.Remove(evictedId, out var evictedUrl))
                _hyperlinkIdsByUrl.Remove(evictedUrl);
        }

        if (_nextHyperlinkId == int.MaxValue)
        {
            _hyperlinks.Clear();
            _hyperlinkIdsByUrl.Clear();
            _hyperlinkOrder.Clear();
            _nextHyperlinkId = 1;
        }

        int id = _nextHyperlinkId++;
        _hyperlinks[id] = uri;
        _hyperlinkIdsByUrl[uri] = id;
        _hyperlinkOrder.Enqueue(id);
        return id;
    }

    private static bool IsSafeHyperlinkUri(string uriStr)
    {
        if (uriStr.Length > 2048) return false;
        foreach (char c in uriStr)
        {
            if (char.IsControl(c) || char.IsWhiteSpace(c)) return false;
        }
        return Uri.TryCreate(uriStr, UriKind.Absolute, out var uri)
            && uri.Scheme is "http" or "https"
            && string.IsNullOrEmpty(uri.UserInfo);
    }

    private static string SanitizeOscText(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;
        var sb = new StringBuilder(Math.Min(raw.Length, 256));
        int limit = Math.Min(raw.Length, 256);
        for (int i = 0; i < limit; i++)
        {
            char c = raw[i];
            // Strip C0/DEL and Unicode BiDi override/isolate controls from window titles/CWD.
            if (char.IsControl(c) || c is >= '\u202A' and <= '\u202E' || c is >= '\u2066' and <= '\u2069')
                continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private void HandleDecPrivateMode(ReadOnlySpan<int> parameters, char finalChar)
    {
        bool enable = finalChar == 'h';
        if (finalChar != 'h' && finalChar != 'l') return;

        for (int i = 0; i < parameters.Length; i++)
        {
            switch (parameters[i])
            {
                case 1: // DECCKM Application Cursor Keys
                    ApplicationCursorKeys = enable;
                    break;
                case 7: // DECAWM AutoWrap
                    AutoWrapMode = enable;
                    break;
                case 25: // DECTCEM Cursor Visibility
                    CursorVisible = enable;
                    break;
                case 47:
                    _useAlternateBuffer = enable;
                    CursorRow = Math.Clamp(CursorRow, 0, ActiveBuffer.Rows - 1);
                    CursorCol = Math.Clamp(CursorCol, 0, ActiveBuffer.Columns - 1);
                    _wrapPending = false;
                    break;
                case 1047:
                    if (!enable && _useAlternateBuffer)
                        _alternateBuffer.ClearScreen();
                    _useAlternateBuffer = enable;
                    CursorRow = Math.Clamp(CursorRow, 0, ActiveBuffer.Rows - 1);
                    CursorCol = Math.Clamp(CursorCol, 0, ActiveBuffer.Columns - 1);
                    _wrapPending = false;
                    break;
                case 1000:
                case 1002:
                case 1003:
                    if (enable)
                        MouseTrackingMode = parameters[i];
                    else if (MouseTrackingMode == parameters[i])
                        MouseTrackingMode = 0;
                    break;
                case 1004:
                    FocusReportingMode = enable;
                    break;
                case 1006:
                    SgrMouseMode = enable;
                    break;
                case 1049: // Alternate Screen Buffer + dedicated Save/Restore Cursor slot
                    if (enable)
                    {
                        SaveAltCursorState();
                        _useAlternateBuffer = true;
                        _alternateBuffer.ClearScreen();
                        CursorRow = 0;
                        CursorCol = 0;
                        _wrapPending = false;
                    }
                    else
                    {
                        _useAlternateBuffer = false;
                        RestoreAltCursorState();
                    }
                    break;
                case 2004: // Bracketed Paste Mode
                    BracketedPasteMode = enable;
                    break;
                case 2026: // Synchronized Output
                    SynchronizedOutputMode = enable;
                    break;
            }
        }
    }

    private void HandleEraseDisplay(int mode)
    {
        _wrapPending = false;
        var bg = CurrentBackground.Kind == ColorKind.Default ? (TerminalColor?)null : CurrentBackground;
        switch (mode)
        {
            case 0: // Cursor to end of screen
                ActiveBuffer.GetScreenLine(CursorRow).ClearRange(CursorCol, ActiveBuffer.Columns, bg);
                for (int r = CursorRow + 1; r < ActiveBuffer.Rows; r++)
                    ActiveBuffer.GetScreenLine(r).ClearRange(0, ActiveBuffer.Columns, bg);
                break;
            case 1: // Start of screen to cursor
                for (int r = 0; r < CursorRow; r++)
                    ActiveBuffer.GetScreenLine(r).ClearRange(0, ActiveBuffer.Columns, bg);
                ActiveBuffer.GetScreenLine(CursorRow).ClearRange(0, CursorCol + 1, bg);
                break;
            case 2: // Entire screen
                for (int r = 0; r < ActiveBuffer.Rows; r++)
                    ActiveBuffer.GetScreenLine(r).ClearRange(0, ActiveBuffer.Columns, bg);
                break;
            case 3: // Entire screen + scrollback
                for (int r = 0; r < ActiveBuffer.Rows; r++)
                    ActiveBuffer.GetScreenLine(r).ClearRange(0, ActiveBuffer.Columns, bg);
                ActiveBuffer.ClearScrollback();
                break;
        }
    }

    private void HandleEraseLine(int mode)
    {
        _wrapPending = false;
        var bg = CurrentBackground.Kind == ColorKind.Default ? (TerminalColor?)null : CurrentBackground;
        var line = ActiveBuffer.GetScreenLine(CursorRow);
        switch (mode)
        {
            case 0: line.ClearRange(CursorCol, ActiveBuffer.Columns, bg); break;
            case 1: line.ClearRange(0, CursorCol + 1, bg); break;
            case 2: line.ClearRange(0, ActiveBuffer.Columns, bg); break;
        }
    }

    private void HandleSgr(ReadOnlySpan<int> parameters, ReadOnlySpan<byte> separators)
    {
        if (parameters.Length == 0)
        {
            ResetAttributes();
            return;
        }

        int i = 0;
        while (i < parameters.Length)
        {
            // Determine end of this ';'-delimited parameter group (including ':' sub-parameters).
            int groupEnd = i + 1;
            while (groupEnd < parameters.Length && groupEnd < separators.Length && separators[groupEnd] == (byte)':')
                groupEnd++;

            int code = parameters[i];
            switch (code)
            {
                case 0: ResetAttributes(); break;
                case 1: CurrentAttributes |= CellAttributes.Bold; break;
                case 2: CurrentAttributes |= CellAttributes.Dim; break;
                case 3: CurrentAttributes |= CellAttributes.Italic; break;
                case 4:
                    if (groupEnd > i + 1)
                    {
                        int sub = parameters[i + 1];
                        if (sub == 0) CurrentAttributes &= ~(CellAttributes.Underline | CellAttributes.DoubleUnderline);
                        else if (sub == 2) CurrentAttributes |= CellAttributes.DoubleUnderline;
                        else CurrentAttributes |= CellAttributes.Underline;
                    }
                    else
                    {
                        CurrentAttributes |= CellAttributes.Underline;
                    }
                    break;
                case 5: CurrentAttributes |= CellAttributes.Blink; break;
                case 7: CurrentAttributes |= CellAttributes.Reverse; break;
                case 8: CurrentAttributes |= CellAttributes.Hidden; break;
                case 9: CurrentAttributes |= CellAttributes.Strikethrough; break;
                case 21: CurrentAttributes |= CellAttributes.DoubleUnderline; break;
                case 22: CurrentAttributes &= ~(CellAttributes.Bold | CellAttributes.Dim); break;
                case 23: CurrentAttributes &= ~CellAttributes.Italic; break;
                case 24: CurrentAttributes &= ~(CellAttributes.Underline | CellAttributes.DoubleUnderline); break;
                case 25: CurrentAttributes &= ~CellAttributes.Blink; break;
                case 27: CurrentAttributes &= ~CellAttributes.Reverse; break;
                case 28: CurrentAttributes &= ~CellAttributes.Hidden; break;
                case 29: CurrentAttributes &= ~CellAttributes.Strikethrough; break;

                case >= 30 and <= 37:
                    CurrentForeground = TerminalColor.FromIndexed16((byte)(code - 30));
                    break;
                case 38:
                    i = ParseExtendedColor(parameters, separators, i, groupEnd, isForeground: true);
                    continue;
                case 39:
                    CurrentForeground = TerminalColor.Default;
                    break;

                case >= 40 and <= 47:
                    CurrentBackground = TerminalColor.FromIndexed16((byte)(code - 40));
                    break;
                case 48:
                    i = ParseExtendedColor(parameters, separators, i, groupEnd, isForeground: false);
                    continue;
                case 49:
                    CurrentBackground = TerminalColor.Default;
                    break;

                case >= 90 and <= 97:
                    CurrentForeground = TerminalColor.FromIndexed16((byte)(code - 90 + 8));
                    break;
                case >= 100 and <= 107:
                    CurrentBackground = TerminalColor.FromIndexed16((byte)(code - 100 + 8));
                    break;
            }

            i = groupEnd;
        }
    }

    private int ParseExtendedColor(ReadOnlySpan<int> parameters, ReadOnlySpan<byte> separators, int index, int groupEnd, bool isForeground)
    {
        // Colon-separated ISO 8613-6 form: 38:5:idx or 38:2:CS:R:G:B (always consume entire group).
        if (groupEnd > index + 1)
        {
            int mode = parameters[index + 1];
            if (mode == 5 && groupEnd >= index + 3)
            {
                var col = TerminalColor.FromIndexed256((byte)Math.Clamp(parameters[index + 2], 0, 255));
                if (isForeground) CurrentForeground = col; else CurrentBackground = col;
            }
            else if (mode == 2 && groupEnd >= index + 6)
            {
                var col = TerminalColor.FromRgb(
                    (byte)Math.Clamp(parameters[index + 3], 0, 255),
                    (byte)Math.Clamp(parameters[index + 4], 0, 255),
                    (byte)Math.Clamp(parameters[index + 5], 0, 255));
                if (isForeground) CurrentForeground = col; else CurrentBackground = col;
            }
            else if (mode == 2 && groupEnd == index + 5)
            {
                var col = TerminalColor.FromRgb(
                    (byte)Math.Clamp(parameters[index + 2], 0, 255),
                    (byte)Math.Clamp(parameters[index + 3], 0, 255),
                    (byte)Math.Clamp(parameters[index + 4], 0, 255));
                if (isForeground) CurrentForeground = col; else CurrentBackground = col;
            }
            return groupEnd;
        }

        // Legacy semicolon-separated form: 38;5;idx or 38;2;R;G;B
        if (index + 1 >= parameters.Length) return groupEnd;
        int legacyMode = parameters[index + 1];
        if (legacyMode == 5 && index + 2 < parameters.Length)
        {
            var col = TerminalColor.FromIndexed256((byte)Math.Clamp(parameters[index + 2], 0, 255));
            if (isForeground) CurrentForeground = col; else CurrentBackground = col;
            return index + 3;
        }
        if (legacyMode == 2 && index + 4 < parameters.Length)
        {
            var col = TerminalColor.FromRgb(
                (byte)Math.Clamp(parameters[index + 2], 0, 255),
                (byte)Math.Clamp(parameters[index + 3], 0, 255),
                (byte)Math.Clamp(parameters[index + 4], 0, 255));
            if (isForeground) CurrentForeground = col; else CurrentBackground = col;
            return index + 5;
        }

        return groupEnd;
    }

    private void LineFeed()
    {
        if (CursorRow == ActiveBuffer.ScrollBottom)
            ActiveBuffer.ScrollUp(1, pushToScrollback: !_useAlternateBuffer);
        else if (CursorRow < ActiveBuffer.Rows - 1)
            CursorRow++;
    }

    private void SaveCursorState()
    {
        _savedRow = CursorRow;
        _savedCol = CursorCol;
        _savedFg = CurrentForeground;
        _savedBg = CurrentBackground;
        _savedAttrs = CurrentAttributes;
        _savedWrapPending = _wrapPending;
    }

    private void RestoreCursorState()
    {
        CursorRow = Math.Clamp(_savedRow, 0, ActiveBuffer.Rows - 1);
        CursorCol = Math.Clamp(_savedCol, 0, ActiveBuffer.Columns - 1);
        CurrentForeground = _savedFg;
        CurrentBackground = _savedBg;
        CurrentAttributes = _savedAttrs;
        _wrapPending = _savedWrapPending && CursorCol == ActiveBuffer.Columns - 1;
    }

    private void SaveAltCursorState()
    {
        _altSavedValid = true;
        _altSavedRow = CursorRow;
        _altSavedCol = CursorCol;
        _altSavedFg = CurrentForeground;
        _altSavedBg = CurrentBackground;
        _altSavedAttrs = CurrentAttributes;
        _altSavedWrapPending = _wrapPending;
    }

    private void RestoreAltCursorState()
    {
        if (!_altSavedValid) return;
        CursorRow = Math.Clamp(_altSavedRow, 0, ActiveBuffer.Rows - 1);
        CursorCol = Math.Clamp(_altSavedCol, 0, ActiveBuffer.Columns - 1);
        CurrentForeground = _altSavedFg;
        CurrentBackground = _altSavedBg;
        CurrentAttributes = _altSavedAttrs;
        _wrapPending = _altSavedWrapPending && CursorCol == ActiveBuffer.Columns - 1;
        _altSavedValid = false;
    }

    private void ResetAttributes()
    {
        CurrentForeground = TerminalColor.Default;
        CurrentBackground = TerminalColor.Default;
        CurrentAttributes = CellAttributes.None;
    }

    private void Reset()
    {
        _useAlternateBuffer = false;
        _primaryBuffer.ClearScreen();
        _primaryBuffer.ScrollTop = 0;
        _primaryBuffer.ScrollBottom = _primaryBuffer.Rows - 1;
        _alternateBuffer.ClearScreen();
        _alternateBuffer.ScrollTop = 0;
        _alternateBuffer.ScrollBottom = _alternateBuffer.Rows - 1;
        CursorRow = 0;
        CursorCol = 0;
        _wrapPending = false;
        _savedRow = 0;
        _savedCol = 0;
        _savedFg = TerminalColor.Default;
        _savedBg = TerminalColor.Default;
        _savedAttrs = CellAttributes.None;
        _savedWrapPending = false;
        _altSavedValid = false;
        CursorVisible = true;
        PreferredCursorShape = CursorShape.Bar;
        ApplicationCursorKeys = false;
        ApplicationKeypadMode = false;
        BracketedPasteMode = false;
        AutoWrapMode = true;
        FocusReportingMode = false;
        SynchronizedOutputMode = false;
        MouseTrackingMode = 0;
        SgrMouseMode = false;
        _g0LineDrawing = false;
        _g1LineDrawing = false;
        _useG1 = false;
        _lastPrintedGrapheme = " ";
        _activeHyperlinkId = 0;
        _hyperlinks.Clear();
        _hyperlinkIdsByUrl.Clear();
        _hyperlinkOrder.Clear();
        _nextHyperlinkId = 1;
        WindowTitle = "H-Terminal";
        CurrentWorkingDirectory = null;
        ResetAttributes();
    }

    private static bool IsPurePrintableAscii(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] < 0x20 || s[i] > 0x7E) return false;
        }
        return true;
    }

    private static bool IsZeroWidthAttachment(string text)
    {
        if (text.Length == 1)
        {
            char c = text[0];
            return ArabicUnicode.IsArabicDiacritic(c)
                || ArabicUnicode.IsCombiningMark(c)
                || c is '\u200C' or '\u200D' or '\u200E' or '\u200F' or '\u061C'
                || (c >= '\uFE00' && c <= '\uFE0F');
        }
        if (Rune.DecodeFromUtf16(text, out var rune, out int consumed) == System.Buffers.OperationStatus.Done && consumed == text.Length)
        {
            var cat = Rune.GetUnicodeCategory(rune);
            return cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark
                || (rune.Value >= 0x1F3FB && rune.Value <= 0x1F3FF) // Emoji skin tone modifiers
                || (rune.Value >= 0xE0100 && rune.Value <= 0xE01EF); // Variation selectors supplement
        }
        return false;
    }

    private static bool IsWideGrapheme(string text)
    {
        if (text.Length == 1)
        {
            char c = text[0];
            return (c >= '\u1100' && c <= '\u115F')
                || (c >= '\u2E80' && c <= '\uA4CF' && c != '\u303F')
                || (c >= '\uAC00' && c <= '\uD7A3')
                || (c >= '\uF900' && c <= '\uFAFF')
                || (c >= '\uFE10' && c <= '\uFE19')
                || (c >= '\uFE30' && c <= '\uFE6F')
                || (c >= '\uFF01' && c <= '\uFF60')
                || (c >= '\uFFE0' && c <= '\uFFE6');
        }

        if (Rune.DecodeFromUtf16(text, out var rune, out _) == System.Buffers.OperationStatus.Done)
        {
            int v = rune.Value;
            return (v >= 0x1F300 && v <= 0x1FAFF)
                || (v >= 0x20000 && v <= 0x3FFFF);
        }
        return false;
    }

    private static char MapDecLineDrawing(char c) => c switch
    {
        'j' => '┘',
        'k' => '┐',
        'l' => '┌',
        'm' => '└',
        'n' => '┼',
        'q' => '─',
        't' => '├',
        'u' => '┤',
        'v' => '┴',
        'w' => '┬',
        'x' => '│',
        'a' => '▒',
        'f' => '°',
        'g' => '±',
        '~' => '·',
        _ => c
    };
}
