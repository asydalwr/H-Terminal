using HTerminal.Core.Models;
using HTerminal.Engine;
using HTerminal.Platform.Windows;
using Xunit;

namespace HTerminal.IntegrationTests;

public sealed class ConPtyIntegrationTests
{
    static ConPtyIntegrationTests()
    {
        WindowsPlatformBootstrapper.Initialize();
    }

    private static async Task<string> WaitForOutputContainsAsync(TerminalSession session, string needle, int timeoutMs = 8000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            string text = session.ReadState(s => s.ActiveBuffer.DumpAllLogicalText());
            if (text.Contains(needle, StringComparison.Ordinal))
                return text;
            await Task.Delay(80);
        }
        return session.ReadState(s => s.ActiveBuffer.DumpAllLogicalText());
    }

    [Fact]
    public void RuntimeOsDetection_AndDwmFallback_WorkSafely()
    {
        var report = WindowsVersionCompatibility.Current;
        Assert.NotNull(report.FriendlyReleaseName);
        Assert.NotNull(report.Architecture);
        Assert.True(report.BuildNumber > 0);
        Assert.False(DwmBackdropHelper.ApplyWindowStyle(IntPtr.Zero, true, BackdropMaterial.Mica));
    }

    [Fact]
    public void ShellDiscovery_FindsWindowsShellsWithoutCrashing()
    {
        if (!OperatingSystem.IsWindows()) return;

        var discovered = ShellDiscovery.DiscoverInstalledShells();
        Assert.NotEmpty(discovered);
        Assert.Contains(discovered, p => p.Id == "cmd");
        Assert.Contains(discovered, p => p.Id is "windows-powershell" or "pwsh-7");
    }

    [Fact]
    public async Task ConPty_RunsRealCmdAndEchoesArabicText()
    {
        if (!OperatingSystem.IsWindows()) return;

        var profile = new TerminalProfile
        {
            Id = "cmd-test",
            Name = "CMD Test",
            CommandLine = "cmd.exe",
            Arguments = "/C chcp 65001 >nul && echo H-TERMINAL-OK مرحبا"
        };

        using var session = new TerminalSession(profile, 100, 25);
        string output = await WaitForOutputContainsAsync(session, "H-TERMINAL-OK");
        Assert.Contains("H-TERMINAL-OK", output);
        Assert.Contains("مرحبا", output);
    }

    [Fact]
    public async Task ConPty_RunsPowerShell51_InteractiveResizeEnvAndExit()
    {
        if (!OperatingSystem.IsWindows()) return;

        string tempDir = Path.GetTempPath().TrimEnd('\\');
        var profile = new TerminalProfile
        {
            Id = "ps51-test",
            Name = "PS 5.1",
            CommandLine = "powershell.exe",
            Arguments = "-NoLogo -NoProfile",
            WorkingDirectory = tempDir,
            EnvironmentVariables = new Dictionary<string, string> { ["HTERM_VAR"] = "ARABIC_OK" }
        };

        using var session = new TerminalSession(profile, 90, 24);
        await session.SendTextAsync("[Console]::OutputEncoding=[Text.Encoding]::UTF8; Write-Output \"PS51:$($env:HTERM_VAR):مرحبا\"\r");
        string output = await WaitForOutputContainsAsync(session, "PS51:ARABIC_OK:مرحبا");
        Assert.Contains("PS51:ARABIC_OK:مرحبا", output);

        session.Resize(72, 20);
        await Task.Delay(250);
        await session.SendTextAsync("Write-Output \"W=$($Host.UI.RawUI.WindowSize.Width)\"\r");
        string resizedOutput = await WaitForOutputContainsAsync(session, "W=72");
        Assert.Contains("W=72", resizedOutput);

        await session.SendTextAsync("exit\r");
        await Task.Delay(500);
    }

    [Fact]
    public async Task ConPty_RunsPowerShell7_WhenInstalled()
    {
        if (!OperatingSystem.IsWindows()) return;
        var pwsh = ShellDiscovery.DiscoverInstalledShells().FirstOrDefault(p => p.Id == "pwsh-7");
        if (pwsh is null) return;

        var profile = new TerminalProfile
        {
            Id = "pwsh7-test",
            Name = "PS 7",
            CommandLine = pwsh.CommandLine,
            Arguments = "-NoLogo -NoProfile -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; Write-Output 'PWSH7-مرحبا بالعالم'\""
        };

        using var session = new TerminalSession(profile, 100, 25);
        string output = await WaitForOutputContainsAsync(session, "PWSH7-مرحبا بالعالم");
        Assert.Contains("PWSH7-مرحبا بالعالم", output);
    }

    [Fact]
    public async Task ConPty_RunsGitBash_WhenInstalled()
    {
        if (!OperatingSystem.IsWindows()) return;
        var gitBash = ShellDiscovery.DiscoverInstalledShells().FirstOrDefault(p => p.Id == "git-bash");
        if (gitBash is null) return;

        var profile = new TerminalProfile
        {
            Id = "gitbash-test",
            Name = "Git Bash",
            CommandLine = gitBash.CommandLine,
            Arguments = "-lc \"echo GITBASH-OK\""
        };

        using var session = new TerminalSession(profile, 100, 25);
        string output = await WaitForOutputContainsAsync(session, "GITBASH-OK", timeoutMs: 10000);
        Assert.Contains("GITBASH-OK", output);
    }

    [Fact]
    public async Task ConPty_CtrlC_AndConcurrentSessions_AndTerminateWorkCleanly()
    {
        if (!OperatingSystem.IsWindows()) return;

        var profile = new TerminalProfile
        {
            Id = "concurrent-cmd",
            Name = "Concurrent",
            CommandLine = "cmd.exe",
            Arguments = "/Q"
        };

        using var s1 = new TerminalSession(profile, 80, 24);
        using var s2 = new TerminalSession(profile, 80, 24);
        using var s3 = new TerminalSession(profile, 80, 24);

        await Task.WhenAll(
            s1.SendTextAsync("echo CONCURRENT_1\r"),
            s2.SendTextAsync("echo CONCURRENT_2\r"),
            s3.SendTextAsync("echo CONCURRENT_3\r"));

        Assert.Contains("CONCURRENT_1", await WaitForOutputContainsAsync(s1, "CONCURRENT_1"));
        Assert.Contains("CONCURRENT_2", await WaitForOutputContainsAsync(s2, "CONCURRENT_2"));
        Assert.Contains("CONCURRENT_3", await WaitForOutputContainsAsync(s3, "CONCURRENT_3"));

        await s1.SendCtrlCAsync();
        s1.TerminateStuckProcess();
        await Task.Delay(300);
        Assert.True(s1.HasExited);
    }
}
