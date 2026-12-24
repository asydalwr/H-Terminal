// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using HarfBuzzSharp;
using HTerminal.Arabic;
using HTerminal.Core.Models;
using HTerminal.Engine;
using SkiaSharp;

namespace HTerminal.Linux.App.Rendering;

/// <summary>
/// GPU/Skia + HarfBuzz OpenType Arabic text shaping and UAX #9 Bidi rendering engine for Linux.
/// Preserves strict logical-cell vs visual-glyph separation so selection and copy/paste remain 100% logical.
/// </summary>
public sealed class HarfBuzzArabicRenderer : IDisposable
{
    public readonly record struct VisualCharBounds(float Left, float Right);

    public sealed class ShapedDrawBatch
    {
        public required SKTextBlob TextBlob { get; init; }
        public required SKColor ForegroundColor { get; init; }
        public required float StartX { get; init; }
        public required float EndX { get; init; }
        public required bool Underline { get; init; }
        public required bool Strikethrough { get; init; }
        public required bool DoubleUnderline { get; init; }
    }

    public sealed class ShapedBgSpan
    {
        public required float X { get; init; }
        public required float Width { get; init; }
        public required SKColor Color { get; init; }
    }

    public sealed class ShapedLineEntry : IDisposable
    {
        public required long Revision { get; init; }
        public required string LogicalText { get; init; }
        public required int[] CellColToCharStart { get; init; }
        public required int[] CharIndexToCellCol { get; init; }
        public required VisualCharBounds[] CharVisualBounds { get; init; }
        public required int LogicalTrimmedCellCount { get; init; }
        public required float TotalWidth { get; init; }
        public required List<ShapedBgSpan> BackgroundSpans { get; init; }
        public required List<ShapedDrawBatch> DrawBatches { get; init; }
        public long LastUsedTick { get; set; }

        public void Dispose()
        {
            foreach (var batch in DrawBatches)
                batch.TextBlob.Dispose();
        }
    }

    private sealed class FontFacePair : IDisposable
    {
        public required SKTypeface SkTypeface { get; init; }
        public required HarfBuzzSharp.Blob HbBlob { get; init; }
        public required HarfBuzzSharp.Face HbFace { get; init; }
        public required HarfBuzzSharp.Font HbFont { get; init; }
        public required int UnitsPerEm { get; init; }

        public SKFont CreateSkFont(float sizePx)
        {
            var font = new SKFont(SkTypeface, sizePx)
            {
                Edging = SKFontEdging.SubpixelAntialias,
                Subpixel = true,
                Hinting = SKFontHinting.Slight
            };
            return font;
        }

        public void Dispose()
        {
            HbFont.Dispose();
            HbFace.Dispose();
            HbBlob.Dispose();
            SkTypeface.Dispose();
        }
    }

    private sealed record CellStyleKey(
        SKColor Foreground,
        SKColor? Background,
        bool Bold,
        bool Italic,
        bool Underline,
        bool DoubleUnderline,
        bool Strikethrough,
        FontFacePair FontPair);

    private const int MaxCachedLines = 256;
    private const int MaxFallbackCacheSize = 256;

    private readonly ConcurrentDictionary<string, FontFacePair> _fontCache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(int Codepoint, int StyleIdx), FontFacePair> _codepointFallbackCache = new();
    private readonly Dictionary<TerminalLine, ShapedLineEntry> _lineCache = new();
    private readonly Queue<(long Tick, ShapedLineEntry Entry)> _retiredEntries = new();
    private long _frameTick;

    private FontFacePair[] _primaryFonts = new FontFacePair[4];
    private FontFacePair[] _arabicFonts = new FontFacePair[4];

    private float _fontSize = 14f;
    private float _cellWidth = 8.4f;
    private float _cellHeight = 18f;
    private float _baselineOffset = 14f;
    private bool _enableBidi = true;
    private bool _enableArabicShaping = true;
    private ColorPalette _palette = new();

    public float CellWidth => _cellWidth;
    public float CellHeight => _cellHeight;
    public float BaselineOffset => _baselineOffset;

