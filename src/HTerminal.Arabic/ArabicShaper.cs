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
/// O(N) contextual Arabic glyph shaper supporting Isolated, Initial, Medial, Final forms,
/// mandatory Lam-Alef ligatures, transparent diacritics (Harakat), surrogate pairs, and extended Arabic letters.
/// Strictly preserves logical text immutability and tracks logical-to-visual spans.
/// </summary>
public static class ArabicShaper
{
    public static ShapedArabicResult Shape(string logicalText)
    {
        if (string.IsNullOrEmpty(logicalText))
            return new ShapedArabicResult(string.Empty, string.Empty, Array.Empty<ShapedGlyph>());

        int len = logicalText.Length;
        var joinTypes = new ArabicJoiningType[len];
        for (int i = 0; i < len; i++)
            joinTypes[i] = ArabicJoiningTable.GetJoiningType(logicalText[i]);

        // Precompute previous and next non-transparent indices in O(N) to prevent O(N^2) diacritic DoS.
        var prevNonTrans = new int[len];
        int last = -1;
        for (int i = 0; i < len; i++)
        {
            prevNonTrans[i] = last;
            if (joinTypes[i] != ArabicJoiningType.Transparent)
                last = i;
        }

        var nextNonTrans = new int[len];
        int next = -1;
        for (int i = len - 1; i >= 0; i--)
        {
            nextNonTrans[i] = next;
            if (joinTypes[i] != ArabicJoiningType.Transparent)
                next = i;
        }

        var glyphs = new List<ShapedGlyph>(len);
        var sb = new StringBuilder(len);

        for (int i = 0; i < len; i++)
        {
            char current = logicalText[i];

            // Keep UTF-16 surrogate pairs intact as a single glyph.
            if (char.IsHighSurrogate(current) && i + 1 < len && char.IsLowSurrogate(logicalText[i + 1]))
            {
                string pair = logicalText.Substring(i, 2);
                sb.Append(pair);
                glyphs.Add(new ShapedGlyph(pair, i, 2, IsLigature: false));
                i++;
                continue;
            }

            // Transparent diacritics attach visually to the preceding shaped glyph if present.
            if (joinTypes[i] == ArabicJoiningType.Transparent)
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
                int nextIdx = nextNonTrans[i];
                if (nextIdx >= 0)
                {
                    char nextChar = logicalText[nextIdx];
                    int prevIdx = prevNonTrans[i];
                    bool prevJoinsLeft = prevIdx >= 0 && joinTypes[prevIdx] is ArabicJoiningType.DualJoining or ArabicJoiningType.JoinCausing;
                    if (ArabicJoiningTable.TryGetLamAlefLigature(nextChar, prevJoinsLeft, out char ligature))
                    {
                        var ligSb = new StringBuilder();
                        ligSb.Append(ligature);
                        for (int d = i + 1; d < nextIdx; d++)
                            ligSb.Append(logicalText[d]);

                        string visual = ligSb.ToString();
                        sb.Append(visual);
                        glyphs.Add(new ShapedGlyph(visual, i, (nextIdx - i) + 1, IsLigature: true));
                        i = nextIdx;
                        continue;
                    }
                }
            }

            if (ArabicJoiningTable.TryGetForms(current, out var forms))
            {
                var jt = joinTypes[i];
                int prevIdx = prevNonTrans[i];
                int nextIdx = nextNonTrans[i];

                bool joinRight = (jt is ArabicJoiningType.DualJoining or ArabicJoiningType.RightJoining) &&
                                 prevIdx >= 0 &&
                                 joinTypes[prevIdx] is ArabicJoiningType.DualJoining or ArabicJoiningType.JoinCausing;

                bool joinLeft = (jt == ArabicJoiningType.DualJoining) &&
                                nextIdx >= 0 &&
                                joinTypes[nextIdx] is ArabicJoiningType.DualJoining or ArabicJoiningType.RightJoining or ArabicJoiningType.JoinCausing;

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
}
