// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;
using HTerminal.Engine;
using HTerminal.Platform.Linux;
using Xunit;

namespace HTerminal.LinuxPlatformTests;

public sealed class LinuxOnlyFactAttribute : FactAttribute
{
    public LinuxOnlyFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
            Skip = "Requires native Linux kernel (POSIX openpty/fork); executed in Linux CI runner.";
    }
}

public sealed class LinuxDistroAndShellTests
{
    [Theory]
    [InlineData("ubuntu", "24.04", "Ubuntu 24.04.1 LTS", "Debian/Ubuntu", "deb")]
    [InlineData("debian", "12", "Debian GNU/Linux 12 (bookworm)", "Debian", "deb")]
    [InlineData("linuxmint", "22", "Linux Mint 22", "Debian/Ubuntu", "deb")]
    [InlineData("fedora", "41", "Fedora Linux 41 (Workstation Edition)", "Red Hat / Fedora", "rpm")]
    [InlineData("rhel", "9.4", "Red Hat Enterprise Linux 9.4 (Plow)", "Red Hat Enterprise", "rpm")]
    [InlineData("rocky", "9.4", "Rocky Linux 9.4 (Blue Onyx)", "Red Hat Enterprise", "rpm")]
    [InlineData("almalinux", "9.4", "AlmaLinux 9.4 (Seafoam Ocelot)", "Red Hat Enterprise", "rpm")]
    [InlineData("arch", "", "Arch Linux", "Arch Linux", "pkg.tar.zst")]
    [InlineData("manjaro", "24.0", "Manjaro Linux", "Arch Linux", "pkg.tar.zst")]
    [InlineData("opensuse-leap", "15.6", "openSUSE Leap 15.6", "SUSE", "rpm")]
    [InlineData("opensuse-tumbleweed", "20241101", "openSUSE Tumbleweed", "SUSE", "rpm")]
    [InlineData("pop", "22.04", "Pop!_OS 22.04 LTS", "Debian/Ubuntu", "deb")]
    [InlineData("zorin", "17", "Zorin OS 17.2", "Debian/Ubuntu", "deb")]
    [InlineData("elementary", "7.1", "elementary OS 7.1 Horus", "Debian/Ubuntu", "deb")]
    [InlineData("kali", "2024.3", "Kali GNU/Linux Rolling", "Debian", "deb")]
    public void ParseOsRelease_RecognizesAll15TargetedDistributions(
        string id,
        string versionId,
        string prettyName,
        string expectedFamily,
        string expectedPkg)
    {
        string content = $"""
            NAME="{prettyName.Split(' ')[0]}"
            VERSION_ID="{versionId}"
            ID={id}
            PRETTY_NAME="{prettyName}"
            """;

        LinuxDistroInfo info = LinuxEnvironmentDetector.ParseOsRelease(content);
        Assert.Equal(id, info.Id);
        Assert.Equal(versionId, info.VersionId);
        Assert.Equal(prettyName, info.PrettyName);
        Assert.Equal(expectedFamily, info.DistroFamily);
        Assert.Equal(expectedPkg, info.PackageFormat);
        Assert.True(info.IsOfficiallyTargeted);
    }

    [Fact]
    public void ParseOsRelease_DerivativeDistroFallsBackCleanlyViaIdLike()
    {
        string content = """
            ID=endeavouros
            ID_LIKE="arch"
            PRETTY_NAME="EndeavourOS"
            """;
        var info = LinuxEnvironmentDetector.ParseOsRelease(content);
        Assert.Equal("Arch Derivative", info.DistroFamily);
        Assert.Equal("pkg.tar.zst", info.PackageFormat);
        Assert.False(info.IsOfficiallyTargeted);
    }

    [Fact]
    public void ShellDiscovery_DeduplicatesUsrmergeAndRespectsEnvShell()
    {
        const string etcShells = """
            # /etc/shells: valid login shells
            /bin/sh
            /bin/bash
            /usr/bin/bash
            /usr/bin/zsh
            /usr/bin/fish
            /usr/bin/dash
            """;

        var existing = new HashSet<string>(StringComparer.Ordinal)
        {
            "/bin/sh",
            "/bin/bash",
            "/usr/bin/bash",
            "/usr/bin/zsh",
            "/usr/bin/fish"
        };

        var profiles = LinuxShellDiscovery.DiscoverFromContent(etcShells, "/usr/bin/zsh", path => existing.Contains(path));

        Assert.Equal(4, profiles.Count); // sh, bash (once), zsh, fish
        Assert.Single(profiles, p => p.Id == "bash");
        Assert.Single(profiles, p => p.IsDefault);
        Assert.Equal("zsh", profiles.First(p => p.IsDefault).Id);
    }

    [Fact]
    public void DesktopAndDisplayServerDetection_HandlesMajorDesktops()
    {
        Assert.Equal("GNOME", LinuxEnvironmentDetector.DetectDesktopEnvironment("ubuntu:GNOME", "ubuntu", null));
        Assert.Equal("KDE Plasma", LinuxEnvironmentDetector.DetectDesktopEnvironment("KDE", "plasma", null));
        Assert.Equal("XFCE", LinuxEnvironmentDetector.DetectDesktopEnvironment("XFCE", "xfce", null));
        Assert.Equal("Cinnamon (Linux Mint)", LinuxEnvironmentDetector.DetectDesktopEnvironment("X-Cinnamon", null, null));
        Assert.Equal("Pantheon (elementary OS)", LinuxEnvironmentDetector.DetectDesktopEnvironment("Pantheon", null, null));

        Assert.Equal("Wayland (XWayland available)", LinuxEnvironmentDetector.DetectDisplayServer("wayland", "wayland-0", ":0"));
        Assert.Equal("Wayland", LinuxEnvironmentDetector.DetectDisplayServer("wayland", "wayland-0", null));
        Assert.Equal("X11", LinuxEnvironmentDetector.DetectDisplayServer("x11", null, ":0"));
        Assert.Equal("TTY / Headless", LinuxEnvironmentDetector.DetectDisplayServer("tty", null, null));
    }

