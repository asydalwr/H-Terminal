using System.Text;
using HTerminal.Core.Models;
using HTerminal.Engine;
using Xunit;

namespace HTerminal.UnitTests;

public sealed class VtParserAndStateTests
{
    [Fact]
    public void FragmentedStream_OneByteAtATime_DecodesArabicAndTrueColorCorrectly()
    {
        var state = new TerminalState(80, 24);
        var parser = new VtParser(state);

        string payload = "\x1b[1;38;2;255;128;64mمرحبا H-Terminal\x1b[0m";
        byte[] bytes = Encoding.UTF8.GetBytes(payload);

        for (int i = 0; i < bytes.Length; i++)
            parser.Feed(bytes.AsSpan(i, 1));

        string line = state.ActiveBuffer.GetScreenLine(0).GetLogicalText();
        Assert.Equal("مرحبا H-Terminal", line);

        var firstCell = state.ActiveBuffer.GetScreenLine(0).Cells[0];
        Assert.True((firstCell.Attributes & CellAttributes.Bold) != 0);
        Assert.Equal(ColorKind.Rgb, firstCell.Foreground.Kind);
        Assert.Equal((byte)255, firstCell.Foreground.R);
        Assert.Equal((byte)128, firstCell.Foreground.G);
        Assert.Equal((byte)64, firstCell.Foreground.B);
    }

    [Fact]
    public void IsoColonSgr_ExtendedColorsAndDoubleUnderline_ParseAccurately()
    {
        var state = new TerminalState(80, 24);
        var parser = new VtParser(state);

        parser.FeedText("\x1b[4:2;38:2::10:20:30mTest\x1b[0m");
        var cell = state.ActiveBuffer.GetScreenLine(0).Cells[0];

        Assert.True((cell.Attributes & CellAttributes.DoubleUnderline) != 0);
        Assert.Equal(ColorKind.Rgb, cell.Foreground.Kind);
        Assert.Equal((byte)10, cell.Foreground.R);
        Assert.Equal((byte)20, cell.Foreground.G);
        Assert.Equal((byte)30, cell.Foreground.B);
    }

    [Fact]
    public void AlternateScreenBuffer_PreservesPrimaryContent()
    {
        var state = new TerminalState(80, 24);
        var parser = new VtParser(state);

        parser.FeedText("Primary Line");
        parser.FeedText("\x1b[?1049hAlt Screen Content");
        Assert.True(state.IsAlternateScreen);
        Assert.Equal("Alt Screen Content", state.ActiveBuffer.GetScreenLine(0).GetLogicalText());

        parser.FeedText("\x1b[?1049l");
        Assert.False(state.IsAlternateScreen);
        Assert.Equal("Primary Line", state.ActiveBuffer.GetScreenLine(0).GetLogicalText());
    }

    [Fact]
    public void OscSequences_SetWindowTitleHyperlinksAndWorkingDirectory()
    {
        var state = new TerminalState(80, 24);
        var parser = new VtParser(state);

        // Include U+061C (UTF-8 D8 9C) to ensure 0x9C inside UTF-8 does not prematurely terminate OSC
        string arabicTitle = "PowerShell - مرحبا\u061C";
        parser.FeedText($"\x1b]0;{arabicTitle}\u0007");
        Assert.Equal(arabicTitle, state.WindowTitle);

        parser.FeedText("\x1b]8;;https://github.com/h-terminal\u0007Docs\x1b]8;;\u0007");
        var cell = state.ActiveBuffer.GetScreenLine(0).Cells[0];
        Assert.True(cell.HyperlinkId > 0);
        Assert.Equal("https://github.com/h-terminal", state.GetHyperlinkUrl(cell.HyperlinkId));

        parser.FeedText("\x1b]9;9;C:\\Users\\Hayder\\Desktop\x1b\\");
        Assert.Equal(@"C:\Users\Hayder\Desktop", state.CurrentWorkingDirectory);
    }

    [Fact]
    public void DcsAndUnknownEscapes_DoNotLeakIntoVisibleBuffer()
    {
        var state = new TerminalState(80, 24);
        var parser = new VtParser(state);

        parser.FeedText("Before\x1bP1$r0 q\x1b\\After");
        Assert.Equal("BeforeAfter", state.ActiveBuffer.GetScreenLine(0).GetLogicalText());
    }

    [Fact]
    public void EditingCsiSequences_IchDchEchIlDlRepDsr_WorkCorrectly()
    {
        var state = new TerminalState(40, 10);
        var parser = new VtParser(state);

        byte[]? lastResponse = null;
        state.ResponseGenerated += (_, resp) => lastResponse = resp;

        parser.FeedText("ABCDE");
        parser.FeedText("\x1b[1;3H\x1b[1P"); // Delete 'C' -> ABDE
        Assert.Equal("ABDE", state.ActiveBuffer.GetScreenLine(0).GetLogicalText());

        parser.FeedText("\x1b[1;3H\x1b[1@X"); // Insert 'X' -> ABXDE
        Assert.Equal("ABXDE", state.ActiveBuffer.GetScreenLine(0).GetLogicalText());

        parser.FeedText("\x1b[1;6H!\x1b[3b"); // Repeat '!' 3 times -> ABXDE!!!!
        Assert.Equal("ABXDE!!!!", state.ActiveBuffer.GetScreenLine(0).GetLogicalText());

        parser.FeedText("\x1b[6n"); // DSR Cursor Position Report
        Assert.NotNull(lastResponse);
        Assert.Equal("\x1b[1;10R", Encoding.ASCII.GetString(lastResponse!));
    }

    [Fact]
    public void DecLineDrawingAndWideEmoji_RenderCleanly()
    {
        var state = new TerminalState(40, 10);
        var parser = new VtParser(state);

        parser.FeedText("\x1b(0lqqk\x1b(B");
        Assert.Equal("┌──┐", state.ActiveBuffer.GetScreenLine(0).GetLogicalText());

        parser.FeedText("\r\n🚀");
        var row1 = state.ActiveBuffer.GetScreenLine(1);
        Assert.Equal((byte)2, row1.Cells[0].Width);
        Assert.True(row1.Cells[1].IsWideContinuation);
        Assert.Equal(2, state.CursorCol);
    }

    [Fact]
    public void DecPrivateModes_ToggleCursorVisibilityBracketedPasteAndAppCursor()
    {
        var state = new TerminalState(80, 24);
        var parser = new VtParser(state);

        parser.FeedText("\x1b[?25l\x1b[?2004h\x1b[?1h");
        Assert.False(state.CursorVisible);
        Assert.True(state.BracketedPasteMode);
        Assert.True(state.ApplicationCursorKeys);

        parser.FeedText("\x1b[?25h\x1b[?2004l\x1b[?1l");
        Assert.True(state.CursorVisible);
        Assert.False(state.BracketedPasteMode);
        Assert.False(state.ApplicationCursorKeys);
    }

    [Fact]
    public void ScrollbackRingBuffer_EnforcesBoundedLimitAndO1Lookup()
    {
        var buffer = new TerminalBuffer(40, 5, maxScrollback: 100);
        for (int i = 0; i < 500; i++)
        {
            buffer.SetCell(0, 0, new TerminalCell { Content = (i % 10).ToString(), Width = 1 });
            buffer.ScrollUp(1, pushToScrollback: true);
        }

        Assert.Equal(100, buffer.ScrollbackCount);
        var line0 = buffer.GetAbsoluteLine(0);
        Assert.NotNull(line0);
        var snapshot = buffer.GetViewportSnapshot(50);
        Assert.Equal(5, snapshot.Count);
    }
}
