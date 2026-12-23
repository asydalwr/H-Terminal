// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.TextFormatting;
using System.Windows.Threading;
using HTerminal.Arabic;
using HTerminal.Configuration;
using HTerminal.Core.Models;
using HTerminal.Engine;
using HTerminal.Platform.Windows;
using HTerminal.Services;

namespace HTerminal.Rendering;

/// <summary>
/// High-performance DirectWrite-backed WPF terminal viewport with:
/// - DirectWrite TextFormatter line layout (authentic OpenType Arabic shaping &amp; GPOS Harakat)
/// - Bounded LRU cache of formatted TextLine objects + frozen Brush/Typeface cache (zero per-frame allocations)
/// - Pixel-exact visual hit-testing and text bounds for Arabic/mixed selection, cursor, search &amp; URLs
/// - Cluster-aligned logical copy/paste (never reverses or corrupts Arabic)
/// - Native Windows Arabic IME support + SGR mouse reporting
/// </summary>
public sealed class TerminalViewportControl : FrameworkElement
{
    private const double PadX = 8.0;
    private const double PadY = 6.0;
    private const int MaxCachedLines = 256;

    private sealed class CachedLineEntry : IDisposable
    {
        public required long Revision { get; init; }
        public required string LogicalText { get; init; }
        public required TextLine FormattedLine { get; init; }
        public required int[] CellColToCharStart { get; init; }
        public required int[] CharIndexToCellCol { get; init; }
        public required int LogicalTrimmedCellCount { get; init; }
        public long LastUsedTick { get; set; }

        public void Dispose() => FormattedLine.Dispose();
    }

    private sealed class TerminalRunProps : TextRunProperties
    {
        private readonly Typeface _typeface;
        private readonly double _fontSize;
        private readonly Brush _foreground;
        private readonly Brush? _background;
        private readonly TextDecorationCollection? _decorations;
        private readonly CultureInfo _culture;

        public TerminalRunProps(
            Typeface typeface,
            double fontSize,
            Brush foreground,
            Brush? background,
            TextDecorationCollection? decorations,
            CultureInfo culture)
        {
            _typeface = typeface;
            _fontSize = fontSize;
            _foreground = foreground;
            _background = background;
            _decorations = decorations;
            _culture = culture;
        }

        public override Typeface Typeface => _typeface;
        public override double FontRenderingEmSize => _fontSize;
        public override double FontHintingEmSize => _fontSize;
        public override TextDecorationCollection? TextDecorations => _decorations;
        public override Brush ForegroundBrush => _foreground;
        public override Brush? BackgroundBrush => _background;
        public override CultureInfo CultureInfo => _culture;
        public override TextEffectCollection? TextEffects => null;
    }

    private sealed class TerminalParaProps : TextParagraphProperties
    {
        private readonly FlowDirection _flowDirection;
        private readonly TextRunProperties _defaultProps;
        private readonly double _lineHeight;

        public TerminalParaProps(FlowDirection flowDirection, TextRunProperties defaultProps, double lineHeight)
        {
            _flowDirection = flowDirection;
            _defaultProps = defaultProps;
            _lineHeight = lineHeight;
        }

        public override FlowDirection FlowDirection => _flowDirection;
        public override TextAlignment TextAlignment => TextAlignment.Left;
        public override double LineHeight => _lineHeight;
        public override bool FirstLineInParagraph => true;
        public override TextRunProperties DefaultTextRunProperties => _defaultProps;
        public override TextWrapping TextWrapping => TextWrapping.NoWrap;
        public override TextMarkerProperties? TextMarkerProperties => null;
        public override double Indent => 0;
    }

    private sealed class TerminalLineTextSource : TextSource
    {
        private readonly string _text;
        private readonly List<(int Start, int Length, TerminalRunProps Props)> _runs;

        public TerminalLineTextSource(string text, List<(int Start, int Length, TerminalRunProps Props)> runs)
        {
            _text = text;
            _runs = runs;
        }