    [Fact]
    public void CommandArgumentParser_AndExecutableResolver_WorkAccurately()
    {
        var args = LinuxPtyProcess.ParseCommandArguments("/usr/bin/bash -lc \"echo 'H-Terminal مرحبا'\"");
        Assert.Equal(["/usr/bin/bash", "-lc", "echo 'H-Terminal مرحبا'"], args);

        var bins = new HashSet<string>(["/usr/local/bin/nu", "/usr/bin/bash"]);
        Assert.Equal("/usr/bin/bash", LinuxPtyProcess.ResolveExecutable("bash", "/usr/local/bin:/usr/bin:/bin", p => bins.Contains(p)));
        Assert.Null(LinuxPtyProcess.ResolveExecutable("nonexistent-shell", "/usr/bin:/bin", p => bins.Contains(p)));
    }

    [Fact]
    public void WaitStatusDecoder_HandlesNormalExitAndPosixSignals()
    {
        // Exit code 0 -> wait status 0
        Assert.Equal(0, LinuxPtyProcess.DecodeWaitExitCode(0));
        // Exit code 42 -> (42 << 8)
        Assert.Equal(42, LinuxPtyProcess.DecodeWaitExitCode(42 << 8));
        // Terminated by SIGTERM (15) -> 128 + 15 = 143
        Assert.Equal(143, LinuxPtyProcess.DecodeWaitExitCode(15));
        // Terminated by SIGKILL (9) -> 128 + 9 = 137
        Assert.Equal(137, LinuxPtyProcess.DecodeWaitExitCode(9));
    }

    [LinuxOnlyFact]
    public async Task LinuxPty_ExecutesRealShellWithArabicUtf8AndResize()
    {
        LinuxPlatformBootstrapper.Initialize();

        var profile = new TerminalProfile
        {
            Id = "linux-bash-test",
            Name = "Linux Shell Test",
            CommandLine = "/bin/sh",
            Arguments = "-c \"printf 'H-TERM-LINUX-OK \\331\\205\\330\\261\\330\\255\\330\\250\\330\\247\\n'\"",
            WorkingDirectory = "/tmp"
        };

        using var session = new TerminalSession(profile, 90, 24);
        session.Resize(110, 30);

        string output = string.Empty;
        long deadline = Environment.TickCount64 + 8000;
        while (Environment.TickCount64 < deadline)
        {
            output = session.ReadState(s => s.ActiveBuffer.DumpAllLogicalText());
            if (output.Contains("H-TERM-LINUX-OK", StringComparison.Ordinal))
                break;
            await Task.Delay(50);
        }

        Assert.Contains("H-TERM-LINUX-OK", output);
        Assert.Contains("مرحبا", output);
    }

    [LinuxOnlyFact]
    public async Task LinuxPty_TerminatesProcessGroup()
    {
        LinuxPlatformBootstrapper.Initialize();

        var profile = new TerminalProfile
        {
            Id = "linux-sigint-test",
            Name = "Linux SIGINT Test",
            CommandLine = "/bin/sh",
            Arguments = "-c \"sleep 30\"",
            WorkingDirectory = "/tmp"
        };

        using var session = new TerminalSession(profile, 80, 24);
        await Task.Delay(200);
        session.SendSignal(PtySignal.Terminate);

        long deadline = Environment.TickCount64 + 4000;
        while (Environment.TickCount64 < deadline && !session.HasExited)
            await Task.Delay(50);

        Assert.True(session.HasExited);
    }

    [LinuxOnlyFact]
    public async Task InteractiveShellsSurviveInterruptAndObserveResize()
    {
        LinuxPlatformBootstrapper.Initialize();
        foreach (var shell in new[] { "/usr/bin/bash", "/usr/bin/zsh", "/usr/bin/fish" })
        {
            if (!File.Exists(shell) && Environment.GetEnvironmentVariable("CI") != "true") continue;
            using var session = new TerminalSession(new TerminalProfile {
                CommandLine = shell,
                Arguments = Path.GetFileName(shell) switch
                {
                    "zsh" => "-f -i",
                    "bash" => "--noprofile --norc -i",
                    _ => "--no-config -i"
                }, WorkingDirectory = "/tmp",
                EnvironmentVariables = new() { ["TERM"] = "xterm-256color" }
            }, 100, 30);
            async Task WaitFor(string marker)
            {
                for (int i = 0; i < 160; i++)
                {
                    if (session.ReadState(s => s.ActiveBuffer.DumpAllLogicalText()).Contains(marker)) return;
                    await Task.Delay(50);
                }
                Assert.Fail(shell + " did not print " + marker);
            }
            await Task.Delay(450);
            await session.SendTextAsync("echo HT_READY''_OK\r");
            await WaitFor("HT_READY_OK");
            session.Resize(96, 28);
            await session.SendTextAsync("stty size\r");
            await WaitFor("28 96");
            await session.SendTextAsync("sleep 30\r");
            await Task.Delay(450);
            session.SendSignal(PtySignal.Interrupt);
            await Task.Delay(300);
            await session.SendTextAsync("echo HT_ALIVE''_OK\r");
            await WaitFor("HT_ALIVE_OK");
            Assert.False(session.HasExited);
        }
    }
}