    public HarfBuzzArabicRenderer()
    {
        Configure(
            fontFamilyList: "Cascadia Mono, JetBrains Mono, DejaVu Sans Mono, Liberation Mono, Noto Sans Mono, Consolas, monospace",
            arabicFallbackList: "Noto Sans Arabic, Noto Naskh Arabic, DejaVu Sans, Segoe UI, Tahoma, sans-serif",
            fontSize: 14f,
            lineHeightMultiplier: 1.25f,
            enableBidi: true,
            enableArabicShaping: true,
            palette: new ColorPalette());
    }

    public void Configure(
        string fontFamilyList,
        string arabicFallbackList,
        float fontSize,
        float lineHeightMultiplier,
        bool enableBidi,
        bool enableArabicShaping,
        ColorPalette palette)
    {
        _fontSize = Math.Clamp(fontSize, 8f, 48f);
        _enableBidi = enableBidi;
        _enableArabicShaping = enableArabicShaping;
        _palette = palette;
        ClearLineCache();

        string[] primaryCandidates = SplitFontCandidates(fontFamilyList)
            .Concat(["Cascadia Mono", "JetBrains Mono", "DejaVu Sans Mono", "Ubuntu Mono", "Liberation Mono", "Noto Sans Mono", "Consolas", "monospace"])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        string[] arabicCandidates = SplitFontCandidates(arabicFallbackList)
            .Concat(["Noto Sans Arabic", "Noto Naskh Arabic", "Amiri", "DejaVu Sans", "Segoe UI", "Tahoma", "sans-serif"])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        for (int i = 0; i < 4; i++)
        {
            bool bold = (i & 1) != 0;
            bool italic = (i & 2) != 0;
            _primaryFonts[i] = ResolveOrDefaultFont(primaryCandidates, bold, italic)!;
            _arabicFonts[i] = ResolveOrDefaultFont(arabicCandidates, bold, italic, requireArabicGlyph: true)
                              ?? _primaryFonts[i];
        }

        using var measureFont = _primaryFonts[0].CreateSkFont(_fontSize);
        _cellWidth = Math.Max(4f, measureFont.MeasureText("M"));
        measureFont.GetFontMetrics(out SKFontMetrics fm);
        float naturalHeight = Math.Max(1f, fm.Descent - fm.Ascent + fm.Leading);
        _cellHeight = Math.Max(_fontSize + 2f, naturalHeight * Math.Clamp(lineHeightMultiplier, 1.0f, 2.0f));
        _baselineOffset = -fm.Ascent + ((_cellHeight - (fm.Descent - fm.Ascent)) * 0.5f);
    }

    public void ClearLineCache()
    {
        foreach (var entry in _lineCache.Values)
            _retiredEntries.Enqueue((_frameTick, entry));
        _lineCache.Clear();
        DrainRetiredEntries(forceAll: false);
    }

    private void DrainRetiredEntries(bool forceAll)
    {
        while (_retiredEntries.Count > 0)
        {
            var (tick, entry) = _retiredEntries.Peek();
            // Keep retired SKTextBlobs alive for several frames so asynchronous Skia draws finish safely.
            if (!forceAll && (_frameTick - tick) < 4)
                break;
            _retiredEntries.Dequeue();
            entry.Dispose();
        }
    }

