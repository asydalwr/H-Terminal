using System.IO;
using System.Text;
using HTerminal.Configuration;
using HTerminal.Core.Models;
using HTerminal.Engine;
using HTerminal.Services;
using Xunit;

namespace HTerminal.UnitTests;

public sealed class InputEncoderAndSecurityTests
{
    [Fact]
    public void InputEncoder_PreservesLogicalArabicCommandsWithoutReversing()
    {
        string cmd = "Write-Output \"مرحبا بالعالم\"";
        byte[] encoded = InputEncoder.EncodeText(cmd);
        Assert.Equal(cmd, Encoding.UTF8.GetString(encoded));
    }

    [Fact]
    public void InputEncoder_EncodesCtrlBreakModifiersAndMouseSgr()
    {
        Assert.Equal([0x03], InputEncoder.EncodeSpecialKey(TerminalKey.Break, TerminalModifiers.Control, false));
        Assert.Equal("\x1b[1;5D", Encoding.ASCII.GetString(InputEncoder.EncodeSpecialKey(TerminalKey.Left, TerminalModifiers.Control, false)));
        Assert.Equal("\x1b[<0;12;5M", Encoding.ASCII.GetString(InputEncoder.EncodeMouseSgr(0, 12, 5, true)));
    }

    [Fact]
    public void InputEncoder_WrapsBracketedPasteWhenEnabled()
    {
        byte[] bytes = InputEncoder.EncodePaste("echo hi\necho bye", bracketedPasteEnabled: true);
        string text = Encoding.UTF8.GetString(bytes);
        Assert.StartsWith("\x1b[200~", text);
        Assert.EndsWith("\x1b[201~", text);
    }

    [Fact]
    public void SecurityGuard_FlagsMultiLinePasteAndCommandInjection()
    {
        var settings = SettingsService.CreateDefaultSettings();
        var assessment = SecurityGuard.EvaluatePaste("rm -rf /\necho done", settings);
        Assert.True(assessment.RequiresConfirmation);

        Assert.False(SecurityGuard.IsValidExecutablePath("powershell.exe & calc.exe"));
        Assert.True(SecurityGuard.IsValidExecutablePath(@"C:\Program Files\PowerShell\7\pwsh.exe"));
        Assert.False(SecurityGuard.IsSafeBackgroundImagePath(@"C:\Windows\System32\cmd.exe"));
    }

    [Fact]
    public void ExportService_SanitizesCssColorsInHtmlExport()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"hterminal-export-{Guid.NewGuid():N}.html");
        try
        {
            ExportService.ExportAsHtml(
                "مرحبا <script>alert(1)</script>",
                "Test",
                "red;}</style><script>alert(1)</script>",
                "invalid-color",
                tempFile);

            string html = File.ReadAllText(tempFile);
            Assert.Contains("#12141A", html);
            Assert.Contains("#E8ECF2", html);
            Assert.DoesNotContain("<script>alert(1)</script>", html);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void UrlDetector_FindsSafeHttpLinksOnly()
    {
        var urls = UrlDetector.FindUrls("Visit https://learn.microsoft.com/en-us/windows/terminal/ and ignore javascript:alert(1)");
        Assert.Single(urls);
        Assert.Equal("https://learn.microsoft.com/en-us/windows/terminal/", urls[0].Url);
    }

    [Fact]
    public void HistoryService_NeverStoresSecretsAndCanClear()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "hterminal-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var svc = new HistoryService(tempDir);
            svc.RecordCommand("git status", "pwsh");
            svc.RecordCommand("git status", "pwsh");
            svc.RecordCommand("git log --oneline", "pwsh");
            svc.RecordCommand("login --password=secret", "pwsh");
            svc.RecordCommand("curl -H \"Authorization: Bearer abc123\"", "pwsh");

            var suggestions = svc.GetSuggestions("git ");
            Assert.Equal("git status", suggestions[0]);
            Assert.Empty(svc.GetSuggestions("login"));
            Assert.Empty(svc.GetSuggestions("curl"));

            svc.Clear();
            Assert.Empty(svc.GetRecent());
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void SettingsAndSessionRestore_RoundtripSplitPanesAndCloneSafely()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "hterminal-cfg-" + Guid.NewGuid().ToString("N"));
        try
        {
            var settingsSvc = new SettingsService(tempDir);
            var original = SettingsService.CreateDefaultSettings();
            var clone = SettingsService.Clone(original);
            clone.FontSize = 20;
            Assert.NotEqual(original.FontSize, clone.FontSize);

            settingsSvc.Save(clone);
            var loaded = settingsSvc.Load();
            Assert.Equal(20, loaded.FontSize);
            Assert.Contains(loaded.KeyBindings, k => k.Action == "NextTab");

            var restoreSvc = new SessionRestoreService(tempDir);
            restoreSvc.Save(new SavedSessionSnapshot
            {
                ActiveTabIndex = 0,
                Tabs =
                [
                    new SavedTabState
                    {
                        Title = "Workspace",
                        RootPane = new SavedPaneState
                        {
                            IsLeaf = false,
                            SplitOrientation = "Horizontal",
                            SplitRatio = 0.6,
                            FirstChild = new SavedPaneState { IsLeaf = true, ProfileId = "pwsh-7", WorkingDirectory = @"C:\Users" },
                            SecondChild = new SavedPaneState { IsLeaf = true, ProfileId = "cmd", WorkingDirectory = @"C:\Windows" }
                        }
                    }
                ]
            });

            var snap = restoreSvc.Load();
            Assert.NotNull(snap);
            Assert.False(snap!.Tabs[0].RootPane!.IsLeaf);
            Assert.Equal(0.6, snap.Tabs[0].RootPane!.SplitRatio);
            Assert.Equal(@"C:\Users", snap.Tabs[0].RootPane!.FirstChild!.WorkingDirectory);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
