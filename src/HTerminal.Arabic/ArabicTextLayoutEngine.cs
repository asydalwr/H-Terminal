// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;

namespace HTerminal.Arabic;

public sealed record VisualRenderSegment(
    string VisualText,
    int LogicalStart,
    int LogicalLength,
    bool IsRightToLeft,
    bool ContainsArabic,
    string LogicalSlice = "");

public sealed record VisualLineLayout(
    string LogicalText,
    TextDirection BaseDirection,
    IReadOnlyList<VisualRenderSegment> VisualSegments,
    int[] VisualToLogicalMap,
    int[] LogicalToVisualMap)
{
    /// <summary>
    /// Extracts the exact original logical substring corresponding to a visual selection span,
    /// safely aligned to extended grapheme cluster boundaries so surrogate pairs or diacritics are never split.
    /// Guarantees copy/paste never reverses or corrupts Arabic text.
    /// </summary>
    public string ExtractLogicalSelection(int visualStart, int visualEnd)
    {
        if (string.IsNullOrEmpty(LogicalText) || VisualToLogicalMap.Length == 0)
            return string.Empty;

        int lo = Math.Clamp(Math.Min(visualStart, visualEnd), 0, VisualToLogicalMap.Length - 1);
        int hi = Math.Clamp(Math.Max(visualStart, visualEnd), 0, VisualToLogicalMap.Length - 1);

        int minLog = int.MaxValue;
        int maxLog = int.MinValue;
        for (int v = lo; v <= hi; v++)
        {
            int l = VisualToLogicalMap[v];
            if (l < minLog) minLog = l;
            if (l > maxLog) maxLog = l;
        }

        if (minLog > maxLog || minLog < 0 || maxLog >= LogicalText.Length)
            return string.Empty;

        return ExtractLogicalRangeClusterAligned(LogicalText, minLog, maxLog);
    }

    public static string ExtractLogicalRangeClusterAligned(string logicalText, int logicalStart, int logicalEndInclusive)
    {
        if (string.IsNullOrEmpty(logicalText)) return string.Empty;
        int minLog = Math.Clamp(Math.Min(logicalStart, logicalEndInclusive), 0, logicalText.Length - 1);
        int maxLog = Math.Clamp(Math.Max(logicalStart, logicalEndInclusive), 0, logicalText.Length - 1);

        var clusters = ArabicUnicode.GetGraphemeClusterSpans(logicalText);
        int alignedStart = minLog;
        int alignedEnd = maxLog;

        foreach (var cluster in clusters)
        {
            int cEnd = cluster.EndExclusive - 1;
            if (minLog >= cluster.StartIndex && minLog <= cEnd)
                alignedStart = cluster.StartIndex;
            if (maxLog >= cluster.StartIndex && maxLog <= cEnd)
                alignedEnd = cEnd;
        }

        return logicalText.Substring(alignedStart, (alignedEnd - alignedStart) + 1);
    }
}

/// <summary>
/// Five-stage Arabic-first layout coordinator strictly separating:
/// 1. Logical Text -> 2. Cell Storage -> 3. Bidi Layout -> 4. Glyph Shaping -> 5. DirectWrite/Visual Rendering.
/// </summary>
public sealed class ArabicTextLayoutEngine
{
    public VisualLineLayout LayoutLine(
        string logicalLine,
        bool enableBidi = true,
        bool enableArabicShaping = true,
        TextDirection? forcedBaseDirection = null)
    {
        if (string.IsNullOrEmpty(logicalLine))
        {
            return new VisualLineLayout(
                string.Empty,
                forcedBaseDirection ?? TextDirection.LeftToRight,
                Array.Empty<VisualRenderSegment>(),
                Array.Empty<int>(),
                Array.Empty<int>());
        }

        // Fast path for pure ASCII/LTR lines without RTL characters or directional controls
        if (!ArabicUnicode.ContainsRtlOrBidiTrigger(logicalLine) && forcedBaseDirection != TextDirection.RightToLeft)
        {
            var identity = new int[logicalLine.Length];
            for (int i = 0; i < identity.Length; i++) identity[i] = i;

            return new VisualLineLayout(
                logicalLine,
                TextDirection.LeftToRight,
                [new VisualRenderSegment(logicalLine, 0, logicalLine.Length, false, false, logicalLine)],
                identity,
                identity);
        }

        var bidi = enableBidi
            ? BidiEngine.ResolveLayout(logicalLine, forcedBaseDirection)
            : CreateIdentityBidi(logicalLine, forcedBaseDirection);

        var segments = new List<VisualRenderSegment>(bidi.VisualRuns.Count);

        foreach (var run in bidi.VisualRuns)
        {
            bool hasArabic = ArabicUnicode.ContainsArabic(run.LogicalSlice);
            string visualText;

            if (hasArabic && enableArabicShaping)
            {
                var shaped = ArabicShaper.Shape(run.LogicalSlice);
                visualText = ApplyMirroring(shaped.ShapedText, run.IsRightToLeft);
            }
            else
            {
                visualText = ApplyMirroring(run.LogicalSlice, run.IsRightToLeft);
            }

            segments.Add(new VisualRenderSegment(
                VisualText: visualText,
                LogicalStart: run.LogicalStart,
                LogicalLength: run.LogicalLength,
                IsRightToLeft: run.IsRightToLeft,
                ContainsArabic: hasArabic,
                LogicalSlice: run.LogicalSlice));
        }

        return new VisualLineLayout(
            logicalLine,
            bidi.BaseDirection,
            segments,
            bidi.VisualToLogicalMap,
            bidi.LogicalToVisualMap);
    }

    private static string ApplyMirroring(string text, bool isRtl)
    {
        if (!isRtl) return text;
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
            sb.Append(BidiEngine.MirrorIfRtl(c, true));
        return sb.ToString();
    }

    private static BidiLayoutResult CreateIdentityBidi(string logicalLine, TextDirection? forcedBaseDirection)
    {
        var dir = forcedBaseDirection ?? TextDirection.LeftToRight;
        bool isRtl = dir == TextDirection.RightToLeft;
        var identity = new int[logicalLine.Length];
        for (int i = 0; i < identity.Length; i++) identity[i] = i;
        return new BidiLayoutResult(
            logicalLine,
            dir,
            [new BidiRun(0, logicalLine.Length, isRtl ? (byte)1 : (byte)0, isRtl, logicalLine)],
            identity,
            identity);
    }
}