    public ShapedLineEntry? GetOrBuildLine(TerminalLine line, long frameTick)
    {
        _frameTick = frameTick;
        DrainRetiredEntries(forceAll: false);

        if (_lineCache.TryGetValue(line, out var existing) && existing.Revision == line.Revision)
        {
            existing.LastUsedTick = frameTick;
            return existing;
        }

        if (existing is not null)
        {
            _retiredEntries.Enqueue((frameTick, existing));
            _lineCache.Remove(line);
        }

        if (_lineCache.Count >= MaxCachedLines)
            EvictOldestCacheEntry();

        string logical = line.GetLogicalText();
        if (string.IsNullOrEmpty(logical))
            return null;

        int endCell = line.Cells.Length;
        while (endCell > 0 && line.Cells[endCell - 1].IsEmpty)
            endCell--;

        var cellToChar = new int[line.Cells.Length];
        var charToCell = new int[logical.Length];
        var charStyles = new CellStyleKey[logical.Length];

        int charPos = 0;
        for (int c = 0; c < endCell; c++)
        {
            cellToChar[c] = charPos;
            if (line.Cells[c].IsWideContinuation)
                continue;

            var cell = line.Cells[c];
            string content = string.IsNullOrEmpty(cell.Content) ? " " : cell.Content;
            int len = content.Length;

            int codepoint = Rune.DecodeFromUtf16(content, out Rune rune, out _) == System.Buffers.OperationStatus.Done
                ? rune.Value
                : 0xFFFD;
            var baseStyle = BuildStyleKey(cell, codepoint);

            for (int k = 0; k < len && charPos + k < logical.Length; k++)
            {
                charToCell[charPos + k] = c;
                charStyles[charPos + k] = baseStyle;
            }

            charPos += len;
        }

        for (int c = endCell; c < line.Cells.Length; c++)
            cellToChar[c] = charPos;

        if (charPos == 0)
            return null;

        // Stage 3 & 4: Resolve UAX #9 visual runs without corrupting logical indices.
        var bidi = _enableBidi
            ? BidiEngine.ResolveLayout(logical)
            : CreateIdentityBidi(logical);

        var charBounds = new VisualCharBounds[logical.Length];
        var bgSpans = new List<ShapedBgSpan>();
        var drawBatches = new List<ShapedDrawBatch>();

        float penX = 0f;

        foreach (var visualRun in bidi.VisualRuns)
        {
            if (visualRun.LogicalLength <= 0)
                continue;

            // Subdivide by identical CellStyleKey (color/font/bold/italic) while keeping connected Arabic intact.
            var styledSegments = SplitByStyle(charStyles, visualRun.LogicalStart, visualRun.LogicalLength);
            if (visualRun.IsRightToLeft)
                styledSegments.Reverse(); // Right-to-left visual draw order across styled segments in an RTL run.

            foreach (var seg in styledSegments)
            {
                string slice = logical.Substring(seg.Start, seg.Length);
                bool hasArabic = ArabicUnicode.ContainsArabic(slice);

                if (hasArabic && !_enableArabicShaping)
                {
                    // Reverse grapheme clusters visually without OpenType shaping when shaping is explicitly disabled.
                    string unshapedVisual = visualRun.IsRightToLeft
                        ? ReverseGraphemeClusters(slice)
                        : slice;
                    penX = ShapeAndEmitRun(
                        unshapedVisual,
                        seg.Start,
                        isRightToLeft: false,
                        useArabicShaper: false,
                        seg.Style,
                        penX,
                        charBounds,
                        bgSpans,
                        drawBatches);
                }
                else
                {
                    penX = ShapeAndEmitRun(
                        slice,
                        seg.Start,
                        visualRun.IsRightToLeft,
                        useArabicShaper: hasArabic && _enableArabicShaping,
                        seg.Style,
                        penX,
                        charBounds,
                        bgSpans,
                        drawBatches);
                }
            }
        }

        var entry = new ShapedLineEntry
        {
            Revision = line.Revision,
            LogicalText = logical,
            CellColToCharStart = cellToChar,
            CharIndexToCellCol = charToCell,
            CharVisualBounds = charBounds,
            LogicalTrimmedCellCount = endCell,
            TotalWidth = penX,
            BackgroundSpans = bgSpans,
            DrawBatches = drawBatches,
            LastUsedTick = frameTick
        };

        _lineCache[line] = entry;
        return entry;
    }

    /// <summary>
    /// Diagnostic &amp; test entry point exercising the exact HarfBuzz + Bidi shaping pipeline on raw text.
    /// </summary>
    public ShapedLineEntry? ShapeRawTextForTest(string text)
    {
        var cells = new TerminalCell[Math.Max(1, text.Length)];
        int col = 0;
        var clusters = ArabicUnicode.GetGraphemeClusterSpans(text);
        foreach (var cluster in clusters)
        {
            if (col >= cells.Length) break;
            cells[col] = new TerminalCell
            {
                Content = text.Substring(cluster.StartIndex, cluster.Length),
                Width = 1
            };
            col++;
        }

        var line = new TerminalLine(cells.Length);
        for (int i = 0; i < col; i++)
            line.Cells[i] = cells[i];
        line.Revision++;

        return GetOrBuildLine(line, 1);
    }

