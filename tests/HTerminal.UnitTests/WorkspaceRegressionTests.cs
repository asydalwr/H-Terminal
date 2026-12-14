using System.IO;
using HTerminal.Configuration;
using HTerminal.Engine;
using Xunit;

namespace HTerminal.UnitTests;

public class WorkspaceRegressionTests
{
    [Theory]
    [InlineData("ABCD")]
    [InlineData("AB界")]
    public void WideCharacterAfterFullRowPreservesText(string prefix)
    {
        var state = new TerminalState(4, 3);
        new VtParser(state).FeedText(prefix + "界");
        Assert.Equal(prefix, state.ActiveBuffer.GetScreenLine(0).GetLogicalText());
        Assert.Equal(prefix + "界", state.ActiveBuffer.DumpAllLogicalText().TrimEnd());
    }

    [Fact]
    public void ViewportSnapshotDoesNotChangeOnOutput()
    {
        var state = new TerminalState(8, 3);
        var parser = new VtParser(state);
        parser.FeedText("مرحبا");
        var rows = state.ActiveBuffer.GetViewportSnapshot(0);
        parser.FeedText("\rHello");
        Assert.Equal("مرحبا", rows[0].GetLogicalText());
        Assert.Equal("Hello", state.ActiveBuffer.GetViewportSnapshot(0)[0].GetLogicalText());
    }

    [Fact]
    public void ShrinkKeepsHistoryAndCursor()
    {
        var state = new TerminalState(12, 4);
        var parser = new VtParser(state);
        parser.FeedText("first\r\nsecond\r\nمرحبا");
        state.Resize(4, 2);
        parser.FeedText("!");
        Assert.Equal(string.Join(Environment.NewLine, "first", "second", "مرحبا!"),
            state.ActiveBuffer.DumpAllLogicalText().TrimEnd());
    }

    [Fact]
    public void WindowsDoNotOverwriteEachOther()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var svc = new SessionRestoreService(dir.FullName);
            svc.SaveWindow(new() { Tabs = [new() { Title = "A" }] });
            new SessionRestoreService(dir.FullName).SaveWindow(new() { Tabs = [new() { Title = "B" }] });
            var saved = svc.Load()!;
            Assert.Equal("B", saved.Tabs.Single().Title);
            Assert.Equal("A", saved.AdditionalWindows.Single().Tabs.Single().Title);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void LinksOutsideHistoryAreCollected()
    {
        var state = new TerminalState(5, 2, 2);
        for (int i = 0; i < 1100; i++)
        {
            state.OscDispatch($"8;;https://example.org/{i}");
            state.Print("x");
        }
        Assert.Null(state.GetHyperlinkUrl(1));
        Assert.NotNull(state.GetHyperlinkUrl(1100));
    }
}
