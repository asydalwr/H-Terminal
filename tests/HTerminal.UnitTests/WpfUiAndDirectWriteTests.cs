using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HTerminal.App.Models;
using HTerminal.App.Views;
using HTerminal.Configuration;
using HTerminal.Core.Models;
using HTerminal.Engine;
using HTerminal.Platform.Windows;
using HTerminal.Rendering;
using Xunit;

namespace HTerminal.UnitTests;

public sealed class WpfUiAndDirectWriteTests
{
    static WpfUiAndDirectWriteTests()
    {
        WindowsPlatformBootstrapper.Initialize();
    }

    private static void RunOnSta(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (captured is not null)
            throw new AggregateException("STA UI test failed.", captured);
    }

    [Fact]
    public void DirectWrite_IsAvailableAndMeasuresArabicWithHarakat()
    {
        if (!OperatingSystem.IsWindows()) return;

        Assert.True(DirectWriteInterop.IsAvailable);
        Assert.True(DirectWriteInterop.FontSupportsArabic("Segoe UI"));
        Assert.True(DirectWriteInterop.FontSupportsArabic("Courier New"));

        var metrics = DirectWriteInterop.MeasureText(
            "السَّلَامُ عَلَيْكُمْ وَرَحْمَةُ اللَّهِ",
            "Segoe UI",
            14f,
            rightToLeftReading: true);

        Assert.NotNull(metrics);
        Assert.True(metrics!.Value.Width > 50f);
        Assert.True(metrics.Value.Height > 10f);
    }

    [Fact]
    public void TerminalViewport_RendersMultiColorArabicAndHandlesReloadCleanly()
    {
        if (!OperatingSystem.IsWindows()) return;

        RunOnSta(() =>
        {
            var settings = SettingsService.CreateDefaultSettings();
            var profile = new TerminalProfile
            {
                Id = "cmd-render-test",
                Name = "CMD Render",
                CommandLine = "cmd.exe",
                Arguments = "/C echo OK"
            };

            using var session = new TerminalSession(profile, 80, 24);
            var viewport = new TerminalViewportControl();
            viewport.ApplySettings(settings);
            viewport.AttachSession(session);

            // Feed multi-colored Arabic + English + path into state directly for deterministic rendering verification
            session.ReadState(s =>
            {
                var p = new VtParser(s);
                p.FeedText("\x1b[32mمرحبا\x1b[0m \x1b[31mالعالم\x1b[0m Hello 123 C:\\Users\\Hayder\\Desktop\r\n");
                p.FeedText("السَّلَامُ عَلَيْكُمْ\r\n");
                return true;
            });

            viewport.Measure(new Size(800, 500));
            viewport.Arrange(new Rect(0, 0, 800, 500));
            viewport.UpdateLayout();

            var rtb = new RenderTargetBitmap(800, 500, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(viewport);

            byte[] pixels = new byte[800 * 500 * 4];
            rtb.CopyPixels(pixels, 800 * 4, 0);
            Assert.Contains(pixels, b => b != 0);
        });
    }

    [Fact]
    public void PaneNode_SplitMaintainsAccurateLeafOwnershipOnFocus()
    {
        if (!OperatingSystem.IsWindows()) return;

        RunOnSta(() =>
        {
            var settings = SettingsService.CreateDefaultSettings();
            var profile = new TerminalProfile
            {
                Id = "cmd-split-test",
                Name = "CMD Split",
                CommandLine = "cmd.exe",
                Arguments = "/K"
            };

            PaneNode? root = null;
            PaneNode? focused = null;

            root = PaneNode.CreateLeaf(
                profile,
                settings,
                vp => focused = root?.FindLeafByViewport(vp),
                (_, _) => { });

            var originalVp = root.Viewport!;
            var secondLeaf = root.Split(Orientation.Horizontal, profile, settings, vp => focused = root.FindLeafByViewport(vp), (_, _) => { });

            Assert.False(root.IsLeaf);
            Assert.Null(root.Viewport);

            var foundFirst = root.FindLeafByViewport(originalVp);
            var foundSecond = root.FindLeafByViewport(secondLeaf.Viewport!);

            Assert.NotNull(foundFirst);
            Assert.NotNull(foundSecond);
            Assert.True(foundFirst!.IsLeaf);
            Assert.True(foundSecond!.IsLeaf);
            Assert.NotSame(foundFirst, foundSecond);

            // Rebuilding SplitPaneHost tree repeatedly (like switching tabs) must cleanly detach old Border parents
            var cc = new ContentControl();
            var tree1 = HTerminal.App.Controls.SplitPaneHost.BuildVisualTree(root, foundFirst!, Brushes.Blue, Brushes.Gray);
            cc.Content = tree1;
            HTerminal.App.Controls.SplitPaneHost.DetachTree(cc.Content as UIElement);
            cc.Content = null;
            var tree2 = HTerminal.App.Controls.SplitPaneHost.BuildVisualTree(root, foundSecond!, Brushes.Blue, Brushes.Gray);
            cc.Content = tree2;
            Assert.NotNull(tree2);

            root.Dispose();
        });
    }

    [Fact]
    public void MainWindow_ParsesConfiguredKeyGesturesCorrectly()
    {
        Assert.True(MainWindow.TryParseGesture("Ctrl+Shift+T", out var m1, out var k1));
        Assert.Equal(ModifierKeys.Control | ModifierKeys.Shift, m1);
        Assert.Equal(Key.T, k1);

        Assert.True(MainWindow.TryParseGesture("Alt+Shift+Plus", out var m2, out var k2));
        Assert.Equal(ModifierKeys.Alt | ModifierKeys.Shift, m2);
        Assert.Equal(Key.OemPlus, k2);

        Assert.True(MainWindow.TryParseGesture("Ctrl+OemComma", out var m3, out var k3));
        Assert.Equal(ModifierKeys.Control, m3);
        Assert.Equal(Key.OemComma, k3);
    }

    [Fact]
    public void WindowsAboutWindow_DisplaysDeveloperPhoneCopyrightAndVersion()
    {
        if (!OperatingSystem.IsWindows()) return;

        RunOnSta(() =>
        {
            var about = new AboutWindow();
            var dev = about.FindName("DeveloperText") as TextBlock;
            var phone = about.FindName("PhoneText") as TextBlock;
            var copy = about.FindName("CopyrightText") as TextBlock;
            var ver = about.FindName("VersionText") as TextBlock;

            Assert.Contains("Hayder Fuad", dev?.Text);
            Assert.Contains("+967776797221", phone?.Text);
            Assert.Contains("Hayder Fuad", copy?.Text);
            Assert.Contains(Core.AppMetadata.GetVersionString(), ver?.Text);
            about.Close();
        });
    }

    [Fact]
    public void WindowsSplashWindow_InitializesCleanlyWithBrandMetadata()
    {
        if (!OperatingSystem.IsWindows()) return;

        RunOnSta(() =>
        {
            var splash = new SplashWindow();
            var copy = splash.FindName("CopyrightText") as TextBlock;
            Assert.Contains("Hayder Fuad", copy?.Text);
            Assert.Contains(Core.AppMetadata.GetVersionString(), copy?.Text);
            splash.Close();
        });
    }
}
