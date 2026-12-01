// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;

namespace HTerminal.Arabic;

public sealed record ShapedGlyph(
    string VisualText,
    int LogicalStartIndex,
    int LogicalLength,
    bool IsLigature);

public sealed record ShapedArabicResult(
    string LogicalText,
    string ShapedText,
    IReadOnlyList<ShapedGlyph> Glyphs);

/// <summary>
/// Contextual Arabic glyph shaper supporting Isolated, Initial, Medial, Final forms,
/// mandatory Lam-Alef ligatures, transparent diacritics (Harakat), and Persian letters.
/// Strictly preserves logical text immutability and tracks logical-to-visual spans.
/// </summary>
public static class ArabicShaper
{
    public static ShapedArabicResult Shape(string logicalText)
    {
        if (string.IsNullOrEmpty(logicalText))
            return new ShapedArabicResult(string.Empty, string.Empty, Array.Empty<ShapedGlyph>());

        var glyphs = new List<ShapedGlyph>(logicalText.Length);
        var sb = new StringBuilder(logicalText.Length);
        int len = logicalText.Length;

        for (int i = 0; i < len; i++)
        {
            char current = logicalText[i];

            // Transparent diacritics attach visually to the preceding shaped glyph if present.
            if (ArabicJoiningTable.GetJoiningType(current) == ArabicJoiningType.Transparent)
            {
                sb.Append(current);
                if (glyphs.Count > 0)
                {
                    var prev = glyphs[^1];
                    glyphs[^1] = prev with
                    {
                        VisualText = prev.VisualText + current,
                        LogicalLength = prev.LogicalLength + 1
                    };
                }
                else
                {
                    glyphs.Add(new ShapedGlyph(current.ToString(), i, 1, false));
                }
                continue;
            }

            // Check mandatory Lam-Alef ligature (skipping transparent diacritics between Lam and Alef)
            if (current == '\u0644')
            {
                int nextNonTransparent = FindNextNonTransparent(logicalText, i + 1);
                if (nextNonTransparent >= 0)
                {
                    char nextChar = logicalText[nextNonTransparent];
                    bool prevJoinsLeft = PreviousJoinsLeft(logicalText, i);
                    if (ArabicJoiningTable.TryGetLamAlefLigature(nextChar, prevJoinsLeft, out char ligature))
                    {
                        var ligSb = new StringBuilder();
                        ligSb.Append(ligature);
                        // Preserve any diacritics that sat between Lam and Alef
                        for (int d = i + 1; d < nextNonTransparent; d++)
                            ligSb.Append(logicalText[d]);

                        string visual = ligSb.ToString();
                        sb.Append(visual);
                        glyphs.Add(new ShapedGlyph(visual, i, (nextNonTransparent - i) + 1, IsLigature: true));
                        i = nextNonTransparent;
                        continue;
                    }
                }
            }

            if (ArabicJoiningTable.TryGetForms(current, out var forms))
            {
                var jt = ArabicJoiningTable.GetJoiningType(current);
                bool joinRight = (jt is ArabicJoiningType.DualJoining or ArabicJoiningType.RightJoining) &&
                                 PreviousJoinsLeft(logicalText, i);
                bool joinLeft = (jt == ArabicJoiningType.DualJoining) &&
                                NextJoinsRight(logicalText, i);

                char shaped = (joinRight, joinLeft) switch
                {
                    (true, true) => forms.Medial,
                    (true, false) => forms.Final,
                    (false, true) => forms.Initial,
                    (false, false) => forms.Isolated
                };

                sb.Append(shaped);
                glyphs.Add(new ShapedGlyph(shaped.ToString(), i, 1, IsLigature: false));
            }
            else
            {
                sb.Append(current);
                glyphs.Add(new ShapedGlyph(current.ToString(), i, 1, IsLigature: false));
            }
        }

        return new ShapedArabicResult(logicalText, sb.ToString(), glyphs);
    }

    private static int FindPreviousNonTransparent(string text, int index)
    {
        for (int i = index - 1; i >= 0; i--)
        {
            if (ArabicJoiningTable.GetJoiningType(text[i]) != ArabicJoiningType.Transparent)
                return i;
        }
        return -1;
    }

    private static int FindNextNonTransparent(string text, int startIndex)
    {
        for (int i = startIndex; i < text.Length; i++)
        {
            if (ArabicJoiningTable.GetJoiningType(text[i]) != ArabicJoiningType.Transparent)
                return i;
        }
        return -1;
    }

    private static bool PreviousJoinsLeft(string text, int index)
    {
        int prev = FindPreviousNonTransparent(text, index);
        if (prev < 0) return false;
        var jt = ArabicJoiningTable.GetJoiningType(text[prev]);
        return jt is ArabicJoiningType.DualJoining or ArabicJoiningType.JoinCausing;
    }

    private static bool NextJoinsRight(string text, int index)
    {
        int next = FindNextNonTransparent(text, index + 1);
        if (next < 0) return false;
        var jt = ArabicJoiningTable.GetJoiningType(text[next]);
        return jt is ArabicJoiningType.DualJoining or ArabicJoiningType.RightJoining or ArabicJoiningType.JoinCausing;
    }
}
