// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using HTerminal.Arabic;
using HTerminal.Configuration;
using HTerminal.Core.Models;
using HTerminal.Diagnostics;
using HTerminal.Engine;
using HTerminal.Linux.App.Rendering;
using HTerminal.Services;
using SkiaSharp;

namespace HTerminal.Linux.App.Controls;

/// <summary>
/// Cross-platform Avalonia terminal viewport powered by HarfBuzz OpenType Arabic shaping and Skia GPU rendering.
/// </summary>
public sealed class LinuxTerminalControl : Control
{
    private const double PadX = 8.0;
    private const double PadY = 6.0;

    private readonly HarfBuzzArabicRenderer _renderer = new();
    private readonly DispatcherTimer _renderTimer;
    private readonly StringBuilder _typedCommandBuffer = new();

    private TerminalSession? _session;
    private AppSettings _settings = new();
    private TerminalTheme _theme = ThemeCatalog.BuiltInThemes[0];
    private ColorPalette _palette = ThemeCatalog.BuiltInThemes[0].ToPalette();
    private Bitmap? _backgroundBitmap;
    private SolidColorBrush? _cachedBgBrush;
    private Color _cachedBgColor;

    private long _frameTick;
    private int _scrollOffset;
    private bool _dirty = true;
    private bool _isSelecting;
    private TerminalCoordinate _selStart;
    private TerminalCoordinate _selEnd;
    private bool _hasSelection;

    private string _searchQuery = string.Empty;
    private List<(int AbsoluteLine, int Column, int Length)> _searchMatches = [];
    private int _activeSearchMatchIndex = -1;

    public event EventHandler<string>? CommandSubmitted;
    public event EventHandler<string>? StatusInfoChanged;
    public event EventHandler<double>? ZoomChanged;
    public event EventHandler? PaneFocused;
    public event EventHandler? RequestSplitHorizontal;
    public event EventHandler? RequestSplitVertical;
    public event EventHandler? RequestExportTranscript;

    public Func<string, Task<bool>>? ConfirmPasteAsync { get; set; }

    public TerminalSession? Session => _session;
    public int CurrentColumns { get; private set; } = 120;
    public int CurrentRows { get; private set; } = 32;
    public int SearchMatchCount => _searchMatches.Count;
    public double ActiveFontSize => _settings.FontSize;

