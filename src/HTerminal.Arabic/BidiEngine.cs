// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;

namespace HTerminal.Arabic;

public enum BidiClass : byte
{
    L,   // Left-to-Right
    R,   // Right-to-Left
    AL,  // Arabic Letter
    EN,  // European Number
    AN,  // Arabic-Indic Number
    ES,  // European Separator (+, -)
    ET,  // European Terminator ($, %, #)
    CS,  // Common Separator (., ,, :, /)
    NSM, // Nonspacing Mark
    WS,  // Whitespace
    ON   // Other Neutral
}

public enum TextDirection : byte
{
    LeftToRight = 0,
    RightToLeft = 1
}

public sealed record BidiRun(
    int LogicalStart,
    int LogicalLength,
    byte EmbeddingLevel,
    bool IsRightToLeft,
    string LogicalSlice);

public sealed record BidiLayoutResult(
    string LogicalText,
    TextDirection BaseDirection,
    IReadOnlyList<BidiRun> VisualRuns,
    int[] VisualToLogicalMap,
    int[] LogicalToVisualMap);

/// <summary>
/// Unicode Bidirectional Algorithm (UAX #9) layout engine for terminal lines.
/// Implements paragraph direction detection, W1/W2/W3/W4 weak rules, N0 paired bracket algorithm,
/// N1/N2 neutral resolution, I1/I2 embedding levels, L1 trailing whitespace reset,
/// grapheme-cluster-safe L2 reordering, and Windows path/URL token protection
/// without mutating or reversing the underlying logical text.
/// </summary>
public static class BidiEngine
{
    private static readonly Dictionary<char, char> MirrorBrackets = new()
    {
        ['('] = ')', [')'] = '(',
        ['['] = ']', [']'] = '[',
        ['{'] = '}', ['}'] = '{',
        ['<'] = '>', ['>'] = '<',
        ['«'] = '»', ['»'] = '«',
        ['‹'] = '›', ['›'] = '‹',
        ['\uFD3E'] = '\uFD3F', ['\uFD3F'] = '\uFD3E'
    };

    private static readonly Dictionary<char, char> OpenToCloseBracket = new()
    {
        ['('] = ')',
        ['['] = ']',
        ['{'] = '}',
        ['<'] = '>',
        ['«'] = '»',
        ['‹'] = '›',
        ['\uFD3E'] = '\uFD3F'
    };

    private static readonly Dictionary<char, char> CloseToOpenBracket = new()
    {
        [')'] = '(',
        [']'] = '[',
        ['}'] = '{',
        ['>'] = '<',
        ['»'] = '«',
        ['›'] = '‹',
        ['\uFD3F'] = '\uFD3E'
    };

