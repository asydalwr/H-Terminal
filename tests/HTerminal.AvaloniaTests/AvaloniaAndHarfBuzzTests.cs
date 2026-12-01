// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using HTerminal.Arabic;
using HTerminal.Configuration;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;
using HTerminal.Linux.App;
using HTerminal.Linux.App.Models;
using HTerminal.Linux.App.Rendering;
using HTerminal.Linux.App.Views;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(HTerminal.AvaloniaTests.TestAppBuilder))]

namespace HTerminal.AvaloniaTests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

internal sealed class FakeHeadlessPtyProcess : ITerminalPtyProcess
{
    private readonly MemoryStream _in = new();
    private readonly BlockingReadStream _out = new();
    private int _disposed;

    public Stream InputStream => _in;
    public Stream OutputStream => _out;
    public int ProcessId => 9999;
    public bool IsPtyMode => true;
    public bool HasExited { get; private set; }
    public int? ExitCode { get; private set; }
#pragma warning disable CS0067
    public event EventHandler<int>? Exited;
#pragma warning restore CS0067

    public FakeHeadlessPtyProcess()
    {
        _out.PushText("H-Terminal Headless Ready — مرحبا بكم في H-Terminal\r\n");
    }

    public void Resize(short columns, short rows) { }
    public void SendSignal(PtySignal signal) { }
    public void Terminate()
    {
        HasExited = true;
        ExitCode = 0;
        _out.CloseStream();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
            Terminate();
    }

    private sealed class BlockingReadStream : Stream
    {
        private readonly Queue<byte> _queue = new();
        private readonly object _lock = new();
        private readonly AutoResetEvent _dataReady = new(false);
        private bool _closed;

        public void PushText(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            lock (_lock)
            {
                foreach (byte b in bytes) _queue.Enqueue(b);
            }
            _dataReady.Set();
        }

        public void CloseStream()
        {
            lock (_lock) { _closed = true; }
            _dataReady.Set();
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 0;
        public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            while (true)
            {
                lock (_lock)
                {
                    if (_queue.Count > 0)
                    {
                        int n = Math.Min(count, _queue.Count);
                        for (int i = 0; i < n; i++)
                            buffer[offset + i] = _queue.Dequeue();
                        return n;
                    }
                    if (_closed) return 0;
                }
                _dataReady.WaitOne(100);
            }
        }
    }
}

public sealed class HarfBuzzAndAvaloniaTests
{
    [Theory]
    [InlineData("مرحبا بكم في H-Terminal")]
    [InlineData("النظام يدعم العربية مع English النص المختلط")]
    [InlineData("اَلْعَرَبِيَّةُ الفُصْحَى بِالتَّشْكِيلِ")]
    [InlineData("git status && ls -la في مجلد المشروع")]
    [InlineData("تم بنجاح ✓ 🚀")]
    [InlineData("12345 مع نص عربي 67890")]
    [InlineData("https://example.com تجربة رابط مع نص عربي")]
    public void HarfBuzzRenderer_ShapesAllArabicMixedAndEmojiStrings(string input)
    {
        using var renderer = new HarfBuzzArabicRenderer();
        var shaped = renderer.ShapeRawTextForTest(input);

        Assert.NotNull(shaped);
        Assert.Equal(input, shaped.LogicalText);
        Assert.NotEmpty(shaped.DrawBatches);
        Assert.True(shaped.TotalWidth > 0f);

        // Logical selection must extract original substring cleanly without corruption
        string extracted = VisualLineLayout.ExtractLogicalRangeClusterAligned(shaped.LogicalText, 0, shaped.LogicalText.Length - 1);
        Assert.Equal(input, extracted);
    }

    [AvaloniaFact]
    public void AboutWindow_DisplaysHayderFuadCopyrightAndActualVersion()
    {
        var about = new AboutWindow();
        about.Show();

        var versionBlock = about.FindControl<TextBlock>("VersionText");
        var devBlock = about.FindControl<TextBlock>("DeveloperText");
        var phoneBlock = about.FindControl<TextBlock>("PhoneText");
        var copyrightBlock = about.FindControl<TextBlock>("CopyrightText");

        Assert.Contains(AppMetadata.GetVersionString(), versionBlock?.Text);
        Assert.Contains("Hayder Fuad", devBlock?.Text);
        Assert.Contains("+967776797221", phoneBlock?.Text);
        Assert.Contains("Hayder Fuad", copyrightBlock?.Text);

        about.Close();
    }

    [AvaloniaFact]
    public void LinuxSplashWindow_RendersBrandLogoAndCopyrightCleanly()
    {
        var splash = new SplashWindow();
        splash.Show();
        var copy = splash.FindControl<TextBlock>("CopyrightText");
        Assert.Contains("Hayder Fuad", copy?.Text);
        Assert.Contains(AppMetadata.GetVersionString(), copy?.Text);
        splash.Close();
    }

    [AvaloniaFact]
    public void MainWindow_SupportsTabsSplitPanesThemesAndShutdownCleanly()
    {
        var win = new MainWindow(_ => new FakeHeadlessPtyProcess());
        win.Show();

        Assert.Single(win.Tabs);
        var defaultProfile = new TerminalProfile { Id = "test", Name = "Test Shell", CommandLine = "sh" };
        var tab2 = win.OpenNewTab(defaultProfile, "تبويب اختبار");
        Assert.Equal(2, win.Tabs.Count);
        Assert.Equal("تبويب اختبار", tab2.Title);

        win.SplitActivePane(PaneSplitDirection.Horizontal, defaultProfile);
        Assert.Equal(2, tab2.RootPane.GetLeaves().Count());

        win.CloseFocusedPane();
        Assert.Single(tab2.RootPane.GetLeaves());

        foreach (var theme in ThemeCatalog.BuiltInThemes)
        {
            win.CurrentSettings.ActiveThemeId = theme.Id;
            win.ApplyThemeAndAppearance();
        }

        win.Close();
    }
}