    private float ShapeAndEmitRun(
        string slice,
        int logicalBaseStart,
        bool isRightToLeft,
        bool useArabicShaper,
        CellStyleKey style,
        float startPenX,
        VisualCharBounds[] charBounds,
        List<ShapedBgSpan> bgSpans,
        List<ShapedDrawBatch> drawBatches)
    {
        if (string.IsNullOrEmpty(slice))
            return startPenX;

        using var hbBuffer = new HarfBuzzSharp.Buffer();
        hbBuffer.AddUtf16(slice);
        hbBuffer.Direction = isRightToLeft ? Direction.RightToLeft : Direction.LeftToRight;
        hbBuffer.Script = useArabicShaper ? Script.Arabic : Script.Common;
        if (useArabicShaper)
            hbBuffer.Language = new Language("ar");
        hbBuffer.GuessSegmentProperties();
        if (isRightToLeft)
            hbBuffer.Direction = Direction.RightToLeft;

        style.FontPair.HbFont.Shape(hbBuffer);

        var infos = hbBuffer.GetGlyphInfoSpan();
        var positions = hbBuffer.GetGlyphPositionSpan();
        if (infos.Length == 0)
            return startPenX;

        float scale = _fontSize / Math.Max(1, style.FontPair.UnitsPerEm);
        var glyphs = new ushort[infos.Length];
        var points = new SKPoint[infos.Length];

        float penX = startPenX;
        float penY = _baselineOffset;

        for (int i = 0; i < infos.Length; i++)
        {
            var info = infos[i];
            var pos = positions[i];

            float gx = penX + pos.XOffset * scale;
            // HarfBuzz YOffset is upward; Skia canvas Y coordinate is downward.
            float gy = penY - pos.YOffset * scale;
            float advX = pos.XAdvance * scale;

            // Keep pure non-combining ASCII advances crisp to monospace grid across regular, bold, italic, and bold-italic primary fonts.
            if (!isRightToLeft && !useArabicShaper && Array.IndexOf(_primaryFonts, style.FontPair) >= 0 && advX > 0.1f && info.Cluster < slice.Length && slice[(int)info.Cluster] < 0x80)
                advX = _cellWidth;

            glyphs[i] = (ushort)info.Codepoint;
            points[i] = new SKPoint(gx, gy);

            int logIdx = logicalBaseStart + Math.Clamp((int)info.Cluster, 0, slice.Length - 1);
            float glyphLeft = penX;
            float glyphRight = penX + Math.Max(0.5f, advX);

            if (logIdx >= 0 && logIdx < charBounds.Length)
            {
                var prev = charBounds[logIdx];
                if (prev.Right <= prev.Left)
                {
                    charBounds[logIdx] = new VisualCharBounds(glyphLeft, glyphRight);
                }
                else
                {
                    charBounds[logIdx] = new VisualCharBounds(
                        Math.Min(prev.Left, glyphLeft),
                        Math.Max(prev.Right, glyphRight));
                }
            }

            penX += advX;
            penY -= pos.YAdvance * scale;
        }

        // Fill bounds for multi-char clusters (e.g. Arabic lam-alef ligature or surrogate pairs).
        for (int idx = logicalBaseStart + 1; idx < logicalBaseStart + slice.Length && idx < charBounds.Length; idx++)
        {
            if (charBounds[idx].Right <= charBounds[idx].Left)
                charBounds[idx] = charBounds[idx - 1];
        }

        float spanWidth = Math.Max(0f, penX - startPenX);
        if (style.Background.HasValue && spanWidth > 0.1f)
        {
            bgSpans.Add(new ShapedBgSpan
            {
                X = startPenX,
                Width = spanWidth + 0.4f,
                Color = style.Background.Value
            });
        }

        using var skFont = style.FontPair.CreateSkFont(_fontSize);
        using var builder = new SKTextBlobBuilder();
        builder.AddPositionedRun(glyphs, skFont, points);
        var blob = builder.Build();
        if (blob is not null)
        {
            drawBatches.Add(new ShapedDrawBatch
            {
                TextBlob = blob,
                ForegroundColor = style.Foreground,
                StartX = startPenX,
                EndX = penX,
                Underline = style.Underline,
                DoubleUnderline = style.DoubleUnderline,
                Strikethrough = style.Strikethrough
            });
        }

        return penX;
    }