        public override TextRun GetTextRun(int textSourceCharacterIndex)
        {
            if (textSourceCharacterIndex >= _text.Length)
                return new TextEndOfParagraph(1);

            for (int i = 0; i < _runs.Count; i++)
            {
                var r = _runs[i];
                if (textSourceCharacterIndex >= r.Start && textSourceCharacterIndex < r.Start + r.Length)
                {
                    int remaining = (r.Start + r.Length) - textSourceCharacterIndex;
                    return new TextCharacters(_text, textSourceCharacterIndex, remaining, r.Props);
                }
            }

            return new TextEndOfParagraph(1);
        }

        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int textSourceCharacterIndexLimit) =>
            new(0, new CultureSpecificCharacterBufferRange(CultureInfo.InvariantCulture, CharacterBufferRange.Empty));

        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int textSourceCharacterIndex) =>
            textSourceCharacterIndex;
    }

    private readonly DispatcherTimer _renderTimer;
    private readonly TextFormatter _textFormatter = TextFormatter.Create(TextFormattingMode.Ideal);
    private readonly Dictionary<TerminalLine, CachedLineEntry> _lineCache = new();
    private readonly Dictionary<uint, SolidColorBrush> _brushCache = new();
    private readonly StringBuilder _typedCommandBuffer = new();

    private TerminalSession? _session;
    private AppSettings _settings = SettingsService.CreateDefaultSettings();
    private TerminalTheme _theme = ThemeCatalog.BuiltInThemes[0];
    private ColorPalette _palette = ThemeCatalog.BuiltInThemes[0].ToPalette();
    private ImageSource? _backgroundImage;

    private FontFamily _primaryFontFamily = new("Cascadia Mono, Consolas, Segoe UI");
    private FontFamily _arabicFontFamily = new("Courier New, Segoe UI, Tahoma");
    private Typeface[] _primaryTypefaces = [];
    private Typeface[] _arabicTypefaces = [];
    private bool _primarySupportsArabic;
    private TextDecorationCollection? _doubleUnderlineDecorations;

    private double _cellWidth = 8.4;
    private double _cellHeight = 18.0;
    private double _dpiScale = 1.0;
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
    public event EventHandler? PaneFocused;

    public TerminalSession? Session => _session;
    public int CurrentColumns { get; private set; } = 120;
    public int CurrentRows { get; private set; } = 32;

    public TerminalViewportControl()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        Cursor = Cursors.IBeam;

        // Enable native Windows IME for Arabic & English typing
        InputMethod.SetIsInputMethodEnabled(this, true);

        _renderTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _renderTimer.Tick += (_, _) =>
        {
            if (_dirty)
            {
                _dirty = false;
                InvalidateVisual();
            }
        };

        Loaded += (_, _) =>
        {
            UpdateDpiAndMetrics();
            ResizeSessionToViewport();
            if (!_renderTimer.IsEnabled)
                _renderTimer.Start();
            _dirty = true;
            InvalidateVisual();
        };

        Unloaded += (_, _) =>
        {
            _renderTimer.Stop();
            ClearLineCache();
        };

        RebuildTypefaces();
    }

    public void AttachSession(TerminalSession session)
    {
        if (_session is not null)
            _session.OutputUpdated -= OnSessionOutputUpdated;

        _session = session;
        _scrollOffset = 0;
        _hasSelection = false;
        ClearLineCache();

        _session.OutputUpdated += OnSessionOutputUpdated;
        ResizeSessionToViewport();
        RequestRender();
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        _theme = ThemeCatalog.ResolveTheme(settings);
        _palette = _theme.ToPalette();
        _brushCache.Clear();
        ClearLineCache();

        RebuildTypefaces();
        LoadBackgroundImage(settings.BackgroundImagePath);
        UpdateDpiAndMetrics();
        ResizeSessionToViewport();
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
        if (_searchMatches.Count == 0) return (0, 0);
        _activeSearchMatchIndex = (_activeSearchMatchIndex + delta + _searchMatches.Count) % _searchMatches.Count;
        ScrollToActiveMatch();
        RequestRender();
        return (_activeSearchMatchIndex + 1, _searchMatches.Count);
    }

    public int SearchMatchCount => _searchMatches.Count;

    public string CopySelectedText()
    {
        if (!_hasSelection || _session is null)
            return string.Empty;

        var selection = new TerminalSelection(_selStart, _selEnd);
        var (top, bottom) = selection.Normalized();

        var lines = _session.ReadState(s => s.ActiveBuffer.GetViewportSnapshot(_scrollOffset));
        var sb = new StringBuilder();

        for (int r = Math.Max(0, top.Row); r <= Math.Min(lines.Count - 1, bottom.Row); r++)
        {
            var line = lines[r];
            string logical = line.GetLogicalText();
            if (string.IsNullOrEmpty(logical))
            {
                if (r < bottom.Row) sb.AppendLine();
                continue;
            }

            int startChar = r == top.Row ? Math.Clamp(top.Column, 0, logical.Length - 1) : 0;
            int endChar = r == bottom.Row ? Math.Clamp(bottom.Column, 0, logical.Length - 1) : logical.Length - 1;
            if (startChar > endChar && r == top.Row && r == bottom.Row)
                (startChar, endChar) = (endChar, startChar);

            // Extract exact logical text aligned to grapheme clusters (never reversed or broken!)
            string extracted = VisualLineLayout.ExtractLogicalRangeClusterAligned(logical, startChar, endChar);
            if (r < bottom.Row && !line.IsWrapped) sb.AppendLine(extracted);
            else sb.Append(extracted);
        }

        string text = sb.ToString();
        if (!string.IsNullOrEmpty(text))
        {
            try { Clipboard.SetText(text); } catch { }
        }
        return text;
    }

    public async Task PasteFromClipboardAsync()
    {
        if (_session is null || !Clipboard.ContainsText())
            return;

        string text = Clipboard.GetText();
        var assessment = SecurityGuard.EvaluatePaste(text, _settings);
        if (assessment.RequiresConfirmation)
        {
            var result = MessageBox.Show(
                assessment.WarningMessage,
                "H-Terminal — تنبيه أمان اللصق",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;
        }

        await _session.SendPasteAsync(text);
    }

    public string ExportAllLogicalText() =>
        _session?.ReadState(s => s.ActiveBuffer.DumpAllLogicalText()) ?? string.Empty;

    private void ScrollToActiveMatch()
    {
        if (_session is null || _activeSearchMatchIndex < 0 || _activeSearchMatchIndex >= _searchMatches.Count)
            return;

        var (absLine, _, _) = _searchMatches[_activeSearchMatchIndex];
        int total = _session.ReadState(s => s.ActiveBuffer.TotalLineCount);
        int targetOffset = Math.Max(0, (total - CurrentRows) - Math.Max(0, absLine - CurrentRows / 2));
        _scrollOffset = Math.Clamp(targetOffset, 0, Math.Max(0, total - CurrentRows));
    }

    private void OnSessionOutputUpdated(object? sender, EventArgs e) => _dirty = true;
    private void RequestRender() => _dirty = true;

    private void RebuildTypefaces()
    {
        _primaryFontFamily = new FontFamily(string.IsNullOrWhiteSpace(_settings.FontFamily)
            ? "Cascadia Mono, Consolas, Segoe UI"
            : _settings.FontFamily);
        _arabicFontFamily = new FontFamily(string.IsNullOrWhiteSpace(_settings.ArabicFallbackFontFamily)
            ? "Courier New, Segoe UI, Tahoma"
            : _settings.ArabicFallbackFontFamily);

        _primarySupportsArabic = DirectWriteInterop.FontSupportsArabic(_settings.FontFamily);

        _primaryTypefaces =
        [
            new Typeface(_primaryFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            new Typeface(_primaryFontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            new Typeface(_primaryFontFamily, FontStyles.Italic, FontWeights.Normal, FontStretches.Normal),
            new Typeface(_primaryFontFamily, FontStyles.Italic, FontWeights.Bold, FontStretches.Normal)
        ];

        _arabicTypefaces =
        [
            new Typeface(_arabicFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            new Typeface(_arabicFontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            new Typeface(_arabicFontFamily, FontStyles.Italic, FontWeights.Normal, FontStretches.Normal),
            new Typeface(_arabicFontFamily, FontStyles.Italic, FontWeights.Bold, FontStretches.Normal)
        ];

        _doubleUnderlineDecorations = new TextDecorationCollection
        {
            new TextDecoration(TextDecorationLocation.Underline, null, 0, TextDecorationUnit.FontRecommended, TextDecorationUnit.FontRecommended),
            new TextDecoration(TextDecorationLocation.Underline, null, 2.0, TextDecorationUnit.Pixel, TextDecorationUnit.FontRecommended)
        };
        _doubleUnderlineDecorations.Freeze();
    }

    private void LoadBackgroundImage(string? path)
    {
        _backgroundImage = null;
        if (string.IsNullOrWhiteSpace(path))
            return;
        string expanded = HTerminal.Core.AppPaths.ExpandPathVariables(path);
        if (!SecurityGuard.IsSafeBackgroundImagePath(expanded))
            return;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(expanded, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            _backgroundImage = bmp;
        }
        catch { }
    }

    private void UpdateDpiAndMetrics()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        _dpiScale = Math.Max(1.0, dpi.PixelsPerDip);

        var typeface = _primaryTypefaces.Length > 0
            ? _primaryTypefaces[0]
            : new Typeface(_primaryFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        var sample = new FormattedText(
            "M",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            _settings.FontSize,
            Brushes.White,
            _dpiScale);

        _cellWidth = Math.Max(6.0, sample.WidthIncludingTrailingWhitespace);
        _cellHeight = Math.Max(12.0, sample.Height * _settings.LineHeightMultiplier);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        ClearLineCache();
        ResizeSessionToViewport();
        RequestRender();
    }

    private void ResizeSessionToViewport()
    {
        if (ActualWidth < 32 || ActualHeight < 32) return;
        int cols = Math.Max(10, (int)Math.Floor((ActualWidth - PadX * 2) / _cellWidth));
        int rows = Math.Max(4, (int)Math.Floor((ActualHeight - PadY * 2) / _cellHeight));

        if (cols != CurrentColumns || rows != CurrentRows)
        {
            CurrentColumns = cols;
            CurrentRows = rows;
            _session?.Resize(cols, rows);
            StatusInfoChanged?.Invoke(this, $"{cols}×{rows}");
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        _frameTick++;

        var bgRgb = _palette.Background;
        byte alpha = (byte)Math.Clamp((int)(_settings.BackgroundOpacity * 255), 40, 255);
        dc.DrawRectangle(GetFrozenBrush(alpha, bgRgb.R, bgRgb.G, bgRgb.B), null, new Rect(0, 0, ActualWidth, ActualHeight));

        if (_backgroundImage is not null)
        {
            dc.PushOpacity(Math.Clamp(_settings.BackgroundImageOpacity, 0.05, 0.85));
            dc.DrawImage(_backgroundImage, new Rect(0, 0, ActualWidth, ActualHeight));
            dc.Pop();
        }

        if (_session is null) return;

        var snapshot = _session.ReadState(s => (
            Lines: s.ActiveBuffer.GetViewportSnapshot(_scrollOffset),
            CursorRow: s.CursorRow,
            CursorCol: s.CursorCol,
            CursorVisible: s.CursorVisible,
            CursorShape: s.PreferredCursorShape != CursorShape.Bar ? s.PreferredCursorShape : _settings.CursorShape,
            TotalLines: s.ActiveBuffer.TotalLineCount));

        var selRgb = _palette.Selection;
        var selBrush = GetFrozenBrush(115, selRgb.R, selRgb.G, selRgb.B);
        var searchBrush = GetFrozenBrush(140, 234, 179, 8);
        var activeSearchBrush = GetFrozenBrush(200, 249, 115, 22);

        int viewportTopAbs = Math.Max(0, snapshot.TotalLines - CurrentRows - _scrollOffset);

        for (int r = 0; r < snapshot.Lines.Count; r++)
        {
            var line = snapshot.Lines[r];
            double y = PadY + r * _cellHeight;
            var cached = GetOrBuildFormattedLine(line);

            // 1. Draw selection highlights using DirectWrite GetTextBounds (accurate for Arabic & mixed text)
            if (_hasSelection)
            {
                var (top, bottom) = new TerminalSelection(_selStart, _selEnd).Normalized();
                if (r >= top.Row && r <= bottom.Row)
                {
                    if (cached is not null && cached.LogicalText.Length > 0)
                    {
                        int c0 = r == top.Row ? Math.Clamp(top.Column, 0, cached.LogicalText.Length - 1) : 0;
                        int c1 = r == bottom.Row ? Math.Clamp(bottom.Column, 0, cached.LogicalText.Length - 1) : cached.LogicalText.Length - 1;
                        if (c0 > c1 && r == top.Row && r == bottom.Row) (c0, c1) = (c1, c0);
                        DrawLogicalRangeHighlight(dc, cached.FormattedLine, y, c0, (c1 - c0) + 1, selBrush);
                    }
                    else if (r > top.Row && r < bottom.Row)
                    {
                        dc.DrawRectangle(selBrush, null, new Rect(PadX, y, Math.Max(_cellWidth, ActualWidth - PadX * 2), _cellHeight));
                    }
                }
            }

            // 2. Draw search match highlights mapped via CellColToCharStart -> DirectWrite GetTextBounds
            int absRow = viewportTopAbs + r;
            if (cached is not null && _searchMatches.Count > 0)
            {
                for (int mi = 0; mi < _searchMatches.Count; mi++)
                {
                    var m = _searchMatches[mi];
                    if (m.AbsoluteLine != absRow) continue;

                    int startChar = CellToCharOffset(cached, m.Column);
                    int endChar = CellToCharOffset(cached, m.Column + m.Length - 1);
                    int len = Math.Max(1, (endChar - startChar) + 1);
                    var brush = mi == _activeSearchMatchIndex ? activeSearchBrush : searchBrush;
                    DrawLogicalRangeHighlight(dc, cached.FormattedLine, y, startChar, len, brush);
                }
            }

            // 3. Draw background rectangles for trailing/empty colored cells beyond trimmed text
            int bgStartCol = cached?.LogicalTrimmedCellCount ?? 0;
            for (int c = bgStartCol; c < line.Cells.Length; c++)
            {
                var cell = line.Cells[c];
                bool reverse = (cell.Attributes & CellAttributes.Reverse) != 0;
                if (cell.Background.Kind != ColorKind.Default || reverse)
                {
                    var rgb = reverse ? cell.Foreground.Resolve(_palette, true) : cell.Background.Resolve(_palette, false);
                    var cellBg = GetFrozenBrush(255, rgb.R, rgb.G, rgb.B);
                    dc.DrawRectangle(cellBg, null, new Rect(PadX + c * _cellWidth, y, _cellWidth + 0.5, _cellHeight));
                }
            }

            // 4. Draw the DirectWrite formatted line (with per-run foreground, background, bold/italic/underline/links)
            if (cached is not null)
            {
                cached.FormattedLine.Draw(dc, new Point(PadX, y), InvertAxes.None);
            }
        }

        // 5. Draw cursor aligned accurately with DirectWrite glyph position
        if (_scrollOffset == 0 && snapshot.CursorVisible && snapshot.CursorRow >= 0 && snapshot.CursorRow < snapshot.Lines.Count)
        {
            var curLine = snapshot.Lines[snapshot.CursorRow];
            var curCached = GetOrBuildFormattedLine(curLine);
            double cy = PadY + snapshot.CursorRow * _cellHeight;
            double cx = ResolveVisualCursorX(curCached, snapshot.CursorCol);

            var curRgb = _palette.Cursor;
            var curBrush = GetFrozenBrush(220, curRgb.R, curRgb.G, curRgb.B);

            Rect cursorRect = snapshot.CursorShape switch
            {
                CursorShape.Block => new Rect(cx, cy, _cellWidth, _cellHeight),
                CursorShape.Underline => new Rect(cx, cy + _cellHeight - 2.5, _cellWidth, 2.5),
                _ => new Rect(cx, cy + 1, 2.2, _cellHeight - 2)
            };
            dc.DrawRectangle(curBrush, null, cursorRect);
        }
    }

    private double ResolveVisualCursorX(CachedLineEntry? cached, int cursorCol)
    {
        if (cached is null || cached.LogicalText.Length == 0)
            return PadX + cursorCol * _cellWidth;

        if (cursorCol < cached.LogicalTrimmedCellCount)
        {
            int charIdx = CellToCharOffset(cached, cursorCol);
            var bounds = cached.FormattedLine.GetTextBounds(charIdx, 1);
            if (bounds is { Count: > 0 })
                return PadX + bounds[0].Rectangle.Left;
        }

        double endX = PadX + cached.FormattedLine.WidthIncludingTrailingWhitespace;
        int extraCols = Math.Max(0, cursorCol - cached.LogicalTrimmedCellCount);
        return endX + extraCols * _cellWidth;
    }

    private static int CellToCharOffset(CachedLineEntry cached, int col)
    {
        if (cached.CellColToCharStart.Length == 0) return 0;
        int c = Math.Clamp(col, 0, cached.CellColToCharStart.Length - 1);
        return Math.Clamp(cached.CellColToCharStart[c], 0, Math.Max(0, cached.LogicalText.Length - 1));
    }

    private static void DrawLogicalRangeHighlight(
        DrawingContext dc,
        TextLine textLine,
        double y,
        int startChar,
        int length,
        Brush brush)
    {
        if (length <= 0) return;
        var bounds = textLine.GetTextBounds(startChar, length);
        if (bounds is null) return;

        foreach (var b in bounds)
        {
            if (b.Rectangle.Width > 0)
            {
                dc.DrawRectangle(brush, null, new Rect(PadX + b.Rectangle.X, y, b.Rectangle.Width, b.Rectangle.Height));
            }
        }
    }

    private CachedLineEntry? GetOrBuildFormattedLine(TerminalLine line)
    {
        if (_lineCache.TryGetValue(line, out var existing) && existing.Revision == line.Revision)
        {
            existing.LastUsedTick = _frameTick;
            return existing;
        }

        if (existing is not null)
        {
            existing.Dispose();
            _lineCache.Remove(line);
        }

        if (_lineCache.Count >= MaxCachedLines)
            EvictOldestCacheEntries();

        string logical = line.GetLogicalText();
        if (string.IsNullOrEmpty(logical))
            return null;

        int endCell = line.Cells.Length;
        while (endCell > 0 && line.Cells[endCell - 1].IsEmpty)
            endCell--;

        var cellToChar = new int[line.Cells.Length];
        var charToCell = new int[logical.Length];
        var runs = new List<(int Start, int Length, TerminalRunProps Props)>();

        int charPos = 0;
        int runStart = 0;
        TerminalRunProps? currentRunProps = null;

        for (int c = 0; c < endCell; c++)
        {
            cellToChar[c] = charPos;
            if (line.Cells[c].IsWideContinuation)
                continue;

            var cell = line.Cells[c];
            string content = string.IsNullOrEmpty(cell.Content) ? " " : cell.Content;
            int len = content.Length;

            for (int k = 0; k < len && charPos + k < charToCell.Length; k++)
                charToCell[charPos + k] = c;

            bool isArabicRun = !_primarySupportsArabic && ArabicUnicode.ContainsArabic(content);
            var props = CreateRunProps(cell, isArabicRun);

            if (currentRunProps is null)
            {
                currentRunProps = props;
                runStart = charPos;
            }
            else if (!AreRunPropsEquivalent(currentRunProps, props))
            {
                runs.Add((runStart, charPos - runStart, currentRunProps));
                currentRunProps = props;
                runStart = charPos;
            }

            charPos += len;
        }

        for (int c = endCell; c < line.Cells.Length; c++)
            cellToChar[c] = charPos;

        if (currentRunProps is not null && charPos > runStart)
            runs.Add((runStart, charPos - runStart, currentRunProps));

        if (runs.Count == 0)
            return null;

        string renderText = logical;
        var renderRuns = runs;
        if (!_settings.EnableBidiLayout || !_settings.EnableArabicShaping)
        {
            var layout = new ArabicTextLayoutEngine().LayoutLine(
                logical,
                enableBidi: _settings.EnableBidiLayout,
                enableArabicShaping: _settings.EnableArabicShaping);

            var sb = new StringBuilder(logical.Length);
            var rebuiltRuns = new List<(int Start, int Length, TerminalRunProps Props)>();
            var rebuiltCharToCell = new List<int>(logical.Length);
            int visualPos = 0;
            int activeStart = 0;
            TerminalRunProps? activeProps = null;

            foreach (var seg in layout.VisualSegments)
            {
                int srcStart = Math.Clamp(seg.LogicalStart, 0, Math.Max(0, line.Cells.Length - 1));
                int srcCol = srcStart < charToCell.Length ? charToCell[srcStart] : srcStart;
                srcCol = Math.Clamp(srcCol, 0, Math.Max(0, endCell - 1));

                foreach (char ch in seg.VisualText)
                {
                    bool isAr = !_primarySupportsArabic && ArabicUnicode.ContainsArabic([ch]);
                    var segProps = CreateRunProps(line.Cells[srcCol], isAr);
                    if (activeProps is null)
                    {
                        activeProps = segProps;
                        activeStart = visualPos;
                    }
                    else if (!AreRunPropsEquivalent(activeProps, segProps))
                    {
                        rebuiltRuns.Add((activeStart, visualPos - activeStart, activeProps));
                        activeProps = segProps;
                        activeStart = visualPos;
                    }

                    sb.Append(ch);
                    rebuiltCharToCell.Add(srcCol);
                    visualPos++;
                }
            }

            if (activeProps is not null && visualPos > activeStart)
                rebuiltRuns.Add((activeStart, visualPos - activeStart, activeProps));

            if (sb.Length > 0 && rebuiltRuns.Count > 0)
            {
                renderText = sb.ToString();
                renderRuns = rebuiltRuns;
                charToCell = rebuiltCharToCell.ToArray();
            }
        }

        var source = new TerminalLineTextSource(renderText, renderRuns);
        double maxWidth = Math.Max(400.0, ActualWidth > 0 ? ActualWidth * 4 : 4096.0);
        var paraProps = new TerminalParaProps(FlowDirection.LeftToRight, renderRuns[0].Props, _cellHeight);
        var formattedLine = _textFormatter.FormatLine(source, 0, maxWidth, paraProps, null);

        var entry = new CachedLineEntry
        {
            Revision = line.Revision,
            LogicalText = logical,
            FormattedLine = formattedLine,
            CellColToCharStart = cellToChar,
            CharIndexToCellCol = charToCell,
            LogicalTrimmedCellCount = endCell,
            LastUsedTick = _frameTick
        };

        _lineCache[line] = entry;
        return entry;
    }

    private TerminalRunProps CreateRunProps(TerminalCell cell, bool useArabicFont)
    {
        bool reverse = (cell.Attributes & CellAttributes.Reverse) != 0;
        bool hidden = (cell.Attributes & CellAttributes.Hidden) != 0;
        bool dim = (cell.Attributes & CellAttributes.Dim) != 0;

        var fgRgb = reverse ? cell.Background.Resolve(_palette, false) : cell.Foreground.Resolve(_palette, true);
        if (dim)
            fgRgb = ((byte)(fgRgb.R * 0.65), (byte)(fgRgb.G * 0.65), (byte)(fgRgb.B * 0.65));

        byte fgAlpha = hidden ? (byte)0 : (byte)255;
        var fgBrush = GetFrozenBrush(fgAlpha, fgRgb.R, fgRgb.G, fgRgb.B);

        Brush? bgBrush = null;
        if (cell.Background.Kind != ColorKind.Default || reverse)
        {
            var bgRgb = reverse ? cell.Foreground.Resolve(_palette, true) : cell.Background.Resolve(_palette, false);
            bgBrush = GetFrozenBrush(255, bgRgb.R, bgRgb.G, bgRgb.B);
        }

        int styleIdx = ((cell.Attributes & CellAttributes.Bold) != 0 ? 1 : 0)
                     | ((cell.Attributes & CellAttributes.Italic) != 0 ? 2 : 0);
        var tf = useArabicFont ? _arabicTypefaces[styleIdx] : _primaryTypefaces[styleIdx];

        TextDecorationCollection? decs = null;
        if ((cell.Attributes & CellAttributes.DoubleUnderline) != 0)
            decs = _doubleUnderlineDecorations;
        else if ((cell.Attributes & CellAttributes.Underline) != 0 || cell.HyperlinkId > 0)
            decs = TextDecorations.Underline;
        else if ((cell.Attributes & CellAttributes.Strikethrough) != 0)
            decs = TextDecorations.Strikethrough;

        var culture = useArabicFont ? CultureInfo.GetCultureInfo("ar-SA") : CultureInfo.InvariantCulture;
        return new TerminalRunProps(tf, _settings.FontSize, fgBrush, bgBrush, decs, culture);
    }

    private static bool AreRunPropsEquivalent(TerminalRunProps a, TerminalRunProps b) =>
        ReferenceEquals(a.Typeface, b.Typeface) &&
        ReferenceEquals(a.ForegroundBrush, b.ForegroundBrush) &&
        ReferenceEquals(a.BackgroundBrush, b.BackgroundBrush) &&
        ReferenceEquals(a.TextDecorations, b.TextDecorations) &&
        Equals(a.CultureInfo, b.CultureInfo);

    private SolidColorBrush GetFrozenBrush(byte a, byte r, byte g, byte b)
    {
        uint key = ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b;
        if (_brushCache.TryGetValue(key, out var cached))
            return cached;

        if (_brushCache.Count > 512)
            _brushCache.Clear();

        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        _brushCache[key] = brush;
        return brush;
    }

    private void EvictOldestCacheEntries()
    {
        var oldest = _lineCache.OrderBy(kv => kv.Value.LastUsedTick).Take(MaxCachedLines / 3).ToList();
        foreach (var item in oldest)
        {
            item.Value.Dispose();
            _lineCache.Remove(item.Key);
        }
    }

    private void ClearLineCache()
    {
        foreach (var entry in _lineCache.Values)
            entry.Dispose();
        _lineCache.Clear();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        PaneFocused?.Invoke(this, EventArgs.Empty);

        var pos = e.GetPosition(this);
        if (_settings.EnableClickableUrls && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (TryOpenUrlAtPoint(pos))
            {
                e.Handled = true;
                return;
            }
        }

        if (TryForwardMouseEvent(pos, buttonCode: 0, pressed: true))
        {
            e.Handled = true;
            return;
        }

        var coord = HitTestLogicalChar(pos);
        _isSelecting = true;
        _selStart = coord;
        _selEnd = coord;
        _hasSelection = false;
        CaptureMouse();
        RequestRender();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);

        if (!_isSelecting)
        {
            if (_settings.EnableClickableUrls && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && IsPointOverUrl(pos))
                Cursor = Cursors.Hand;
            else
                Cursor = Cursors.IBeam;
            return;
        }

        _selEnd = HitTestLogicalChar(pos);
        _hasSelection = _selStart != _selEnd;
        RequestRender();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);

        if (!_isSelecting)
        {
            _ = TryForwardMouseEvent(e.GetPosition(this), buttonCode: 0, pressed: false);
            return;
        }

        _isSelecting = false;
        ReleaseMouseCapture();

        if (_hasSelection && _settings.CopyOnSelect)
            CopySelectedText();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_session is null) return;

        bool sgrMouse = _session.ReadState(s => s.MouseTrackingMode > 0 && s.SgrMouseMode);
        if (sgrMouse)
        {
            int col = Math.Clamp((int)((e.GetPosition(this).X - PadX) / _cellWidth) + 1, 1, CurrentColumns);
            int row = Math.Clamp((int)((e.GetPosition(this).Y - PadY) / _cellHeight) + 1, 1, CurrentRows);
            int btn = e.Delta > 0 ? 64 : 65;
            _ = _session.SendBytesAsync(InputEncoder.EncodeMouseSgr(btn, col, row, isPressed: true));
            e.Handled = true;
            return;
        }

        int maxScroll = _session.ReadState(s => s.ActiveBuffer.ScrollbackCount);
        int deltaLines = e.Delta > 0 ? 3 : -3;
        _scrollOffset = Math.Clamp(_scrollOffset + deltaLines, 0, maxScroll);
        RequestRender();
        e.Handled = true;
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        base.OnTextInput(e);
        if (_session is null || string.IsNullOrEmpty(e.Text)) return;

        _scrollOffset = 0;
        _hasSelection = false;

        if (e.Text == "\r" || e.Text == "\n")
        {
            string cmd = _typedCommandBuffer.ToString();
            _typedCommandBuffer.Clear();
            if (!string.IsNullOrWhiteSpace(cmd))
                CommandSubmitted?.Invoke(this, cmd);
        }
        else if (e.Text == "\b")
        {
            if (_typedCommandBuffer.Length > 0) _typedCommandBuffer.Length--;
        }
        else if (!char.IsControl(e.Text[0]))
        {
            _typedCommandBuffer.Append(e.Text);
        }

        _ = _session.SendTextAsync(e.Text);
        e.Handled = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_session is null) return;

        var mods = TerminalModifiers.None;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods |= TerminalModifiers.Control;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods |= TerminalModifiers.Shift;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods |= TerminalModifiers.Alt;

        // Ctrl+Break / Ctrl+Pause interrupt
        if ((mods & TerminalModifiers.Control) != 0 && (e.Key == Key.Cancel || e.Key == Key.Pause))
        {
            _typedCommandBuffer.Clear();
            _ = _session.SendCtrlBreakAsync();
            e.Handled = true;
            return;
        }

        if (mods == (TerminalModifiers.Control | TerminalModifiers.Shift))
        {
            if (e.Key == Key.C) { CopySelectedText(); e.Handled = true; return; }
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
                CopySelectedText();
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

        if ((mods & TerminalModifiers.Alt) != 0 &&
            (mods & TerminalModifiers.Control) == 0 &&
            e.Key >= Key.A && e.Key <= Key.Z)
        {
            char letter = (char)(((mods & TerminalModifiers.Shift) != 0 ? 'A' : 'a') + (e.Key - Key.A));
            _ = _session.SendBytesAsync([0x1B, (byte)letter]);
            e.Handled = true;
            return;
        }

        TerminalKey? mapped = e.Key switch
        {
            Key.Enter => TerminalKey.Enter,
            Key.Back => TerminalKey.Backspace,
            Key.Tab => TerminalKey.Tab,
            Key.Escape => TerminalKey.Escape,
            Key.Up => TerminalKey.Up,
            Key.Down => TerminalKey.Down,
            Key.Left => TerminalKey.Left,
            Key.Right => TerminalKey.Right,
            Key.Home => TerminalKey.Home,
            Key.End => TerminalKey.End,
            Key.Insert => TerminalKey.Insert,
            Key.Delete => TerminalKey.Delete,
            Key.PageUp => TerminalKey.PageUp,
            Key.PageDown => TerminalKey.PageDown,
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

        if (mapped.HasValue)
        {
            if (mapped.Value == TerminalKey.Enter)
            {
                string cmd = _typedCommandBuffer.ToString();
                _typedCommandBuffer.Clear();
                if (!string.IsNullOrWhiteSpace(cmd))
                    CommandSubmitted?.Invoke(this, cmd);
            }
            _scrollOffset = 0;
            _ = _session.SendKeyAsync(mapped.Value, mods);
            e.Handled = true;
        }
    }

    private bool TryForwardMouseEvent(Point pt, int buttonCode, bool pressed)
    {
        if (_session is null) return false;
        bool sgr = _session.ReadState(s => s.MouseTrackingMode > 0 && s.SgrMouseMode);
        if (!sgr) return false;

        int col = Math.Clamp((int)((pt.X - PadX) / _cellWidth) + 1, 1, CurrentColumns);
        int row = Math.Clamp((int)((pt.Y - PadY) / _cellHeight) + 1, 1, CurrentRows);
        _ = _session.SendBytesAsync(InputEncoder.EncodeMouseSgr(buttonCode, col, row, pressed));
        return true;
    }

    private TerminalCoordinate HitTestLogicalChar(Point pt)
    {
        int row = Math.Clamp((int)((pt.Y - PadY) / _cellHeight), 0, Math.Max(0, CurrentRows - 1));
        if (_session is null)
            return new TerminalCoordinate(row, 0);

        var lines = _session.ReadState(s => s.ActiveBuffer.GetViewportSnapshot(_scrollOffset));
        if (row >= lines.Count)
            return new TerminalCoordinate(row, 0);

        var line = lines[row];
        var cached = GetOrBuildFormattedLine(line);
        if (cached is null || cached.LogicalText.Length == 0)
            return new TerminalCoordinate(row, 0);

        double dist = Math.Clamp(pt.X - PadX, 0, Math.Max(0, cached.FormattedLine.WidthIncludingTrailingWhitespace));
        var hit = cached.FormattedLine.GetCharacterHitFromDistance(dist);
        int charIdx = Math.Clamp(hit.FirstCharacterIndex, 0, cached.LogicalText.Length - 1);
        return new TerminalCoordinate(row, charIdx);
    }

    private bool IsPointOverUrl(Point pt) => ResolveUrlAtPoint(pt) is not null;

    private bool TryOpenUrlAtPoint(Point pt)
    {
        string? url = ResolveUrlAtPoint(pt);
        if (string.IsNullOrEmpty(url) || !SecurityGuard.IsSafeHttpUrl(url))
            return false;

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private string? ResolveUrlAtPoint(Point pt)
    {
        if (_session is null) return null;
        int row = Math.Clamp((int)((pt.Y - PadY) / _cellHeight), 0, Math.Max(0, CurrentRows - 1));
        var lines = _session.ReadState(s => s.ActiveBuffer.GetViewportSnapshot(_scrollOffset));
        if (row >= lines.Count) return null;

        var line = lines[row];
        var cached = GetOrBuildFormattedLine(line);
        if (cached is null || cached.LogicalText.Length == 0) return null;

        double relX = pt.X - PadX;
        if (relX < 0 || relX > cached.FormattedLine.WidthIncludingTrailingWhitespace)
            return null;

        var hit = cached.FormattedLine.GetCharacterHitFromDistance(relX);
        int charIdx = Math.Clamp(hit.FirstCharacterIndex, 0, cached.LogicalText.Length - 1);
        int col = cached.CharIndexToCellCol.Length > charIdx
            ? cached.CharIndexToCellCol[charIdx]
            : Math.Clamp(charIdx, 0, line.Cells.Length - 1);

        int linkId = line.Cells[col].HyperlinkId;
        if (linkId > 0)
        {
            string? oscUrl = _session.ReadState(s => s.GetHyperlinkUrl(linkId));
            if (!string.IsNullOrEmpty(oscUrl) && SecurityGuard.IsSafeHttpUrl(oscUrl))
                return oscUrl;
        }

        foreach (var detected in UrlDetector.FindUrls(cached.LogicalText))
        {
            if (charIdx >= detected.StartIndex && charIdx <= detected.StartIndex + detected.Length)
                return detected.Url;
        }

        return null;
    }
}
