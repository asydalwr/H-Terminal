// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Globalization;
using System.Text;

namespace HTerminal.Arabic;

public readonly record struct GraphemeClusterSpan(int StartIndex, int Length, string Text)
{
    public int EndExclusive => StartIndex + Length;
}

public static class ArabicUnicode
{
    public static bool IsArabicBlock(char c) =>
        (c >= '\u0600' && c <= '\u06FF') ||
        (c >= '\u0750' && c <= '\u077F') ||
        (c >= '\u0870' && c <= '\u089F') ||
        (c >= '\u08A0' && c <= '\u08FF') ||
        (c >= '\uFB50' && c <= '\uFDFF') ||
        (c >= '\uFE70' && c <= '\uFEFF');

    public static bool IsArabicLetter(char c) =>
        (c >= '\u0620' && c <= '\u064A') ||
        (c >= '\u066E' && c <= '\u066F') ||
        (c >= '\u0671' && c <= '\u06D3') ||
        c == '\u06D5' ||
        (c >= '\u06EE' && c <= '\u06EF') ||
        (c >= '\u06FA' && c <= '\u06FC') ||
        c == '\u06FF' ||
        (c >= '\u0750' && c <= '\u077F') ||
        (c >= '\u0870' && c <= '\u089F') ||
        (c >= '\u08A0' && c <= '\u08D2');

    public static bool IsArabicDiacritic(char c) =>
        (c >= '\u0610' && c <= '\u061A') ||
        (c >= '\u064B' && c <= '\u065F') ||
        c == '\u0670' ||
        (c >= '\u06D6' && c <= '\u06DC') ||
        (c >= '\u06DF' && c <= '\u06E4') ||
        (c >= '\u06E7' && c <= '\u06E8') ||
        (c >= '\u06EA' && c <= '\u06ED');

    public static bool IsCombiningMark(char c)
    {
        var cat = CharUnicodeInfo.GetUnicodeCategory(c);
        return cat is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.EnclosingMark
            or UnicodeCategory.SpacingCombiningMark;
    }

    public static bool IsArabicIndicDigit(char c) =>
        (c >= '\u0660' && c <= '\u0669') ||
        (c >= '\u06F0' && c <= '\u06F9');

    public static bool IsArabicPunctuation(char c) =>
        c is '\u060C' or '\u061B' or '\u061F' or '\u066A' or '\u066B' or '\u066C' or '\u066D' or '\u06D4';

    public static bool ContainsArabic(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsArabicLetter(c) || IsArabicIndicDigit(c) || IsArabicDiacritic(c) || IsArabicPunctuation(c) ||
                (c >= '\uFB50' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFF'))
                return true;
        }
        return false;
    }

    public static bool ContainsRtlOrBidiTrigger(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsArabicLetter(c) || IsArabicIndicDigit(c) || IsArabicDiacritic(c) || IsArabicPunctuation(c) ||
                c is '\u061C' or '\u200E' or '\u200F' ||
                (c >= '\u0590' && c <= '\u05FF') ||
                (c >= '\u0700' && c <= '\u07FF') ||
                (c >= '\uFB50' && c <= '\uFDFF') ||
                (c >= '\uFE70' && c <= '\uFEFF'))
                return true;
        }
        return false;
    }

    public static string NormalizeLogical(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;
        return input.Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Segments a Unicode string into extended grapheme clusters (preserving base + diacritics,
    /// combining marks, surrogate pairs, and emoji sequences).
    /// </summary>
    public static List<string> SegmentGraphemeClusters(string text)
    {
        var clusters = new List<string>();
        if (string.IsNullOrEmpty(text))
            return clusters;

        var enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
        {
            clusters.Add(enumerator.GetTextElement());
        }
        return clusters;
    }

    /// <summary>
    /// Segments a Unicode string into grapheme cluster spans with exact UTF-16 start and length indices.
    /// Guarantees surrogate pairs and base+diacritic clusters are never split across Bidi or selection ops.
    /// </summary>
    public static List<GraphemeClusterSpan> GetGraphemeClusterSpans(string text)
    {
        var spans = new List<GraphemeClusterSpan>();
        if (string.IsNullOrEmpty(text))
            return spans;

        int[] starts = StringInfo.ParseCombiningCharacters(text);
        for (int i = 0; i < starts.Length; i++)
        {
            int start = starts[i];
            int end = (i + 1 < starts.Length) ? starts[i + 1] : text.Length;
            int len = end - start;
            spans.Add(new GraphemeClusterSpan(start, len, text.Substring(start, len)));
        }
        return spans;
    }
}
