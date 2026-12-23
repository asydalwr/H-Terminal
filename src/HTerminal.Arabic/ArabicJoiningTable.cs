// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

namespace HTerminal.Arabic;

public enum ArabicJoiningType : byte
{
    NonJoining = 0,   // U
    RightJoining = 1, // R (joins only to previous/right)
    DualJoining = 2,  // D (joins both right and left)
    JoinCausing = 3,  // C (Tatweel U+0640, ZWJ U+200D)
    Transparent = 4   // T (Diacritics / Harakat / Combining marks)
}

public readonly record struct ArabicGlyphForms(char Isolated, char Final, char Initial, char Medial);

/// <summary>
/// Unicode Arabic Joining Type table and contextual presentation forms for standard Arabic
/// and extended Persian/Urdu/Kurdish characters, plus mandatory Lam-Alef ligatures.
/// Used for contextual analysis and non-DirectWrite glyph shaping; logical text is never mutated.
/// </summary>
public static class ArabicJoiningTable
{
    private static readonly Dictionary<char, (ArabicJoiningType Joining, ArabicGlyphForms Forms)> Map = new()
    {
        // Right-joining Arabic letters (R)
        ['\u0622'] = (ArabicJoiningType.RightJoining, new('\uFE81', '\uFE82', '\uFE81', '\uFE82')), // آ
        ['\u0623'] = (ArabicJoiningType.RightJoining, new('\uFE83', '\uFE84', '\uFE83', '\uFE84')), // أ
        ['\u0624'] = (ArabicJoiningType.RightJoining, new('\uFE85', '\uFE86', '\uFE85', '\uFE86')), // ؤ
        ['\u0625'] = (ArabicJoiningType.RightJoining, new('\uFE87', '\uFE88', '\uFE87', '\uFE88')), // إ
        ['\u0627'] = (ArabicJoiningType.RightJoining, new('\uFE8D', '\uFE8E', '\uFE8D', '\uFE8E')), // ا
        ['\u0629'] = (ArabicJoiningType.RightJoining, new('\uFE93', '\uFE94', '\uFE93', '\uFE94')), // ة
        ['\u062F'] = (ArabicJoiningType.RightJoining, new('\uFEA9', '\uFEAA', '\uFEA9', '\uFEAA')), // د
        ['\u0630'] = (ArabicJoiningType.RightJoining, new('\uFEAB', '\uFEAC', '\uFEAB', '\uFEAC')), // ذ
        ['\u0631'] = (ArabicJoiningType.RightJoining, new('\uFEAD', '\uFEAE', '\uFEAD', '\uFEAE')), // ر
        ['\u0632'] = (ArabicJoiningType.RightJoining, new('\uFEAF', '\uFEB0', '\uFEAF', '\uFEB0')), // ز
        ['\u0648'] = (ArabicJoiningType.RightJoining, new('\uFEED', '\uFEEE', '\uFEED', '\uFEEE')), // و
        ['\u0649'] = (ArabicJoiningType.RightJoining, new('\uFEEF', '\uFEF0', '\uFEEF', '\uFEF0')), // ى
        ['\u0671'] = (ArabicJoiningType.RightJoining, new('\uFB50', '\uFB51', '\uFB50', '\uFB51')), // ٱ
        ['\u0688'] = (ArabicJoiningType.RightJoining, new('\uFB88', '\uFB89', '\uFB88', '\uFB89')), // ڈ
        ['\u0691'] = (ArabicJoiningType.RightJoining, new('\uFB8C', '\uFB8D', '\uFB8C', '\uFB8D')), // ڑ
        ['\u0698'] = (ArabicJoiningType.RightJoining, new('\uFB8A', '\uFB8B', '\uFB8A', '\uFB8B')), // ژ
        ['\u06BA'] = (ArabicJoiningType.RightJoining, new('\uFB9E', '\uFB9F', '\uFB9E', '\uFB9F')), // ں
        ['\u06C0'] = (ArabicJoiningType.RightJoining, new('\uFBA4', '\uFBA5', '\uFBA4', '\uFBA5')), // ۀ
        ['\u06C3'] = (ArabicJoiningType.RightJoining, new('\u06C3', '\u06C3', '\u06C3', '\u06C3')), // ۃ
        ['\u06C6'] = (ArabicJoiningType.RightJoining, new('\uFBD9', '\uFBDA', '\uFBD9', '\uFBDA')), // ۆ
        ['\u06D2'] = (ArabicJoiningType.RightJoining, new('\uFBAE', '\uFBAF', '\uFBAE', '\uFBAF')), // ے
        ['\u06D5'] = (ArabicJoiningType.RightJoining, new('\u06D5', '\u06D5', '\u06D5', '\u06D5')), // ە

        // Non-joining Hamza
        ['\u0621'] = (ArabicJoiningType.NonJoining,   new('\uFE80', '\uFE80', '\uFE80', '\uFE80')), // ء

        // Dual-joining Arabic letters (D)
        ['\u0626'] = (ArabicJoiningType.DualJoining,  new('\uFE89', '\uFE8A', '\uFE8B', '\uFE8C')), // ئ
        ['\u0628'] = (ArabicJoiningType.DualJoining,  new('\uFE8F', '\uFE90', '\uFE91', '\uFE92')), // ب
        ['\u062A'] = (ArabicJoiningType.DualJoining,  new('\uFE95', '\uFE96', '\uFE97', '\uFE98')), // ت
        ['\u062B'] = (ArabicJoiningType.DualJoining,  new('\uFE99', '\uFE9A', '\uFE9B', '\uFE9C')), // ث
        ['\u062C'] = (ArabicJoiningType.DualJoining,  new('\uFE9D', '\uFE9E', '\uFE9F', '\uFEA0')), // ج
        ['\u062D'] = (ArabicJoiningType.DualJoining,  new('\uFEA1', '\uFEA2', '\uFEA3', '\uFEA4')), // ح
        ['\u062E'] = (ArabicJoiningType.DualJoining,  new('\uFEA5', '\uFEA6', '\uFEA7', '\uFEA8')), // خ
        ['\u0633'] = (ArabicJoiningType.DualJoining,  new('\uFEB1', '\uFEB2', '\uFEB3', '\uFEB4')), // س
        ['\u0634'] = (ArabicJoiningType.DualJoining,  new('\uFEB5', '\uFEB6', '\uFEB7', '\uFEB8')), // ش
        ['\u0635'] = (ArabicJoiningType.DualJoining,  new('\uFEB9', '\uFEBA', '\uFEBB', '\uFEBC')), // ص
        ['\u0636'] = (ArabicJoiningType.DualJoining,  new('\uFEBD', '\uFEBE', '\uFEBF', '\uFEC0')), // ض
        ['\u0637'] = (ArabicJoiningType.DualJoining,  new('\uFEC1', '\uFEC2', '\uFEC3', '\uFEC4')), // ط
        ['\u0638'] = (ArabicJoiningType.DualJoining,  new('\uFEC5', '\uFEC6', '\uFEC7', '\uFEC8')), // ظ
        ['\u0639'] = (ArabicJoiningType.DualJoining,  new('\uFEC9', '\uFECA', '\uFECB', '\uFECC')), // ع
        ['\u063A'] = (ArabicJoiningType.DualJoining,  new('\uFECD', '\uFECE', '\uFECF', '\uFED0')), // غ
        ['\u0641'] = (ArabicJoiningType.DualJoining,  new('\uFED1', '\uFED2', '\uFED3', '\uFED4')), // ف
        ['\u0642'] = (ArabicJoiningType.DualJoining,  new('\uFED5', '\uFED6', '\uFED7', '\uFED8')), // ق
        ['\u0643'] = (ArabicJoiningType.DualJoining,  new('\uFED9', '\uFEDA', '\uFEDB', '\uFEDC')), // ك
        ['\u0644'] = (ArabicJoiningType.DualJoining,  new('\uFEDD', '\uFEDE', '\uFEDF', '\uFEE0')), // ل
        ['\u0645'] = (ArabicJoiningType.DualJoining,  new('\uFEE1', '\uFEE2', '\uFEE3', '\uFEE4')), // م
        ['\u0646'] = (ArabicJoiningType.DualJoining,  new('\uFEE5', '\uFEE6', '\uFEE7', '\uFEE8')), // ن
        ['\u0647'] = (ArabicJoiningType.DualJoining,  new('\uFEE9', '\uFEEA', '\uFEEB', '\uFEEC')), // ه
        ['\u064A'] = (ArabicJoiningType.DualJoining,  new('\uFEF1', '\uFEF2', '\uFEF3', '\uFEF4')), // ي

        // Persian / Urdu / Maghrebi / Kurdish Extended Dual-Joining Letters
        ['\u0679'] = (ArabicJoiningType.DualJoining,  new('\uFB66', '\uFB67', '\uFB68', '\uFB69')), // ٹ
        ['\u067E'] = (ArabicJoiningType.DualJoining,  new('\uFB56', '\uFB57', '\uFB58', '\uFB59')), // پ
        ['\u0686'] = (ArabicJoiningType.DualJoining,  new('\uFB7A', '\uFB7B', '\uFB7C', '\uFB7D')), // چ
        ['\u06A4'] = (ArabicJoiningType.DualJoining,  new('\uFB6A', '\uFB6B', '\uFB6C', '\uFB6D')), // ڤ
        ['\u06A8'] = (ArabicJoiningType.DualJoining,  new('\u06A8', '\u06A8', '\u06A8', '\u06A8')), // ڨ
        ['\u06A9'] = (ArabicJoiningType.DualJoining,  new('\uFB8E', '\uFB8F', '\uFB90', '\uFB91')), // ک
        ['\u06AD'] = (ArabicJoiningType.DualJoining,  new('\uFBD3', '\uFBD4', '\uFBD5', '\uFBD6')), // ڭ
        ['\u06AF'] = (ArabicJoiningType.DualJoining,  new('\uFB92', '\uFB93', '\uFB94', '\uFB95')), // گ
        ['\u06B5'] = (ArabicJoiningType.DualJoining,  new('\u06B5', '\u06B5', '\u06B5', '\u06B5')), // ڵ
        ['\u06BB'] = (ArabicJoiningType.DualJoining,  new('\uFBA0', '\uFBA1', '\uFBA2', '\uFBA3')), // ڻ
        ['\u06BE'] = (ArabicJoiningType.DualJoining,  new('\uFBAA', '\uFBAB', '\uFBAC', '\uFBAD')), // ھ
        ['\u06C1'] = (ArabicJoiningType.DualJoining,  new('\uFBA6', '\uFBA7', '\uFBA8', '\uFBA9')), // ہ
        ['\u06CC'] = (ArabicJoiningType.DualJoining,  new('\uFBFC', '\uFBFD', '\uFBFE', '\uFBFF')), // ی
        ['\u06CE'] = (ArabicJoiningType.DualJoining,  new('\u06CE', '\u06CE', '\u06CE', '\u06CE')), // ێ
        ['\u06D0'] = (ArabicJoiningType.DualJoining,  new('\uFBE4', '\uFBE5', '\uFBE6', '\uFBE7')), // ې
    };