    public LinuxTerminalControl()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);

        _renderTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
        {
            if (_dirty)
            {
                _dirty = false;
                InvalidateVisual();
            }
        });

        AttachedToVisualTree += (_, _) =>
        {
            ResizeSessionToViewport();
            if (!_renderTimer.IsEnabled)
                _renderTimer.Start();
            RequestRender();
        };

        DetachedFromVisualTree += (_, _) =>
        {
            _renderTimer.Stop();
        };

        BuildContextMenu();
    }

    public void ClearPaneFocusHandlers()
    {
        PaneFocused = null;
    }

    public void AttachSession(TerminalSession session)
    {
        if (_session is not null)
            _session.OutputUpdated -= OnSessionOutputUpdated;

        _session = session;
        _scrollOffset = 0;
        _hasSelection = false;
        _renderer.ClearLineCache();

        _session.OutputUpdated += OnSessionOutputUpdated;
        ResizeSessionToViewport();
        RequestRender();
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        _theme = ThemeCatalog.ResolveTheme(settings);
        _palette = _theme.ToPalette();

        _renderer.Configure(
            settings.FontFamily,
            settings.ArabicFallbackFontFamily,
            (float)settings.FontSize,
            (float)settings.LineHeightMultiplier,
            settings.EnableBidiLayout,
            settings.EnableArabicShaping,
            _palette);

        LoadBackgroundBitmap(settings.BackgroundImagePath);
        ResizeSessionToViewport();
        RequestRender();
    }

    public void AdjustZoom(double delta)
    {
        _settings.FontSize = Math.Clamp(_settings.FontSize + delta, 8.0, 36.0);
        ApplySettings(_settings);
        ZoomChanged?.Invoke(this, _settings.FontSize);
    }

    public void ResetZoom()
    {
        _settings.FontSize = 14.0;
        ApplySettings(_settings);
        ZoomChanged?.Invoke(this, _settings.FontSize);
    }

    public void SelectAll()
    {
        if (_session is null) return;
        var lines = _session.ReadState(s => s.ActiveBuffer.GetViewportSnapshot(_scrollOffset));
        if (lines.Count == 0) return;

        _selStart = new TerminalCoordinate(0, 0);
        int lastRow = lines.Count - 1;
        string lastText = lines[lastRow].GetLogicalText();
        _selEnd = new TerminalCoordinate(lastRow, Math.Max(0, lastText.Length - 1));
        _hasSelection = true;
        RequestRender();
    }

    public void SetSearchQuery(string query, bool caseSensitive = false)
    {
        _searchQuery = query ?? string.Empty;
        if (_session is null || string.IsNullOrEmpty(_searchQuery))
        {
            _searchMatches = [];
            _activeSearchMatchIndex = -1;
            RequestRender();
            return;
        }

        _searchMatches = _session.ReadState(s => s.ActiveBuffer.Search(_searchQuery, caseSensitive));
        _activeSearchMatchIndex = _searchMatches.Count > 0 ? _searchMatches.Count - 1 : -1;
        ScrollToActiveMatch();
        RequestRender();
    }

    public (int Current, int Total) StepSearchMatch(int delta)
    {
        if (_searchMatches.Count == 0)
            return (0, 0);

        _activeSearchMatchIndex = (_activeSearchMatchIndex + delta + _searchMatches.Count) % _searchMatches.Count;
        ScrollToActiveMatch();
        RequestRender();
        return (_activeSearchMatchIndex + 1, _searchMatches.Count);
    }

    public int ActiveSearchMatchNumber => _searchMatches.Count > 0 && _activeSearchMatchIndex >= 0
        ? _activeSearchMatchIndex + 1
        : 0;

    public string GetSelectedLogicalText()
    {
        if (!_hasSelection || _session is null)
            return string.Empty;

        var (top, bottom) = new TerminalSelection(_selStart, _selEnd).Normalized();
        var lines = _session.ReadState(s => s.ActiveBuffer.GetViewportSnapshot(_scrollOffset));
        var sb = new StringBuilder();

        for (int r = Math.Max(0, top.Row); r <= Math.Min(lines.Count - 1, bottom.Row); r++)
        {
            var line = lines[r];
            string logical = line.GetLogicalText();
            if (string.IsNullOrEmpty(logical))
            {
                if (r < bottom.Row && !line.IsWrapped) sb.AppendLine();
                continue;
            }

            int startChar = r == top.Row ? Math.Clamp(top.Column, 0, logical.Length - 1) : 0;
            int endChar = r == bottom.Row ? Math.Clamp(bottom.Column, 0, logical.Length - 1) : logical.Length - 1;
            if (startChar > endChar && r == top.Row && r == bottom.Row)
                (startChar, endChar) = (endChar, startChar);

            sb.Append(VisualLineLayout.ExtractLogicalRangeClusterAligned(logical, startChar, endChar));
            if (r < bottom.Row && !line.IsWrapped)
                sb.AppendLine();
        }

        return sb.ToString();
    }

    public async Task CopySelectedTextAsync()
    {
        string text = GetSelectedLogicalText();
        if (string.IsNullOrEmpty(text))
            return;

        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
            StatusInfoChanged?.Invoke(this, $"تم نسخ {text.Length} حرف (نص منطقي سليم)");
        }
    }

    public async Task PasteFromClipboardAsync()
    {
        if (_session is null)
            return;

        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return;

        string? text = await clipboard.TryGetTextAsync();
        if (string.IsNullOrEmpty(text))
            return;

        var warning = SecurityGuard.EvaluatePaste(text, _settings);
        if (warning.RequiresConfirmation)
        {
            if (ConfirmPasteAsync is null || string.IsNullOrEmpty(warning.WarningMessage))
            {
                StatusInfoChanged?.Invoke(this, "تم حجب لصق غير آمن لعدم توفر نافذة التأكيد.");
                return;
            }
            bool approved = await ConfirmPasteAsync(warning.WarningMessage);
            if (!approved)
                return;
        }

        bool bracketed = _session.ReadState(s => s.BracketedPasteMode);
        await _session.SendBytesAsync(InputEncoder.EncodePaste(text, bracketed));
    }

    public void ScrollToBottom()
    {
        _scrollOffset = 0;
        RequestRender();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        _frameTick++;

        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var bgRgb = _palette.Background;
        byte bgAlpha = (byte)Math.Clamp((int)(_settings.BackgroundOpacity * 255), 35, 255);
        var bgColor = Color.FromArgb(bgAlpha, bgRgb.R, bgRgb.G, bgRgb.B);
        if (_cachedBgBrush is null || _cachedBgColor != bgColor)
        {
            _cachedBgColor = bgColor;
            _cachedBgBrush = new SolidColorBrush(bgColor);
        }
        context.FillRectangle(_cachedBgBrush, bounds);

        if (_backgroundBitmap is not null)
        {
            using (context.PushOpacity(Math.Clamp(_settings.BackgroundImageOpacity, 0.05, 0.85)))
            {
                context.DrawImage(_backgroundBitmap, bounds);
            }
        }

        if (_session is null)
            return;

        var snapshot = _session.ReadState(s => (
            Lines: s.ActiveBuffer.GetViewportSnapshot(_scrollOffset),
            CursorRow: s.CursorRow,
            CursorCol: s.CursorCol,
            CursorVisible: s.CursorVisible,
            CursorShape: s.PreferredCursorShape != CursorShape.Bar ? s.PreferredCursorShape : _settings.CursorShape,
            TotalLines: s.ActiveBuffer.TotalLineCount));

        var shapedLines = new HarfBuzzArabicRenderer.ShapedLineEntry?[snapshot.Lines.Count];
        for (int i = 0; i < snapshot.Lines.Count; i++)
            shapedLines[i] = _renderer.GetOrBuildLine(snapshot.Lines[i], _frameTick);

        context.Custom(new TerminalSkiaDrawOp(
            bounds,
            _renderer,
            snapshot.Lines,
            shapedLines,
            snapshot.CursorRow,
            snapshot.CursorCol,
            snapshot.CursorVisible,
            snapshot.CursorShape,
            snapshot.TotalLines,
            CurrentRows,
            _scrollOffset,
            _palette,
            _hasSelection,
            _selStart,
            _selEnd,
            _searchMatches,
            _activeSearchMatchIndex));
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        ResizeSessionToViewport();
        RequestRender();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        PaneFocused?.Invoke(this, EventArgs.Empty);

        var point = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;

        if (_session is not null && _settings.EnableClickableUrls &&
            (e.KeyModifiers & KeyModifiers.Control) != 0 && props.IsLeftButtonPressed)
        {
            if (TryOpenUrlAtPoint(point))
            {
                e.Handled = true;
                return;
            }
        }

        if (props.IsLeftButtonPressed && TryForwardMouseEvent(point, buttonCode: 0, pressed: true))
        {
            e.Handled = true;
            return;
        }

        if (props.IsMiddleButtonPressed)
        {
            _ = PasteFromClipboardAsync();
            e.Handled = true;
            return;
        }

        if (!props.IsLeftButtonPressed)
            return;

        var coord = HitTestLogicalChar(point);
        _isSelecting = true;
        _selStart = coord;
        _selEnd = coord;
        _hasSelection = false;
        e.Pointer.Capture(this);
        RequestRender();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);

        if (!_isSelecting)
        {
            bool overUrl = _settings.EnableClickableUrls &&
                           (e.KeyModifiers & KeyModifiers.Control) != 0 &&
                           GetUrlAtPoint(pos) is not null;
            Cursor = new Cursor(overUrl ? StandardCursorType.Hand : StandardCursorType.Ibeam);
            return;
        }

        _selEnd = HitTestLogicalChar(pos);
        _hasSelection = _selStart != _selEnd;
        RequestRender();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (!_isSelecting)
        {
            _ = TryForwardMouseEvent(e.GetPosition(this), buttonCode: 0, pressed: false);
            return;
        }

        _isSelecting = false;
        e.Pointer.Capture(null);

        if (_hasSelection && _settings.CopyOnSelect)
            _ = CopySelectedTextAsync();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_session is null)
            return;

        if ((e.KeyModifiers & KeyModifiers.Control) != 0)
        {
            AdjustZoom(e.Delta.Y > 0 ? 1 : -1);
            e.Handled = true;
            return;
        }

        bool sgrMouse = _session.ReadState(s => s.MouseTrackingMode > 0 && s.SgrMouseMode);
        if (sgrMouse)
        {
            var pos = e.GetPosition(this);
            int col = Math.Clamp((int)((pos.X - PadX) / _renderer.CellWidth) + 1, 1, CurrentColumns);
            int row = Math.Clamp((int)((pos.Y - PadY) / _renderer.CellHeight) + 1, 1, CurrentRows);
            int btn = e.Delta.Y > 0 ? 64 : 65;
            _ = _session.SendBytesAsync(InputEncoder.EncodeMouseSgr(btn, col, row, isPressed: true));
            e.Handled = true;
            return;
        }

        int maxScroll = _session.ReadState(s => s.ActiveBuffer.ScrollbackCount);
        int deltaLines = e.Delta.Y > 0 ? 3 : -3;
        _scrollOffset = Math.Clamp(_scrollOffset + deltaLines, 0, maxScroll);
        RequestRender();
        e.Handled = true;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (_session is null || string.IsNullOrEmpty(e.Text))
            return;

        _scrollOffset = 0;
        _hasSelection = false;

        if (e.Text is "\r" or "\n")
        {
            string cmd = _typedCommandBuffer.ToString();
            _typedCommandBuffer.Clear();
            if (!string.IsNullOrWhiteSpace(cmd))
                CommandSubmitted?.Invoke(this, cmd);
        }
        else if (e.Text == "\b")
        {
            if (_typedCommandBuffer.Length > 0)
                _typedCommandBuffer.Length--;
        }
        else if (!char.IsControl(e.Text[0]))
        {
            _typedCommandBuffer.Append(e.Text);
        }

        _ = _session.SendTextAsync(e.Text);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_session is null)
            return;

        var mods = TerminalModifiers.None;
        if ((e.KeyModifiers & KeyModifiers.Control) != 0) mods |= TerminalModifiers.Control;
        if ((e.KeyModifiers & KeyModifiers.Shift) != 0) mods |= TerminalModifiers.Shift;
        if ((e.KeyModifiers & KeyModifiers.Alt) != 0) mods |= TerminalModifiers.Alt;

        if ((mods & TerminalModifiers.Control) != 0 && (e.Key == Key.Cancel || e.Key == Key.Pause))
        {
            _typedCommandBuffer.Clear();
            _ = _session.SendCtrlBreakAsync();
            e.Handled = true;
            return;
        }

        if (mods == (TerminalModifiers.Control | TerminalModifiers.Shift))
        {
            if (e.Key == Key.C) { _ = CopySelectedTextAsync(); e.Handled = true; return; }
            if (e.Key == Key.V) { _ = PasteFromClipboardAsync(); e.Handled = true; return; }
        }

        if (mods == TerminalModifiers.Control && e.Key == Key.Space)
        {
            _ = _session.SendBytesAsync([0x00]);
            e.Handled = true;
            return;
        }

        if (mods == TerminalModifiers.Control && e.Key >= Key.A && e.Key <= Key.Z)
        {
            char letter = (char)('A' + (e.Key - Key.A));
            if (letter == 'C' && _hasSelection)
            {
                _ = CopySelectedTextAsync();
                _hasSelection = false;
                RequestRender();
                e.Handled = true;
                return;
            }
            if (letter == 'C')
                _typedCommandBuffer.Clear();

            _ = _session.SendBytesAsync(InputEncoder.EncodeControlChar(letter));
            e.Handled = true;
            return;
        }

        TerminalKey? mapped = e.Key switch
        {
            Key.Enter or Key.Return => TerminalKey.Enter,
            Key.Back => TerminalKey.Backspace,
            Key.Tab => TerminalKey.Tab,
            Key.Escape => TerminalKey.Escape,
            Key.Up => TerminalKey.Up,
            Key.Down => TerminalKey.Down,
            Key.Left => TerminalKey.Left,
            Key.Right => TerminalKey.Right,
            Key.Home => TerminalKey.Home,
            Key.End => TerminalKey.End,
            Key.PageUp => TerminalKey.PageUp,
            Key.PageDown => TerminalKey.PageDown,
            Key.Insert => TerminalKey.Insert,
            Key.Delete => TerminalKey.Delete,
            Key.F1 => TerminalKey.F1,
            Key.F2 => TerminalKey.F2,
            Key.F3 => TerminalKey.F3,
            Key.F4 => TerminalKey.F4,
            Key.F5 => TerminalKey.F5,
            Key.F6 => TerminalKey.F6,
            Key.F7 => TerminalKey.F7,
            Key.F8 => TerminalKey.F8,
            Key.F9 => TerminalKey.F9,
            Key.F10 => TerminalKey.F10,
            Key.F11 => TerminalKey.F11,
            Key.F12 => TerminalKey.F12,
            _ => null
        };

        if (mapped is { } tKey)
        {
            if (tKey == TerminalKey.Enter)
            {
                string cmd = _typedCommandBuffer.ToString();
                _typedCommandBuffer.Clear();
                if (!string.IsNullOrWhiteSpace(cmd))
                    CommandSubmitted?.Invoke(this, cmd);
                _scrollOffset = 0;
            }
            else if (tKey == TerminalKey.Backspace && _typedCommandBuffer.Length > 0)
            {
                _typedCommandBuffer.Length--;
            }

            bool appCursor = _session.ReadState(s => s.ApplicationCursorKeys);
            byte[] seq = InputEncoder.EncodeSpecialKey(tKey, mods, appCursor);
            if (seq.Length > 0)
                _ = _session.SendBytesAsync(seq);
            e.Handled = true;
        }
        else if ((mods & TerminalModifiers.Alt) != 0 && e.Key >= Key.A && e.Key <= Key.Z)
        {
            char ch = (char)('a' + (e.Key - Key.A));
            if ((mods & TerminalModifiers.Shift) != 0)
                ch = char.ToUpperInvariant(ch);
            _ = _session.SendBytesAsync([0x1B, (byte)ch]);
            e.Handled = true;
        }
    }

    private void ResizeSessionToViewport()
    {
        if (Bounds.Width <= PadX * 2 || Bounds.Height <= PadY * 2)
            return;

        int cols = Math.Max(20, (int)((Bounds.Width - PadX * 2) / Math.Max(4.0, _renderer.CellWidth)));
        int rows = Math.Max(5, (int)((Bounds.Height - PadY * 2) / Math.Max(8.0, _renderer.CellHeight)));
        CurrentColumns = cols;
        CurrentRows = rows;
        _session?.Resize(cols, rows);
    }

    private TerminalCoordinate HitTestLogicalChar(Point p)
    {
        if (_session is null)
            return new TerminalCoordinate(0, 0);

        int row = Math.Clamp((int)((p.Y - PadY) / Math.Max(1.0, _renderer.CellHeight)), 0, Math.Max(0, CurrentRows - 1));
        var lines = _session.ReadState(s => s.ActiveBuffer.GetViewportSnapshot(_scrollOffset));
        if (row >= lines.Count)
            return new TerminalCoordinate(row, 0);

        var shaped = _renderer.GetOrBuildLine(lines[row], _frameTick);
        if (shaped is null || shaped.LogicalText.Length == 0)
            return new TerminalCoordinate(row, 0);

        float relX = (float)(p.X - PadX);
        int bestIdx = 0;
        float bestDist = float.MaxValue;

        for (int i = 0; i < shaped.CharVisualBounds.Length; i++)
        {
            var b = shaped.CharVisualBounds[i];
            if (b.Right <= b.Left) continue;
            if (relX >= b.Left && relX <= b.Right)
                return new TerminalCoordinate(row, i);

            float center = (b.Left + b.Right) * 0.5f;
            float dist = Math.Abs(relX - center);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIdx = i;
            }
        }

        return new TerminalCoordinate(row, bestIdx);
    }

    private bool TryForwardMouseEvent(Point p, int buttonCode, bool pressed)
    {
        if (_session is null)
            return false;

        bool forward = _session.ReadState(s => s.MouseTrackingMode > 0 && s.SgrMouseMode);
        if (!forward)
            return false;

        int col = Math.Clamp((int)((p.X - PadX) / Math.Max(1.0, _renderer.CellWidth)) + 1, 1, CurrentColumns);
        int row = Math.Clamp((int)((p.Y - PadY) / Math.Max(1.0, _renderer.CellHeight)) + 1, 1, CurrentRows);
        _ = _session.SendBytesAsync(InputEncoder.EncodeMouseSgr(buttonCode, col, row, pressed));
        return true;
    }

    private string? GetUrlAtPoint(Point p)
    {
        if (_session is null)
            return null;

        int row = Math.Clamp((int)((p.Y - PadY) / Math.Max(1.0, _renderer.CellHeight)), 0, Math.Max(0, CurrentRows - 1));
        var coord = HitTestLogicalChar(p);

        var line = _session.ReadState(s =>
        {
            var lines = s.ActiveBuffer.GetViewportSnapshot(_scrollOffset);
            return row < lines.Count ? lines[row] : null;
        });
        if (line is null)
            return null;

        // Shape strictly outside _stateLock to avoid blocking PTY reader thread.
        var shaped = _renderer.GetOrBuildLine(line, _frameTick);
        if (shaped is not null && coord.Column < shaped.CharIndexToCellCol.Length)
        {
            int colIdx = shaped.CharIndexToCellCol[coord.Column];
            if (colIdx >= 0 && colIdx < line.Cells.Length)
            {
                int linkId = line.Cells[colIdx].HyperlinkId;
                if (linkId > 0)
                {
                    string? oscUrl = _session.ReadState(s => s.GetHyperlinkUrl(linkId));
                    if (!string.IsNullOrEmpty(oscUrl) && SecurityGuard.IsSafeHttpUrl(oscUrl))
                        return oscUrl;
                }
            }
        }

        string logical = line.GetLogicalText();
        foreach (var match in UrlDetector.FindUrls(logical))
        {
            if (coord.Column >= match.StartIndex && coord.Column < match.StartIndex + match.Length)
                return match.Url;
        }
        return null;
    }

    private bool TryOpenUrlAtPoint(Point p)
    {
        string? url = GetUrlAtPoint(p);
        if (string.IsNullOrWhiteSpace(url) || !SecurityGuard.IsSafeHttpUrl(url))
            return false;

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return false;

        try
        {
            if (OperatingSystem.IsLinux())
            {
                var psi = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                psi.ArgumentList.Add(uri.AbsoluteUri);
                Process.Start(psi);
            }
            else
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            return true;
        }
        catch (Exception ex)
        {
            StructuredLogger.Default.LogWarning("UrlOpen", ex.Message);
            return false;
        }
    }

    private void ScrollToActiveMatch()
    {
        if (_session is null || _activeSearchMatchIndex < 0 || _activeSearchMatchIndex >= _searchMatches.Count)
            return;

        int targetAbsLine = _searchMatches[_activeSearchMatchIndex].AbsoluteLine;
        int totalLines = _session.ReadState(s => s.ActiveBuffer.TotalLineCount);
        int desiredTop = Math.Max(0, targetAbsLine - CurrentRows / 2);
        int maxScroll = _session.ReadState(s => s.ActiveBuffer.ScrollbackCount);
        _scrollOffset = Math.Clamp(totalLines - CurrentRows - desiredTop, 0, maxScroll);
    }

    private void OnSessionOutputUpdated(object? sender, EventArgs e)
    {
        _dirty = true;
    }

    private void RequestRender()
    {
        _dirty = true;
        Dispatcher.UIThread.Post(InvalidateVisual, DispatcherPriority.Render);
    }

    private void LoadBackgroundBitmap(string? path)
    {
        _backgroundBitmap?.Dispose();
        _backgroundBitmap = null;
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            string expanded = Core.AppPaths.ExpandPathVariables(path);
            if (SecurityGuard.IsSafeBackgroundImagePath(expanded))
                _backgroundBitmap = new Bitmap(expanded);
        }
        catch (Exception ex)
        {
            StructuredLogger.Default.LogWarning("BackgroundImage", ex.Message);
        }
    }

    private void BuildContextMenu()
    {
        var copyItem = new MenuItem { Header = "نسخ (Ctrl+Shift+C)" };
        copyItem.Click += (_, _) => _ = CopySelectedTextAsync();

        var pasteItem = new MenuItem { Header = "لصق (Ctrl+Shift+V)" };
        pasteItem.Click += (_, _) => _ = PasteFromClipboardAsync();

        var selectAllItem = new MenuItem { Header = "تحديد الكل" };
        selectAllItem.Click += (_, _) => SelectAll();

        var clearItem = new MenuItem { Header = "مسح الشاشة (Ctrl+L)" };
        clearItem.Click += (_, _) => _session?.SendBytesAsync([0x0C]);

        var splitRightItem = new MenuItem { Header = "تقسيم عمودي (Alt+Shift+D)" };
        splitRightItem.Click += (_, _) => RequestSplitHorizontal?.Invoke(this, EventArgs.Empty);

        var splitDownItem = new MenuItem { Header = "تقسيم أفقي (Alt+Shift+E)" };
        splitDownItem.Click += (_, _) => RequestSplitVertical?.Invoke(this, EventArgs.Empty);

        var exportItem = new MenuItem { Header = "تصدير المخرجات..." };
        exportItem.Click += (_, _) => RequestExportTranscript?.Invoke(this, EventArgs.Empty);

        ContextMenu = new ContextMenu
        {
            Items =
            {
                copyItem,
                pasteItem,
                selectAllItem,
                new Separator(),
                clearItem,
                new Separator(),
                splitRightItem,
                splitDownItem,
                new Separator(),
                exportItem
            }
        };
    }

    private sealed class TerminalSkiaDrawOp(
        Rect bounds,
        HarfBuzzArabicRenderer renderer,
        IReadOnlyList<TerminalLine> lines,
        HarfBuzzArabicRenderer.ShapedLineEntry?[] shapedLines,
        int cursorRow,
        int cursorCol,
        bool cursorVisible,
        CursorShape cursorShape,
        int totalLines,
        int visibleRows,
        int scrollOffset,
        ColorPalette palette,
        bool hasSelection,
        TerminalCoordinate selStart,
        TerminalCoordinate selEnd,
        List<(int AbsoluteLine, int Column, int Length)> searchMatches,
        int activeSearchMatchIndex) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => bounds.Contains(p);
        public IntersectionResult HitTest(Geometry geometry) => IntersectionResult.Intersects;
        public void Dispose() { }

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature is null)
            {
                RenderFallback(context);
                return;
            }

            using var lease = leaseFeature.Lease();
            SKCanvas canvas = lease.SkCanvas;
            RenderSkia(canvas);
        }

        private void RenderSkia(SKCanvas canvas)
        {
            float padX = (float)PadX;
            float padY = (float)PadY;
            float cellW = renderer.CellWidth;
            float cellH = renderer.CellHeight;

            var selRgb = palette.Selection;
            using var bgPaint = new SKPaint { IsAntialias = false, Style = SKPaintStyle.Fill };
            using var fgPaint = new SKPaint { IsAntialias = true };
            using var decoPaint = new SKPaint { IsAntialias = true, StrokeWidth = 1.2f, Style = SKPaintStyle.Stroke };

            int viewportTopAbs = Math.Max(0, totalLines - visibleRows - scrollOffset);

            for (int r = 0; r < lines.Count; r++)
            {
                float y = padY + r * cellH;
                var line = lines[r];
                var shaped = shapedLines[r];

                // 1. Selection highlights aligned cleanly via HarfBuzz char visual bounds
                if (hasSelection)
                {
                    var (top, bottom) = new TerminalSelection(selStart, selEnd).Normalized();
                    if (r >= top.Row && r <= bottom.Row)
                    {
                        bgPaint.Color = new SKColor(selRgb.R, selRgb.G, selRgb.B, 115);
                        if (shaped is not null && shaped.CharVisualBounds.Length > 0)
                        {
                            int c0 = r == top.Row ? Math.Clamp(top.Column, 0, shaped.CharVisualBounds.Length - 1) : 0;
                            int c1 = r == bottom.Row ? Math.Clamp(bottom.Column, 0, shaped.CharVisualBounds.Length - 1) : shaped.CharVisualBounds.Length - 1;
                            if (c0 > c1 && r == top.Row && r == bottom.Row) (c0, c1) = (c1, c0);
                            DrawCharRangeRects(canvas, shaped, padX, y, cellH, c0, c1, bgPaint);
                        }
                        else if (r > top.Row && r < bottom.Row)
                        {
                            canvas.DrawRect(padX, y, Math.Max(cellW, (float)bounds.Width - padX * 2), cellH, bgPaint);
                        }
                    }
                }

                // 2. Search highlights
                int absRow = viewportTopAbs + r;
                if (shaped is not null && searchMatches.Count > 0)
                {
                    for (int mi = 0; mi < searchMatches.Count; mi++)
                    {
                        var m = searchMatches[mi];
                        if (m.AbsoluteLine != absRow) continue;
                        int cStart = shaped.CellColToCharStart[Math.Clamp(m.Column, 0, shaped.CellColToCharStart.Length - 1)];
                        int cEnd = shaped.CellColToCharStart[Math.Clamp(m.Column + m.Length - 1, 0, shaped.CellColToCharStart.Length - 1)];
                        bgPaint.Color = mi == activeSearchMatchIndex
                            ? new SKColor(249, 115, 22, 200)
                            : new SKColor(234, 179, 8, 140);
                        DrawCharRangeRects(canvas, shaped, padX, y, cellH, cStart, cEnd, bgPaint);
                    }
                }

                // 3. Shaped run background spans + trailing background cells
                if (shaped is not null)
                {
                    foreach (var span in shaped.BackgroundSpans)
                    {
                        bgPaint.Color = span.Color;
                        canvas.DrawRect(padX + span.X, y, span.Width, cellH, bgPaint);
                    }
                }

                int bgStartCol = shaped?.LogicalTrimmedCellCount ?? 0;
                for (int c = bgStartCol; c < line.Cells.Length; c++)
                {
                    var cell = line.Cells[c];
                    bool rev = (cell.Attributes & CellAttributes.Reverse) != 0;
                    if (cell.Background.Kind != ColorKind.Default || rev)
                    {
                        var rgb = rev ? cell.Foreground.Resolve(palette, true) : cell.Background.Resolve(palette, false);
                        bgPaint.Color = new SKColor(rgb.R, rgb.G, rgb.B, 255);
                        canvas.DrawRect(padX + c * cellW, y, cellW + 0.5f, cellH, bgPaint);
                    }
                }

                // 4. HarfBuzz-shaped SKTextBlobs
                if (shaped is not null)
                {
                    foreach (var batch in shaped.DrawBatches)
                    {
                        fgPaint.Color = batch.ForegroundColor;
                        canvas.DrawText(batch.TextBlob, padX, y, fgPaint);

                        if (batch.Underline || batch.DoubleUnderline)
                        {
                            decoPaint.Color = batch.ForegroundColor;
                            float ulY = y + renderer.BaselineOffset + 2f;
                            canvas.DrawLine(padX + batch.StartX, ulY, padX + batch.EndX, ulY, decoPaint);
                            if (batch.DoubleUnderline)
                                canvas.DrawLine(padX + batch.StartX, ulY + 2f, padX + batch.EndX, ulY + 2f, decoPaint);
                        }

                        if (batch.Strikethrough)
                        {
                            decoPaint.Color = batch.ForegroundColor;
                            float stY = y + cellH * 0.52f;
                            canvas.DrawLine(padX + batch.StartX, stY, padX + batch.EndX, stY, decoPaint);
                        }
                    }
                }
            }

            // 5. Cursor aligned to HarfBuzz glyph position
            if (scrollOffset == 0 && cursorVisible && cursorRow >= 0 && cursorRow < lines.Count)
            {
                float cy = padY + cursorRow * cellH;
                float cx = ResolveCursorX(shapedLines[cursorRow], cursorCol, padX, cellW);
                var curRgb = palette.Cursor;
                bgPaint.Color = new SKColor(curRgb.R, curRgb.G, curRgb.B, 220);

                switch (cursorShape)
                {
                    case CursorShape.Block:
                        canvas.DrawRect(cx, cy, cellW, cellH, bgPaint);
                        break;
                    case CursorShape.Underline:
                        canvas.DrawRect(cx, cy + cellH - 2.5f, cellW, 2.5f, bgPaint);
                        break;
                    default:
                        canvas.DrawRect(cx, cy + 1f, 2.2f, cellH - 2f, bgPaint);
                        break;
                }
            }
        }

        private void RenderFallback(ImmediateDrawingContext context)
        {
            // Minimal fallback when running under headless non-Skia stub
        }

        private static float ResolveCursorX(HarfBuzzArabicRenderer.ShapedLineEntry? shaped, int cursorCol, float padX, float cellW)
        {
            if (shaped is null || shaped.CharVisualBounds.Length == 0)
                return padX + cursorCol * cellW;

            if (cursorCol < shaped.LogicalTrimmedCellCount && cursorCol < shaped.CellColToCharStart.Length)
            {
                int charIdx = Math.Clamp(shaped.CellColToCharStart[cursorCol], 0, shaped.CharVisualBounds.Length - 1);
                var b = shaped.CharVisualBounds[charIdx];
                if (b.Right > b.Left)
                    return padX + b.Left;
            }

            int extraCols = Math.Max(0, cursorCol - shaped.LogicalTrimmedCellCount);
            return padX + shaped.TotalWidth + extraCols * cellW;
        }

        private static void DrawCharRangeRects(
            SKCanvas canvas,
            HarfBuzzArabicRenderer.ShapedLineEntry shaped,
            float padX,
            float y,
            float cellH,
            int c0,
            int c1,
            SKPaint paint)
        {
            int lo = Math.Clamp(Math.Min(c0, c1), 0, shaped.CharVisualBounds.Length - 1);
            int hi = Math.Clamp(Math.Max(c0, c1), 0, shaped.CharVisualBounds.Length - 1);
            for (int i = lo; i <= hi; i++)
            {
                var b = shaped.CharVisualBounds[i];
                if (b.Right > b.Left)
                    canvas.DrawRect(padX + b.Left, y, b.Right - b.Left, cellH, paint);
            }
        }
    }
}