    public static TextDirection DetectParagraphDirection(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            var cls = Classify(text[i]);
            if (cls is BidiClass.AL or BidiClass.R)
                return TextDirection.RightToLeft;
            if (cls == BidiClass.L)
                return TextDirection.LeftToRight;
        }
        return TextDirection.LeftToRight;
    }

    public static BidiLayoutResult ResolveLayout(string logicalText, TextDirection? forcedBaseDirection = null)
    {
        if (string.IsNullOrEmpty(logicalText))
        {
            return new BidiLayoutResult(
                string.Empty,
                forcedBaseDirection ?? TextDirection.LeftToRight,
                Array.Empty<BidiRun>(),
                Array.Empty<int>(),
                Array.Empty<int>());
        }

        int n = logicalText.Length;
        TextDirection baseDir = forcedBaseDirection ?? DetectParagraphDirection(logicalText);
        byte baseLevel = baseDir == TextDirection.RightToLeft ? (byte)1 : (byte)0;
        BidiClass embeddingDir = baseDir == TextDirection.RightToLeft ? BidiClass.R : BidiClass.L;

        var types = new BidiClass[n];
        for (int i = 0; i < n; i++)
            types[i] = Classify(logicalText[i]);

        // Preserve Windows paths, UNC paths, Unix paths, and URLs cleanly without mangling Arabic subfolders
        var technicalLtrMask = BuildTechnicalTokenMask(logicalText);

        // W1: Nonspacing marks inherit previous type (or ON at start)
        for (int i = 0; i < n; i++)
        {
            if (types[i] == BidiClass.NSM)
                types[i] = i > 0 ? types[i - 1] : BidiClass.ON;
        }

        // Apply technical LTR protection to non-Arabic characters in paths and URLs
        for (int i = 0; i < n; i++)
        {
            if (technicalLtrMask[i] && types[i] is not (BidiClass.AL or BidiClass.R or BidiClass.AN))
                types[i] = BidiClass.L;
        }

        // W2 & W3: EN preceded by strong AL becomes AN; AL becomes R
        BidiClass lastStrong = embeddingDir;
        for (int i = 0; i < n; i++)
        {
            if (types[i] == BidiClass.AL)
            {
                lastStrong = BidiClass.AL;
                types[i] = BidiClass.R;
            }
            else if (types[i] is BidiClass.L or BidiClass.R)
            {
                lastStrong = types[i];
            }
            else if (types[i] == BidiClass.EN && lastStrong == BidiClass.AL && !technicalLtrMask[i])
            {
                types[i] = BidiClass.AN;
            }
        }

        // W4: Single ES between ENs becomes EN; single CS between EN/AN keeps number type
        for (int i = 1; i < n - 1; i++)
        {
            if (types[i] == BidiClass.ES && types[i - 1] == BidiClass.EN && types[i + 1] == BidiClass.EN)
                types[i] = BidiClass.EN;
            else if (types[i] == BidiClass.CS && types[i - 1] == types[i + 1] && types[i - 1] is BidiClass.EN or BidiClass.AN)
                types[i] = types[i - 1];
        }

        // W5: Contiguous ET runs adjacent to EN become EN
        int w5i = 0;
        while (w5i < n)
        {
            if (types[w5i] != BidiClass.ET)
            {
                w5i++;
                continue;
            }
            int runStart = w5i;
            while (w5i < n && types[w5i] == BidiClass.ET)
                w5i++;
            bool touchesEn = (runStart > 0 && types[runStart - 1] == BidiClass.EN) ||
                             (w5i < n && types[w5i] == BidiClass.EN);
            if (touchesEn)
            {
                for (int k = runStart; k < w5i; k++)
                    types[k] = BidiClass.EN;
            }
        }

        // W6: Remaining separators/terminators become ON
        for (int i = 0; i < n; i++)
        {
            if (types[i] is BidiClass.ES or BidiClass.ET or BidiClass.CS)
                types[i] = BidiClass.ON;
        }

        // W7: EN preceded by strong L becomes L
        lastStrong = embeddingDir;
        for (int i = 0; i < n; i++)
        {
            if (types[i] is BidiClass.L or BidiClass.R)
                lastStrong = types[i];
            else if (types[i] == BidiClass.EN && lastStrong == BidiClass.L)
                types[i] = BidiClass.L;
        }

        // N0: UAX #9 Paired Bracket Algorithm (prevents mismatched mirroring like "Hello (مرحبا) العالم")
        ResolvePairedBrackets(logicalText, types, embeddingDir);

        // N1 & N2: Resolve remaining neutrals (WS, ON, CS, ES, ET) using surrounding strong types
        int idx = 0;
        while (idx < n)
        {
            if (!IsNeutral(types[idx]))
            {
                idx++;
                continue;
            }

            int start = idx;
            while (idx < n && IsNeutral(types[idx]))
                idx++;
            int end = idx;

            BidiClass prevStrong = start > 0 ? EffectiveStrong(types[start - 1]) : embeddingDir;
            BidiClass nextStrong = end < n ? EffectiveStrong(types[end]) : embeddingDir;
            BidiClass resolved = prevStrong == nextStrong ? prevStrong : embeddingDir;

            for (int k = start; k < end; k++)
                types[k] = resolved;
        }

        // I1 & I2: Resolve embedding levels
        var levels = new byte[n];
        for (int i = 0; i < n; i++)
        {
            if (baseLevel % 2 == 0) // LTR paragraph
            {
                levels[i] = types[i] switch
                {
                    BidiClass.R => (byte)(baseLevel + 1),
                    BidiClass.AN => (byte)(baseLevel + 2),
                    BidiClass.EN => baseLevel,
                    _ => baseLevel
                };
            }
            else // RTL paragraph
            {
                levels[i] = types[i] switch
                {
                    BidiClass.L or BidiClass.EN or BidiClass.AN => (byte)(baseLevel + 1),
                    _ => baseLevel
                };
            }
        }

        // L1: Trailing whitespace resets to paragraph base level
        for (int i = n - 1; i >= 0 && char.IsWhiteSpace(logicalText[i]); i--)
            levels[i] = baseLevel;

        // L2 (Cluster-safe): Visual reordering across grapheme clusters so surrogate pairs & combining diacritics never split
        var clusters = ArabicUnicode.GetGraphemeClusterSpans(logicalText);
        int clusterCount = clusters.Count;
        var clusterOrder = new int[clusterCount];
        var clusterLevels = new byte[clusterCount];
        for (int c = 0; c < clusterCount; c++)
        {
            clusterOrder[c] = c;
            clusterLevels[c] = levels[clusters[c].StartIndex];
            // Ensure all UTF-16 code units within a grapheme cluster share the base char's resolved level
            for (int j = clusters[c].StartIndex; j < clusters[c].EndExclusive; j++)
                levels[j] = clusterLevels[c];
        }

        byte maxLevel = 0;
        for (int c = 0; c < clusterCount; c++)
            if (clusterLevels[c] > maxLevel) maxLevel = clusterLevels[c];

        for (int level = maxLevel; level >= 1; level--)
        {
            int c = 0;
            while (c < clusterCount)
            {
                if (clusterLevels[clusterOrder[c]] < level)
                {
                    c++;
                    continue;
                }

                int runStart = c;
                while (c < clusterCount && clusterLevels[clusterOrder[c]] >= level)
                    c++;

                Array.Reverse(clusterOrder, runStart, c - runStart);
            }
        }

        var visualToLogical = new int[n];
        int vPos = 0;
        for (int vc = 0; vc < clusterCount; vc++)
        {
            var span = clusters[clusterOrder[vc]];
            for (int k = 0; k < span.Length; k++)
                visualToLogical[vPos++] = span.StartIndex + k;
        }

        var logicalToVisual = new int[n];
        for (int v = 0; v < n; v++)
            logicalToVisual[visualToLogical[v]] = v;

        var visualRuns = BuildVisualRuns(logicalText, levels, visualToLogical, clusters, clusterOrder);

        return new BidiLayoutResult(logicalText, baseDir, visualRuns, visualToLogical, logicalToVisual);
    }

    public static char MirrorIfRtl(char c, bool isRtl) =>
        isRtl && MirrorBrackets.TryGetValue(c, out var mirrored) ? mirrored : c;

    private static void ResolvePairedBrackets(string text, BidiClass[] types, BidiClass embeddingDir)
    {
        var stack = new Stack<(char OpenChar, int Index)>();
        var pairs = new List<(int OpenIdx, int CloseIdx)>();

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (OpenToCloseBracket.ContainsKey(c))
            {
                if (stack.Count >= 63)
                    break; // UAX #9 BD16: stop processing bracket pairs when stack exceeds 63
                stack.Push((c, i));
            }
            else if (CloseToOpenBracket.TryGetValue(c, out char expectedOpen))
            {
                if (stack.Count > 0)
                {
                    var temp = new Stack<(char, int)>();
                    bool found = false;
                    while (stack.Count > 0)
                    {
                        var top = stack.Pop();
                        if (top.OpenChar == expectedOpen)
                        {
                            pairs.Add((top.Index, i));
                            found = true;
                            break;
                        }
                        temp.Push(top);
                    }
                    if (!found)
                    {
                        while (temp.Count > 0) stack.Push(temp.Pop());
                    }
                }
            }
        }

        pairs.Sort((a, b) => a.OpenIdx.CompareTo(b.OpenIdx));
        BidiClass oppositeDir = embeddingDir == BidiClass.L ? BidiClass.R : BidiClass.L;

        foreach (var (openIdx, closeIdx) in pairs)
        {
            bool foundEmbedding = false;
            bool foundOpposite = false;
            for (int k = openIdx + 1; k < closeIdx; k++)
            {
                if (IsNeutral(types[k])) continue;
                var eff = EffectiveStrong(types[k]);
                if (eff == embeddingDir) foundEmbedding = true;
                else if (eff == oppositeDir) foundOpposite = true;
            }

            if (foundEmbedding)
            {
                types[openIdx] = embeddingDir;
                types[closeIdx] = embeddingDir;
            }
            else if (foundOpposite)
            {
                BidiClass context = embeddingDir;
                for (int k = openIdx - 1; k >= 0; k--)
                {
                    if (!IsNeutral(types[k]))
                    {
                        context = EffectiveStrong(types[k]);
                        break;
                    }
                }

                BidiClass resolved = context == oppositeDir ? oppositeDir : embeddingDir;
                types[openIdx] = resolved;
                types[closeIdx] = resolved;
            }
        }
    }

    private static List<BidiRun> BuildVisualRuns(
        string logicalText,
        byte[] levels,
        int[] visualToLogical,
        List<GraphemeClusterSpan> clusters,
        int[] clusterOrder)
    {
        var runs = new List<BidiRun>();
        int clusterCount = clusterOrder.Length;
        int vc = 0;

        while (vc < clusterCount)
        {
            int firstClusterIdx = clusterOrder[vc];
            var firstSpan = clusters[firstClusterIdx];
            byte lvl = levels[firstSpan.StartIndex];
            bool isRtl = (lvl % 2) == 1;

            int minLog = firstSpan.StartIndex;
            int maxLog = firstSpan.EndExclusive - 1;
            vc++;

            while (vc < clusterCount)
            {
                int nextClusterIdx = clusterOrder[vc];
                var nextSpan = clusters[nextClusterIdx];
                if (levels[nextSpan.StartIndex] != lvl)
                    break;

                int expectedClusterIdx = isRtl ? clusterOrder[vc - 1] - 1 : clusterOrder[vc - 1] + 1;
                if (nextClusterIdx != expectedClusterIdx)
                    break;

                if (nextSpan.StartIndex < minLog) minLog = nextSpan.StartIndex;
                if (nextSpan.EndExclusive - 1 > maxLog) maxLog = nextSpan.EndExclusive - 1;
                vc++;
            }

            int length = (maxLog - minLog) + 1;
            runs.Add(new BidiRun(minLog, length, lvl, isRtl, logicalText.Substring(minLog, length)));
        }

        return runs;
    }

    private static bool[] BuildTechnicalTokenMask(string text)
    {
        int n = text.Length;
        var mask = new bool[n];
        int i = 0;

        while (i < n)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                i++;
                continue;
            }

            int start = i;
            while (i < n && !char.IsWhiteSpace(text[i]))
                i++;
            int end = i;

            // Trim surrounding quotes/brackets so "\"C:\Users\Hayder\"" or "(https://...)" are still protected
            int innerStart = start;
            int innerEnd = end;
            while (innerStart < innerEnd && text[innerStart] is '"' or '\'' or '(' or '[' or '<' or '{')
                innerStart++;
            while (innerEnd > innerStart && text[innerEnd - 1] is '"' or '\'' or ')' or ']' or '>' or '}' or ',' or ';')
                innerEnd--;

            if (innerEnd - innerStart < 3)
                continue;

            var token = text.AsSpan(innerStart, innerEnd - innerStart);
            bool isDrivePath = char.IsAsciiLetter(token[0]) && token[1] == ':' && (token[2] == '\\' || token[2] == '/');
            bool isUncPath = token.StartsWith(@"\\", StringComparison.Ordinal);
            bool isUnixPath = token[0] == '/' && token.Length >= 2 && (token.Slice(1).IndexOf('/') >= 0 || char.IsAsciiLetterOrDigit(token[1]));
            bool isUrl = token.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                         token.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                         token.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase) ||
                         token.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ||
                         token.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase) ||
                         token.StartsWith("git://", StringComparison.OrdinalIgnoreCase) ||
                         token.StartsWith("ws://", StringComparison.OrdinalIgnoreCase) ||
                         token.StartsWith("wss://", StringComparison.OrdinalIgnoreCase) ||
                         token.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);

            if (isDrivePath || isUncPath || isUnixPath || isUrl)
            {
                for (int k = innerStart; k < innerEnd; k++)
                    mask[k] = true;
            }
        }

        return mask;
    }

    private static bool IsNeutral(BidiClass cls) =>
        cls is BidiClass.WS or BidiClass.ON or BidiClass.CS or BidiClass.ES or BidiClass.ET;

    private static BidiClass EffectiveStrong(BidiClass cls) => cls switch
    {
        BidiClass.L => BidiClass.L,
        // UAX #9 N1/N0: both EN and AN are treated as R when resolving neutrals.
        BidiClass.R or BidiClass.AL or BidiClass.AN or BidiClass.EN => BidiClass.R,
        _ => BidiClass.L
    };

    public static BidiClass Classify(char c)
    {
        if (c == '\u200E') return BidiClass.L;  // LRM
        if (c == '\u200F') return BidiClass.R;  // RLM
        if (c == '\u061C') return BidiClass.AL; // ALM
        if (ArabicUnicode.IsArabicDiacritic(c) || ArabicUnicode.IsCombiningMark(c))
            return BidiClass.NSM;
        if (ArabicUnicode.IsArabicLetter(c) || c == '\u0640' ||
            (c >= '\uFB50' && c <= '\uFDFF') ||
            (c >= '\uFE70' && c <= '\uFEFF'))
            return BidiClass.AL;
        if (ArabicUnicode.IsArabicIndicDigit(c))
            return BidiClass.AN;
        if ((c >= '\u0590' && c <= '\u05FF') || // Hebrew
            (c >= '\u0700' && c <= '\u074F') || // Syriac
            (c >= '\u0780' && c <= '\u07BF') || // Thaana
            (c >= '\u07C0' && c <= '\u07FF'))   // NKo
            return BidiClass.R;
        if (c >= '0' && c <= '9')
            return BidiClass.EN;
        if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
            return BidiClass.L;
        if (char.IsWhiteSpace(c))
            return BidiClass.WS;
        if (c is '+' or '-')
            return BidiClass.ES;
        if (c is '$' or '%' or '#' or '€' or '£' or '\u066A')
            return BidiClass.ET;
        if (c is '.' or ',' or ':' or '/' or '\u060C')
            return BidiClass.CS;
        if (char.IsLetter(c))
            return BidiClass.L;
        return BidiClass.ON;
    }
}