    // Unicode Presentation Forms-B only defines single-codepoint Lam-Alef ligatures for these four Alef forms.
    // U+0671 (Alef Wasla) relies on OpenType/HarfBuzz shaping and has no standalone presentation codepoint.
    private static readonly Dictionary<char, (char Isolated, char Final)> LamAlefLigatures = new()
    {
        ['\u0622'] = ('\uFEF5', '\uFEF6'), // لآ
        ['\u0623'] = ('\uFEF7', '\uFEF8'), // لأ
        ['\u0625'] = ('\uFEF9', '\uFEFA'), // لإ
        ['\u0627'] = ('\uFEFB', '\uFEFC'), // لا
    };

    public static ArabicJoiningType GetJoiningType(char c)
    {
        if (c == '\u0640' || c == '\u200D')
            return ArabicJoiningType.JoinCausing;
        if (ArabicUnicode.IsArabicDiacritic(c) || ArabicUnicode.IsCombiningMark(c))
            return ArabicJoiningType.Transparent;
        return Map.TryGetValue(c, out var entry) ? entry.Joining : ArabicJoiningType.NonJoining;
    }

    public static bool TryGetForms(char c, out ArabicGlyphForms forms)
    {
        if (Map.TryGetValue(c, out var entry))
        {
            forms = entry.Forms;
            return true;
        }
        forms = default;
        return false;
    }

    public static bool TryGetLamAlefLigature(char alef, bool joinRight, out char ligature)
    {
        if (LamAlefLigatures.TryGetValue(alef, out var pair))
        {
            ligature = joinRight ? pair.Final : pair.Isolated;
            return true;
        }
        ligature = default;
        return false;
    }
}