    private CellStyleKey BuildStyleKey(TerminalCell cell, int sampleCodepoint)
    {
        bool reverse = (cell.Attributes & CellAttributes.Reverse) != 0;
        bool hidden = (cell.Attributes & CellAttributes.Hidden) != 0;
        bool dim = (cell.Attributes & CellAttributes.Dim) != 0;
        bool bold = (cell.Attributes & CellAttributes.Bold) != 0;
        bool italic = (cell.Attributes & CellAttributes.Italic) != 0;

        var fgRgb = reverse ? cell.Background.Resolve(_palette, false) : cell.Foreground.Resolve(_palette, true);
        if (dim)
            fgRgb = ((byte)(fgRgb.R * 0.65), (byte)(fgRgb.G * 0.65), (byte)(fgRgb.B * 0.65));
        byte alpha = hidden ? (byte)0 : (byte)255;
        var fg = new SKColor(fgRgb.R, fgRgb.G, fgRgb.B, alpha);

        SKColor? bg = null;
        if (cell.Background.Kind != ColorKind.Default || reverse)
        {
            var bgRgb = reverse ? cell.Foreground.Resolve(_palette, true) : cell.Background.Resolve(_palette, false);
            bg = new SKColor(bgRgb.R, bgRgb.G, bgRgb.B, 255);
        }

        int styleIdx = (bold ? 1 : 0) | (italic ? 2 : 0);
        FontFacePair chosen = ResolveFontForCodepoint(sampleCodepoint, styleIdx);

        return new CellStyleKey(
            Foreground: fg,
            Background: bg,
            Bold: bold,
            Italic: italic,
            Underline: (cell.Attributes & CellAttributes.Underline) != 0 || cell.HyperlinkId > 0,
            DoubleUnderline: (cell.Attributes & CellAttributes.DoubleUnderline) != 0,
            Strikethrough: (cell.Attributes & CellAttributes.Strikethrough) != 0,
            FontPair: chosen);
    }

    private FontFacePair ResolveFontForCodepoint(int codepoint, int styleIdx)
    {
        var primary = _primaryFonts[styleIdx];
        if (codepoint < 0x80 || primary.SkTypeface.ContainsGlyph(codepoint))
            return primary;

        if (codepoint <= 0xFFFF && ArabicUnicode.IsArabicBlock((char)codepoint) && _arabicFonts[styleIdx].SkTypeface.ContainsGlyph(codepoint))
            return _arabicFonts[styleIdx];

        var cacheKey = (codepoint, styleIdx);
        if (_codepointFallbackCache.TryGetValue(cacheKey, out var cached))
            return cached;

        var weight = (styleIdx & 1) != 0 ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal;
        var slant = (styleIdx & 2) != 0 ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;
        var matched = SKFontManager.Default.MatchCharacter(null, weight, SKFontStyleWidth.Normal, slant, null, codepoint);
        if (matched is not null)
        {
            var pair = CreateFontFacePair(matched);
            if (pair is not null)
            {
                if (_codepointFallbackCache.Count < MaxFallbackCacheSize)
                    _codepointFallbackCache[cacheKey] = pair;
                else
                    _fontCache[$"fb|{codepoint}|{styleIdx}"] = pair;
                return pair;
            }
            matched.Dispose();
        }

        return primary;
    }

    private FontFacePair? ResolveOrDefaultFont(string[] candidates, bool bold, bool italic, bool requireArabicGlyph = false)
    {
        var weight = bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal;
        var slant = italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;
        var skStyle = new SKFontStyle(weight, SKFontStyleWidth.Normal, slant);

        foreach (string family in candidates)
        {
            string key = $"{family}|{bold}|{italic}|{requireArabicGlyph}";
            if (_fontCache.TryGetValue(key, out var existing))
                return existing;

            var typeface = SKFontManager.Default.MatchFamily(family, skStyle);
            if (typeface is null)
                continue;

            if (requireArabicGlyph && !typeface.ContainsGlyph('ش'))
            {
                typeface.Dispose();
                continue;
            }

            var pair = CreateFontFacePair(typeface);
            if (pair is not null)
            {
                _fontCache[key] = pair;
                return pair;
            }
            typeface.Dispose();
        }

        if (requireArabicGlyph)
        {
            string anyKey = $"__arabic_any__|{bold}|{italic}";
            if (_fontCache.TryGetValue(anyKey, out var cachedAny))
                return cachedAny;

            var arabicAny = SKFontManager.Default.MatchCharacter(null, weight, SKFontStyleWidth.Normal, slant, ["ar"], 'ش');
            if (arabicAny is not null)
            {
                var pair = CreateFontFacePair(arabicAny);
                if (pair is not null)
                {
                    _fontCache[anyKey] = pair;
                    return pair;
                }
                arabicAny.Dispose();
            }
            return null;
        }

        string defaultKey = "__default__";
        if (_fontCache.TryGetValue(defaultKey, out var cachedDefault))
            return cachedDefault;

        var fallback = SKTypeface.Default;
        var defPair = CreateFontFacePair(fallback) ?? throw new InvalidOperationException("No system font is available for Skia/HarfBuzz rendering.");
        _fontCache[defaultKey] = defPair;
        return defPair;
    }

