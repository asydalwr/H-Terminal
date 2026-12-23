// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.InteropServices;

namespace HTerminal.Platform.Windows;

public readonly record struct DirectWriteTextMetrics(
    float Width,
    float WidthIncludingTrailingWhitespace,
    float Height,
    float Top,
    float Left,
    uint LineCount);

/// <summary>
/// Real native DirectWrite (dwrite.dll) COM interop for font discovery,
/// Arabic glyph coverage inspection, and native DirectWrite text layout measurement.
/// </summary>
public static class DirectWriteInterop
{
    private static readonly Guid IidIDWriteFactory = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
    private const uint DWRITE_FACTORY_TYPE_SHARED = 0;

    [DllImport("dwrite.dll", PreserveSig = true)]
    private static extern int DWriteCreateFactory(
        uint factoryType,
        ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IDWriteFactory factory);

    [ComImport, Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteFactory
    {
        int GetSystemFontCollection([MarshalAs(UnmanagedType.Interface)] out IDWriteFontCollection fontCollection, [MarshalAs(UnmanagedType.Bool)] bool checkForUpdates);
        int CreateCustomFontCollection(IntPtr collectionLoader, IntPtr collectionKey, uint collectionKeySize, out IntPtr fontCollection);
        int RegisterFontCollectionLoader(IntPtr fontCollectionLoader);
        int UnregisterFontCollectionLoader(IntPtr fontCollectionLoader);
        int CreateFontFileReference([MarshalAs(UnmanagedType.LPWStr)] string filePath, IntPtr lastWriteTime, out IntPtr fontFile);
        int CreateCustomFontFileReference(IntPtr fontFileReferenceKey, uint fontFileReferenceKeySize, IntPtr fontFileLoader, out IntPtr fontFile);
        int CreateFontFace(int fontFaceType, uint numberOfFiles, IntPtr fontFiles, uint faceIndex, int fontFaceSimulationFlags, out IntPtr fontFace);
        int CreateRenderingParams(out IntPtr renderingParams);
        int CreateMonitorRenderingParams(IntPtr monitor, out IntPtr renderingParams);
        int CreateCustomRenderingParams(float gamma, float enhancedContrast, float clearTypeLevel, int pixelGeometry, int renderingMode, out IntPtr renderingParams);
        int RegisterFontFileLoader(IntPtr fontFileLoader);
        int UnregisterFontFileLoader(IntPtr fontFileLoader);
        int CreateTextFormat(
            [MarshalAs(UnmanagedType.LPWStr)] string fontFamilyName,
            IDWriteFontCollection? fontCollection,
            int fontWeight,
            int fontStyle,
            int fontStretch,
            float fontSize,
            [MarshalAs(UnmanagedType.LPWStr)] string localeName,
            [MarshalAs(UnmanagedType.Interface)] out IDWriteTextFormat textFormat);
        int CreateTypography(out IntPtr typography);
        int GetGdiInterop(out IntPtr gdiInterop);
        int CreateTextLayout(
            [MarshalAs(UnmanagedType.LPWStr)] string @string,
            uint stringLength,
            IDWriteTextFormat textFormat,
            float maxWidth,
            float maxHeight,
            [MarshalAs(UnmanagedType.Interface)] out IDWriteTextLayout textLayout);
        int CreateGdiCompatibleTextLayout(
            [MarshalAs(UnmanagedType.LPWStr)] string @string,
            uint stringLength,
            IDWriteTextFormat textFormat,
            float layoutWidth,
            float layoutHeight,
            float pixelsPerDip,
            IntPtr transform,
            [MarshalAs(UnmanagedType.Bool)] bool useGdiNatural,
            out IntPtr textLayout);
        int CreateEllipsisTrimmingSign(IDWriteTextFormat textFormat, out IntPtr trimmingSign);
        int CreateTextAnalyzer(out IntPtr textAnalyzer);
        int CreateNumberSubstitution(int substitutionMethod, [MarshalAs(UnmanagedType.LPWStr)] string localeName, [MarshalAs(UnmanagedType.Bool)] bool ignoreUserOverride, out IntPtr numberSubstitution);
        int CreateGlyphRunAnalysis(IntPtr glyphRun, float pixelsPerDip, IntPtr transform, int renderingMode, int measuringMode, float baselineOriginX, float baselineOriginY, out IntPtr glyphRunAnalysis);
    }

    [ComImport, Guid("a84cee02-3eea-4eee-a827-87c1a02a0fcc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteFontCollection
    {
        uint GetFontFamilyCount();
        int GetFontFamily(uint index, [MarshalAs(UnmanagedType.Interface)] out IDWriteFontFamily fontFamily);
        int FindFamilyName([MarshalAs(UnmanagedType.LPWStr)] string familyName, out uint index, [MarshalAs(UnmanagedType.Bool)] out bool exists);
        int GetFontFromFontFace(IntPtr fontFace, out IntPtr font);
    }

    [ComImport, Guid("da20d8ef-812a-4c43-9802-62ec4abd7adf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteFontFamily
    {
        int GetFontCollection(out IntPtr fontCollection);
        uint GetFontCount();
        int GetFont(uint index, [MarshalAs(UnmanagedType.Interface)] out IDWriteFont font);
        int GetFamilyNames(out IntPtr names);
        int GetFirstMatchingFont(int weight, int stretch, int style, [MarshalAs(UnmanagedType.Interface)] out IDWriteFont matchingFont);
        int GetMatchingFonts(int weight, int stretch, int style, out IntPtr matchingFonts);
    }

    [ComImport, Guid("acd16696-8c14-4f5d-877e-fe3fc1d32737"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteFont
    {
        int GetFontFamily(out IntPtr fontFamily);
        int GetWeight();
        int GetStretch();
        int GetStyle();
        [return: MarshalAs(UnmanagedType.Bool)]
        bool IsSymbolFont();
        int GetFaceNames(out IntPtr names);
        int GetInformationalStrings(int informationalStringID, out IntPtr informationalStrings, [MarshalAs(UnmanagedType.Bool)] out bool exists);
        int GetSimulations();
        void GetMetrics(out DWRITE_FONT_METRICS fontMetrics);
        int HasCharacter(uint unicodeValue, [MarshalAs(UnmanagedType.Bool)] out bool exists);
        int CreateFontFace(out IntPtr fontFace);
    }

    [ComImport, Guid("9c906818-31d7-4fd3-a151-7c5e225db55a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteTextFormat
    {
        int SetTextAlignment(int textAlignment);
        int SetParagraphAlignment(int paragraphAlignment);
        int SetWordWrapping(int wordWrapping);
        int SetReadingDirection(int readingDirection);
        int SetFlowDirection(int flowDirection);
        int SetIncrementalTabStop(float incrementalTabStop);
        int SetTrimming(IntPtr trimmingOptions, IntPtr trimmingSign);
        int SetLineSpacing(int lineSpacingMethod, float lineSpacing, float baseline);
        int GetTextAlignment();
        int GetParagraphAlignment();
        int GetWordWrapping();
        int GetReadingDirection();
        int GetFlowDirection();
        float GetIncrementalTabStop();
        int GetTrimming(out IntPtr trimmingOptions, out IntPtr trimmingSign);
        int GetLineSpacing(out int lineSpacingMethod, out float lineSpacing, out float baseline);
        int GetFontCollection(out IntPtr fontCollection);
        uint GetFontFamilyNameLength();
        int GetFontFamilyName(IntPtr fontFamilyName, uint nameSize);
        int GetFontWeight();
        int GetFontStyle();
        int GetFontStretch();
        float GetFontSize();
        uint GetLocaleNameLength();
        int GetLocaleName(IntPtr localeName, uint nameSize);
    }

    [ComImport, Guid("53737037-6d14-410b-9bfe-0b182bb70961"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteTextLayout : IDWriteTextFormat
    {
        new int SetTextAlignment(int textAlignment);
        new int SetParagraphAlignment(int paragraphAlignment);
        new int SetWordWrapping(int wordWrapping);
        new int SetReadingDirection(int readingDirection);
        new int SetFlowDirection(int flowDirection);
        new int SetIncrementalTabStop(float incrementalTabStop);
        new int SetTrimming(IntPtr trimmingOptions, IntPtr trimmingSign);
        new int SetLineSpacing(int lineSpacingMethod, float lineSpacing, float baseline);
        new int GetTextAlignment();
        new int GetParagraphAlignment();
        new int GetWordWrapping();
        new int GetReadingDirection();
        new int GetFlowDirection();
        new float GetIncrementalTabStop();
        new int GetTrimming(out IntPtr trimmingOptions, out IntPtr trimmingSign);
        new int GetLineSpacing(out int lineSpacingMethod, out float lineSpacing, out float baseline);
        new int GetFontCollection(out IntPtr fontCollection);
        new uint GetFontFamilyNameLength();
        new int GetFontFamilyName(IntPtr fontFamilyName, uint nameSize);
        new int GetFontWeight();
        new int GetFontStyle();
        new int GetFontStretch();
        new float GetFontSize();
        new uint GetLocaleNameLength();
        new int GetLocaleName(IntPtr localeName, uint nameSize);

        int SetMaxWidth(float maxWidth);
        int SetMaxHeight(float maxHeight);
        int SetFontCollection(IntPtr fontCollection, DWRITE_TEXT_RANGE textRange);
        int SetFontFamilyName([MarshalAs(UnmanagedType.LPWStr)] string fontFamilyName, DWRITE_TEXT_RANGE textRange);
        int SetFontWeight(int fontWeight, DWRITE_TEXT_RANGE textRange);
        int SetFontStyle(int fontStyle, DWRITE_TEXT_RANGE textRange);
        int SetFontStretch(int fontStretch, DWRITE_TEXT_RANGE textRange);
        int SetFontSize(float fontSize, DWRITE_TEXT_RANGE textRange);
        int SetUnderline([MarshalAs(UnmanagedType.Bool)] bool hasUnderline, DWRITE_TEXT_RANGE textRange);
        int SetStrikethrough([MarshalAs(UnmanagedType.Bool)] bool hasStrikethrough, DWRITE_TEXT_RANGE textRange);
        int SetDrawingEffect([MarshalAs(UnmanagedType.IUnknown)] object drawingEffect, DWRITE_TEXT_RANGE textRange);
        int SetInlineObject(IntPtr inlineObject, DWRITE_TEXT_RANGE textRange);
        int SetTypography(IntPtr typography, DWRITE_TEXT_RANGE textRange);
        int SetLocaleName([MarshalAs(UnmanagedType.LPWStr)] string localeName, DWRITE_TEXT_RANGE textRange);
        float GetMaxWidth();
        float GetMaxHeight();
        int GetFontCollection2(uint currentPosition, out IntPtr fontCollection, out DWRITE_TEXT_RANGE textRange);
        int GetFontFamilyNameLength2(uint currentPosition, out uint nameLength, out DWRITE_TEXT_RANGE textRange);
        int GetFontFamilyName2(uint currentPosition, IntPtr fontFamilyName, uint nameSize, out DWRITE_TEXT_RANGE textRange);
        int GetFontWeight2(uint currentPosition, out int fontWeight, out DWRITE_TEXT_RANGE textRange);
        int GetFontStyle2(uint currentPosition, out int fontStyle, out DWRITE_TEXT_RANGE textRange);
        int GetFontStretch2(uint currentPosition, out int fontStretch, out DWRITE_TEXT_RANGE textRange);
        int GetFontSize2(uint currentPosition, out float fontSize, out DWRITE_TEXT_RANGE textRange);
        int GetUnderline(uint currentPosition, [MarshalAs(UnmanagedType.Bool)] out bool hasUnderline, out DWRITE_TEXT_RANGE textRange);
        int GetStrikethrough(uint currentPosition, [MarshalAs(UnmanagedType.Bool)] out bool hasStrikethrough, out DWRITE_TEXT_RANGE textRange);
        int GetDrawingEffect(uint currentPosition, out IntPtr drawingEffect, out DWRITE_TEXT_RANGE textRange);
        int GetInlineObject(uint currentPosition, out IntPtr inlineObject, out DWRITE_TEXT_RANGE textRange);
        int GetTypography(uint currentPosition, out IntPtr typography, out DWRITE_TEXT_RANGE textRange);
        int GetLocaleNameLength2(uint currentPosition, out uint nameLength, out DWRITE_TEXT_RANGE textRange);
        int GetLocaleName2(uint currentPosition, IntPtr localeName, uint nameSize, out DWRITE_TEXT_RANGE textRange);
        int Draw(IntPtr clientDrawingContext, IntPtr renderer, float originX, float originY);
        int GetLineMetrics(IntPtr lineMetrics, uint maxLineCount, out uint actualLineCount);
        int GetMetrics(out DWRITE_TEXT_METRICS textMetrics);
        int GetOverhangMetrics(out DWRITE_OVERHANG_METRICS overhangs);
        int GetClusterMetrics(IntPtr clusterMetrics, uint maxClusterCount, out uint actualClusterCount);
        int DetermineMinWidth(out float minWidth);
        int HitTestPoint(float pointX, float pointY, [MarshalAs(UnmanagedType.Bool)] out bool isTrailingHit, [MarshalAs(UnmanagedType.Bool)] out bool isInside, out DWRITE_HIT_TEST_METRICS hitTestMetrics);
        int HitTestTextPosition(uint textPosition, [MarshalAs(UnmanagedType.Bool)] bool isTrailingHit, out float pointX, out float pointY, out DWRITE_HIT_TEST_METRICS hitTestMetrics);
        int HitTestTextRange(uint textPosition, uint textLength, float originX, float originY, IntPtr hitTestMetrics, uint maxHitTestMetricsCount, out uint actualHitTestMetricsCount);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWRITE_OVERHANG_METRICS { public float Left; public float Top; public float Right; public float Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWRITE_TEXT_RANGE { public uint StartPosition; public uint Length; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWRITE_FONT_METRICS
    {
        public ushort DesignUnitsPerEm;
        public ushort Ascent;
        public ushort Descent;
        public short LineGap;
        public ushort CapHeight;
        public ushort XHeight;
        public short UnderlinePosition;
        public ushort UnderlineThickness;
        public short StrikethroughPosition;
        public ushort StrikethroughThickness;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWRITE_TEXT_METRICS
    {
        public float Left;
        public float Top;
        public float Width;
        public float WidthIncludingTrailingWhitespace;
        public float Height;
        public float LayoutWidth;
        public float LayoutHeight;
        public uint MaxBidiReorderingDepth;
        public uint LineCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWRITE_HIT_TEST_METRICS
    {
        public uint TextPosition;
        public uint Length;
        public float Left;
        public float Top;
        public float Width;
        public float Height;
        public uint BidiLevel;
        [MarshalAs(UnmanagedType.Bool)] public bool IsText;
        [MarshalAs(UnmanagedType.Bool)] public bool IsTrimmed;
    }

    public static bool IsAvailable
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return false;
            try
            {
                Guid iid = IidIDWriteFactory;
                int hr = DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, ref iid, out var factory);
                if (hr == 0 && factory is not null)
                {
                    Marshal.ReleaseComObject(factory);
                    return true;
                }
            }
            catch { }
            return false;
        }
    }

    public static bool FontSupportsArabic(string fontFamilyList)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(fontFamilyList))
            return false;

        try
        {
            Guid iid = IidIDWriteFactory;
            if (DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, ref iid, out var factory) != 0)
                return false;

            try
            {
                if (factory.GetSystemFontCollection(out var collection, false) != 0)
                    return false;

                try
                {
                    foreach (var rawName in fontFamilyList.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        string name = rawName.Trim();
                        if (collection.FindFamilyName(name, out uint idx, out bool exists) == 0 && exists)
                        {
                            if (collection.GetFontFamily(idx, out var family) == 0)
                            {
                                try
                                {
                                    if (family.GetFirstMatchingFont(400, 5, 0, out var font) == 0)
                                    {
                                        try
                                        {
                                            // Check Arabic Beh (U+0628) + Fatha (U+064E)
                                            if (font.HasCharacter(0x0628, out bool hasBeh) == 0 && hasBeh &&
                                                font.HasCharacter(0x064E, out bool hasFatha) == 0 && hasFatha)
                                            {
                                                return true;
                                            }
                                        }
                                        finally { Marshal.ReleaseComObject(font); }
                                    }
                                }
                                finally { Marshal.ReleaseComObject(family); }
                            }
                        }
                    }
                }
                finally { Marshal.ReleaseComObject(collection); }
            }
            finally { Marshal.ReleaseComObject(factory); }
        }
        catch { }

        return false;
    }

    public static DirectWriteTextMetrics? MeasureText(
        string text,
        string fontFamily = "Segoe UI",
        float fontSize = 14.0f,
        bool rightToLeftReading = false,
        float maxWidth = 4096.0f)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(text))
            return null;

        try
        {
            Guid iid = IidIDWriteFactory;
            if (DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, ref iid, out var factory) != 0)
                return null;

            try
            {
                string primaryFont = fontFamily.Split(',', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
                if (factory.CreateTextFormat(primaryFont, null, 400, 0, 5, fontSize, "ar-SA", out var format) != 0)
                    return null;

                try
                {
                    if (rightToLeftReading)
                        _ = format.SetReadingDirection(1); // DWRITE_READING_DIRECTION_RIGHT_TO_LEFT

                    if (factory.CreateTextLayout(text, (uint)text.Length, format, maxWidth, 512.0f, out var layout) != 0)
                        return null;

                    try
                    {
                        if (layout.GetMetrics(out var m) == 0)
                        {
                            return new DirectWriteTextMetrics(
                                m.Width,
                                m.WidthIncludingTrailingWhitespace,
                                m.Height,
                                m.Top,
                                m.Left,
                                m.LineCount);
                        }
                    }
                    finally { Marshal.ReleaseComObject(layout); }
                }
                finally { Marshal.ReleaseComObject(format); }
            }
            finally { Marshal.ReleaseComObject(factory); }
        }
        catch { }

        return null;
    }
}
