using HTerminal.Arabic;
using Xunit;

namespace HTerminal.ArabicTests;

public sealed class ArabicEngineTests
{
    [Theory]
    [InlineData("مرحبا بالعالم")]
    [InlineData("Hello مرحبا 123")]
    [InlineData("المستخدم: Hayder")]
    [InlineData(@"C:\Users\Hayder\Desktop")]
    [InlineData("اكتب الأمر التالي: Get-ChildItem")]
    [InlineData(@"مرحبا Hello 123 C:\Users\Hayder\Desktop")]
    [InlineData("السَّلَامُ عَلَيْكُمْ وَرَحْمَةُ اللَّهِ")]
    [InlineData("العدد ١٢٣٤٥ و 67890")]
    [InlineData("الموقع: https://learn.microsoft.com/windows")]
    [InlineData("النص (بين أقواس) [ومربعات]")]
    [InlineData("Hello (مرحبا) العالم")]
    [InlineData(@"المسار: ""C:\Users\حيدر\Desktop""")]
    [InlineData("🚀 مرحبا بالعالم")]
    public void LayoutEngine_PreservesExactLogicalTextOnFullSelectionCopy(string input)
    {
        var engine = new ArabicTextLayoutEngine();
        var layout = engine.LayoutLine(input, enableBidi: true, enableArabicShaping: true);

        Assert.Equal(input, layout.LogicalText);
        Assert.Equal(input.Length, layout.VisualToLogicalMap.Length);
        Assert.Equal(input.Length, layout.LogicalToVisualMap.Length);

        string copied = layout.ExtractLogicalSelection(0, input.Length - 1);
        Assert.Equal(input, copied);
    }

    [Fact]
    public void LayoutEngine_PartialSelection_PreservesExactWordWithoutReversal()
    {
        var engine = new ArabicTextLayoutEngine();
        string line = "اكتب الأمر التالي: Get-ChildItem";
        var layout = engine.LayoutLine(line);

        // Select just "Get-ChildItem" visually (on the left side of the RTL paragraph)
        int startV = layout.LogicalToVisualMap[line.IndexOf('G')];
        int endV = layout.LogicalToVisualMap[line.Length - 1];
        string copiedLtr = layout.ExtractLogicalSelection(startV, endV);
        Assert.Equal("Get-ChildItem", copiedLtr);

        // Select just "اكتب" visually
        int a0 = layout.LogicalToVisualMap[0];
        int a1 = layout.LogicalToVisualMap[3];
        string copiedAr = layout.ExtractLogicalSelection(a0, a1);
        Assert.Equal("اكتب", copiedAr);
    }

    [Fact]
    public void BidiEngine_SurrogatePairsAndDiacritics_NeverInvertCodeUnits()
    {
        string input = "🚀 مرحبًا بالعالم";
        var bidi = BidiEngine.ResolveLayout(input);

        // High surrogate (index 0) must still immediately precede low surrogate (index 1) in visual order
        int vHigh = bidi.LogicalToVisualMap[0];
        int vLow = bidi.LogicalToVisualMap[1];
        Assert.Equal(vHigh + 1, vLow);

        // Selection ending at base char 'ب' (index 6) must expand to include its combining Fathatan (index 7)
        string copiedCluster = VisualLineLayout.ExtractLogicalRangeClusterAligned(input, 3, 6);
        Assert.Equal("مرحب\u064B", copiedCluster);

        // Full word "مرحبًا" (indices 3..8)
        string copiedWord = VisualLineLayout.ExtractLogicalRangeClusterAligned(input, 3, 8);
        Assert.Equal("مرحبًا", copiedWord);
    }

    [Fact]
    public void BidiEngine_PairedBracketsN0_KeepsMatchedParenthesesInMixedLine()
    {
        string input = "Hello (مرحبا) العالم";
        var layout = new ArabicTextLayoutEngine().LayoutLine(input);

        // '(' at index 6 and ')' at index 12 must not both turn into '(' via asymmetrical mirroring
        var openSeg = layout.VisualSegments.First(s => s.LogicalStart <= 6 && s.LogicalStart + s.LogicalLength > 6);
        var closeSeg = layout.VisualSegments.First(s => s.LogicalStart <= 12 && s.LogicalStart + s.LogicalLength > 12);
        Assert.False(openSeg.IsRightToLeft);
        Assert.False(closeSeg.IsRightToLeft);
    }

    [Fact]
    public void ArabicShaper_ShapesContextualFormsAndLamAlefLigatures()
    {
        var shaped = ArabicShaper.Shape("مرحبا");
        Assert.Equal("مرحبا", shaped.LogicalText);
        Assert.Equal('\uFEE3', shaped.ShapedText[0]); // م initial
        Assert.Equal('\uFEAE', shaped.ShapedText[1]); // ر final
        Assert.Equal('\uFEA3', shaped.ShapedText[2]); // ح initial
        Assert.Equal('\uFE92', shaped.ShapedText[3]); // ب medial
        Assert.Equal('\uFE8E', shaped.ShapedText[4]); // ا final

        var ligIsolated = ArabicShaper.Shape("لا");
        Assert.Single(ligIsolated.Glyphs);
        Assert.True(ligIsolated.Glyphs[0].IsLigature);
        Assert.Equal("\uFEFB", ligIsolated.ShapedText);

        var ligFinal = ArabicShaper.Shape("بلا");
        Assert.Equal(2, ligFinal.Glyphs.Count);
        Assert.Equal('\uFE91', ligFinal.ShapedText[0]); // ب initial
        Assert.Equal('\uFEFC', ligFinal.ShapedText[1]); // لا final
    }