    private static string ReverseGraphemeClusters(string text)
    {
        var spans = ArabicUnicode.GetGraphemeClusterSpans(text);
        if (spans.Count <= 1) return text;
        var sb = new StringBuilder(text.Length);
        for (int i = spans.Count - 1; i >= 0; i--)
            sb.Append(spans[i].Text);
        return sb.ToString();
    }

    private static FontFacePair? CreateFontFacePair(SKTypeface typeface)
    {
        using var stream = typeface.OpenStream(out int ttcIndex);
        if (stream is null || stream.Length <= 0)
            return null;

        int byteCount = checked((int)stream.Length);
        IntPtr unmanagedMem = Marshal.AllocHGlobal(byteCount);
        int readTotal = stream.Read(unmanagedMem, byteCount);
        if (readTotal <= 0)
        {
            Marshal.FreeHGlobal(unmanagedMem);
            return null;
        }

        var blob = new HarfBuzzSharp.Blob(unmanagedMem, readTotal, MemoryMode.ReadOnly, () => Marshal.FreeHGlobal(unmanagedMem));
        var face = new HarfBuzzSharp.Face(blob, (uint)Math.Max(0, ttcIndex));
        int upem = face.UnitsPerEm > 0 ? face.UnitsPerEm : 1000;
        var hbFont = new HarfBuzzSharp.Font(face);
        hbFont.SetScale(upem, upem);
        hbFont.SetFunctionsOpenType();

        return new FontFacePair
        {
            SkTypeface = typeface,
            HbBlob = blob,
            HbFace = face,
            HbFont = hbFont,
            UnitsPerEm = upem
        };
    }

    private static List<(int Start, int Length, CellStyleKey Style)> SplitByStyle(CellStyleKey[] styles, int start, int length)
    {
        var result = new List<(int, int, CellStyleKey)>();
        int end = Math.Min(styles.Length, start + length);
        int runStart = start;
        CellStyleKey? current = null;

        for (int i = start; i < end; i++)
        {
            var s = styles[i];
            if (s is null) continue;
            if (current is null)
            {
                current = s;
                runStart = i;
            }
            else if (!current.Equals(s))
            {
                result.Add((runStart, i - runStart, current));
                current = s;
                runStart = i;
            }
        }

        if (current is not null && end > runStart)
            result.Add((runStart, end - runStart, current));

        return result;
    }

    private static BidiLayoutResult CreateIdentityBidi(string logicalLine)
    {
        var identity = new int[logicalLine.Length];
        for (int i = 0; i < identity.Length; i++) identity[i] = i;
        return new BidiLayoutResult(
            logicalLine,
            TextDirection.LeftToRight,
            [new BidiRun(0, logicalLine.Length, 0, false, logicalLine)],
            identity,
            identity);
    }

    private static string[] SplitFontCandidates(string raw) =>
        raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void EvictOldestCacheEntry()
    {
        TerminalLine? oldest = null;
        long oldestTick = long.MaxValue;
        foreach (var kvp in _lineCache)
        {
            if (kvp.Value.LastUsedTick < oldestTick)
            {
                oldestTick = kvp.Value.LastUsedTick;
                oldest = kvp.Key;
            }
        }

        if (oldest is not null && _lineCache.Remove(oldest, out var evicted))
            _retiredEntries.Enqueue((_frameTick, evicted));
    }

    public void Dispose()
    {
        foreach (var entry in _lineCache.Values)
            entry.Dispose();
        _lineCache.Clear();
        DrainRetiredEntries(forceAll: true);

        foreach (var f in _fontCache.Values)
            f.Dispose();
        _fontCache.Clear();

        foreach (var f in _codepointFallbackCache.Values)
            f.Dispose();
        _codepointFallbackCache.Clear();
    }
}