    [Fact]
    public void ArabicShaper_TransparentDiacriticsDoNotBreakLetterJoining()
    {
        string withHarakat = "ب\u064Eاب";
        var shaped = ArabicShaper.Shape(withHarakat);
        Assert.Equal('\uFE91', shaped.ShapedText[0]); // ب initial
        Assert.Equal('\u064E', shaped.ShapedText[1]); // Fatha preserved
        Assert.Equal('\uFE8E', shaped.ShapedText[2]); // ا final
        Assert.Equal('\uFE8F', shaped.ShapedText[3]); // ب isolated
    }

    [Fact]
    public void ArabicShaper_SupportsPersianKurdishAndUrduExtendedCharacters()
    {
        var shaped = ArabicShaper.Shape("پژوهش ڤہ");
        Assert.Equal("پژوهش ڤہ", shaped.LogicalText);
        Assert.Equal('\uFB58', shaped.ShapedText[0]); // پ initial
        Assert.Equal('\uFB8B', shaped.ShapedText[1]); // ژ final
        Assert.Equal('\uFB6C', shaped.ShapedText[6]); // ڤ initial
        Assert.Equal('\uFBA7', shaped.ShapedText[7]); // ہ final
    }

    [Fact]
    public void BidiEngine_KeepsWindowsPathsAndUrlsIntactInMixedArabicLines()
    {
        string line = @"المسار: C:\Users\Hayder\Desktop";
        var bidi = BidiEngine.ResolveLayout(line);
        Assert.Equal(TextDirection.RightToLeft, bidi.BaseDirection);
        Assert.Contains(bidi.VisualRuns, r => !r.IsRightToLeft && r.LogicalSlice.Contains(@"C:\Users\Hayder\Desktop"));
    }

    [Fact]
    public void BidiEngine_KeepsUnixPathsAndSshUrlsIntactInArabicLines()
    {
        string line = "الاتصال: ssh://user@host.example/path و /home/user/مجلد";
        var bidi = BidiEngine.ResolveLayout(line);
        Assert.Equal(TextDirection.RightToLeft, bidi.BaseDirection);
        Assert.Contains(bidi.VisualRuns, r => !r.IsRightToLeft && r.LogicalSlice.Contains("ssh://user@host.example/path"));
        Assert.Contains(bidi.VisualRuns, r => !r.IsRightToLeft && r.LogicalSlice.Contains("/home/user/"));
    }

    [Fact]
    public void BidiEngine_HandlesContiguousEtRunsInPriceAndLrmRlmMarks()
    {
        string price = "السعر: $$100";
        var priceBidi = BidiEngine.ResolveLayout(price);
        Assert.Equal(TextDirection.RightToLeft, priceBidi.BaseDirection);
        Assert.Contains(priceBidi.VisualRuns, r => r.LogicalSlice.Contains("100"));

        string marked = "\u200EHello\u200F مرحبا \u061Cعالم";
        var markedBidi = BidiEngine.ResolveLayout(marked);
        Assert.Equal(marked.Length, markedBidi.VisualToLogicalMap.Length);
        Assert.Equal(marked.Length, markedBidi.LogicalToVisualMap.Length);
    }

    [Fact]
    public void BidiEngine_DetectsHebrewAndOrnateParenthesesMirroring()
    {
        string hebrew = "שלום עולם 123";
        var hebrewBidi = BidiEngine.ResolveLayout(hebrew);
        Assert.Equal(TextDirection.RightToLeft, hebrewBidi.BaseDirection);
        Assert.True(ArabicUnicode.ContainsRtlOrBidiTrigger(hebrew));

        string ornate = "﴿الآية﴾ و ‹نص›";
        var ornateBidi = BidiEngine.ResolveLayout(ornate);
        Assert.Equal(TextDirection.RightToLeft, ornateBidi.BaseDirection);
        Assert.Equal(ornate.Length, ornateBidi.VisualToLogicalMap.Length);
    }

    [Fact]
    public void ArabicShaper_SupportsAdditionalUrduAndPersianLetters()
    {
        // ٹ (U+0679), ں (U+06BA), ڻ (U+06BB), ۀ (U+06C0), ې (U+06D0)
        var shaped = ArabicShaper.Shape("ٹںڻۀې");
        Assert.Equal("ٹںڻۀې", shaped.LogicalText);
        Assert.Equal('\uFB68', shaped.ShapedText[0]); // ٹ initial
        Assert.Equal('\uFB9F', shaped.ShapedText[1]); // ں final (stops joining left)
        Assert.Equal('\uFBA2', shaped.ShapedText[2]); // ڻ initial
        Assert.Equal('\uFBA5', shaped.ShapedText[3]); // ۀ final (stops joining left)
        Assert.Equal('\uFBE4', shaped.ShapedText[4]); // ې isolated
    }

    [Fact]
    public void ArabicUnicode_RecognizesExtendedBAndPresentationForms()
    {
        Assert.True(ArabicUnicode.ContainsArabic("\uFEFB")); // Lam-Alef presentation form
        Assert.True(ArabicUnicode.ContainsArabic("\u0870")); // Arabic Extended-B
        Assert.True(ArabicUnicode.ContainsRtlOrBidiTrigger("\u200Fabc")); // RLM
        Assert.True(ArabicUnicode.ContainsRtlOrBidiTrigger("\u061Cabc")); // ALM
    }
}
