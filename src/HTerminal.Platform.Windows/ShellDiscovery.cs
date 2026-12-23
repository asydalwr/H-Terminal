// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using HTerminal.Core.Models;
using Microsoft.Win32;

namespace HTerminal.Platform.Windows;

/// <summary>
/// Automatically discovers installed Windows shells without assuming optional shells exist.
/// </summary>
public static class ShellDiscovery
{
    public static List<TerminalProfile> DiscoverInstalledShells()
    {
        var profiles = new List<TerminalProfile>();
        if (!OperatingSystem.IsWindows())
            return profiles;

        string sysDir = Environment.SystemDirectory;
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string? programW6432 = Environment.GetEnvironmentVariable("ProgramW6432");

        // 1. PowerShell 7+ (pwsh.exe)
        string? pwsh = FindFirstExisting(
            Path.Combine(programFiles, "PowerShell", "7", "pwsh.exe"),
            programW6432 is not null ? Path.Combine(programW6432, "PowerShell", "7", "pwsh.exe") : null,
            Path.Combine(programFiles, "PowerShell", "7-preview", "pwsh.exe"),
            Path.Combine(localAppData, "Microsoft", "WindowsApps", "pwsh.exe"),
            FindOnPath("pwsh.exe"));

        if (pwsh is not null)
        {
            profiles.Add(new TerminalProfile
            {
                Id = "pwsh-7",
                Name = "PowerShell 7",
                CommandLine = pwsh,
                Arguments = "-NoLogo",
                WorkingDirectory = "%USERPROFILE%",
                IconGlyph = "\uE756",
                IsAutoDiscovered = true,
                IsDefault = true
            });
        }

        // 2. Windows PowerShell 5.1
        string? winPs = FindFirstExisting(
            Path.Combine(sysDir, "WindowsPowerShell", "v1.0", "powershell.exe"),
            FindOnPath("powershell.exe"));

        if (winPs is not null)
        {
            profiles.Add(new TerminalProfile
            {
                Id = "windows-powershell",
                Name = "Windows PowerShell 5.1",
                CommandLine = winPs,
                Arguments = "-NoLogo",
                WorkingDirectory = "%USERPROFILE%",
                IconGlyph = "\uE756",
                IsAutoDiscovered = true,
                IsDefault = profiles.Count == 0
            });
        }

        // 3. Command Prompt (CMD)
        string? cmd = FindFirstExisting(
            Path.Combine(sysDir, "cmd.exe"),
            FindOnPath("cmd.exe"));

        if (cmd is not null)
        {
            profiles.Add(new TerminalProfile
            {
                Id = "cmd",
                Name = "Command Prompt",
                CommandLine = cmd,
                Arguments = "/K chcp 65001 >nul",
                WorkingDirectory = "%USERPROFILE%",
                IconGlyph = "\uE756",
                IsAutoDiscovered = true,
                IsDefault = profiles.Count == 0
            });
        }

        // 4. Git Bash (optional)
        string? gitInstallReg = TryReadRegistryString(Registry.LocalMachine, @"SOFTWARE\GitForWindows", "InstallPath")
                             ?? TryReadRegistryString(Registry.CurrentUser, @"SOFTWARE\GitForWindows", "InstallPath");
        string? gitBash = FindFirstExisting(
            gitInstallReg is not null ? Path.Combine(gitInstallReg, "bin", "bash.exe") : null,
            Path.Combine(programFiles, "Git", "bin", "bash.exe"),
            Path.Combine(programFilesX86, "Git", "bin", "bash.exe"),
            Path.Combine(localAppData, "Programs", "Git", "bin", "bash.exe"));

        if (gitBash is not null)
        {
            profiles.Add(new TerminalProfile
            {
                Id = "git-bash",
                Name = "Git Bash",
                CommandLine = gitBash,
                Arguments = "--login -i",
                WorkingDirectory = "%USERPROFILE%",
                IconGlyph = "\uE943",
                IsAutoDiscovered = true
            });
        }

        // 5. WSL (optional) + individual installed WSL distributions from registry
        string? wsl = FindFirstExisting(
            Path.Combine(sysDir, "wsl.exe"),
            FindOnPath("wsl.exe"));

        if (wsl is not null)
        {
            var distros = DiscoverWslDistros();
            if (distros.Count > 0)
            {
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var distro in distros)
                {
                    string slug = distro.Trim().ToLowerInvariant().Replace(' ', '-');
                    string id = $"wsl-{slug}";
                    int suffix = 2;
                    while (!seenIds.Add(id))
                        id = $"wsl-{slug}-{suffix++}";

                    string escapedDistro = distro.Replace("\"", "\\\"").Replace("\0", string.Empty);
                    profiles.Add(new TerminalProfile
                    {
                        Id = id,
                        Name = $"WSL • {distro}",
                        CommandLine = wsl,
                        Arguments = $"-d \"{escapedDistro}\"",
                        WorkingDirectory = "%USERPROFILE%",
                        IconGlyph = "\uE774",
                        IsAutoDiscovered = true
                    });
                }
            }
            else
            {
                profiles.Add(new TerminalProfile
                {
                    Id = "wsl",
                    Name = "WSL (Linux)",
                    CommandLine = wsl,
                    Arguments = string.Empty,
                    WorkingDirectory = "%USERPROFILE%",
                    IconGlyph = "\uE774",
                    IsAutoDiscovered = true
                });
            }
        }

        return profiles;
    }

    private static List<string> DiscoverWslDistros()
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var lxss = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
            if (lxss is null) return list;

            foreach (var subName in lxss.GetSubKeyNames())
            {
                using var sub = lxss.OpenSubKey(subName);
                if (sub?.GetValue("DistributionName") is string name &&
                    !string.IsNullOrWhiteSpace(name) &&
                    !name.Contains('\0') &&
                    seen.Add(name.Trim()))
                {
                    list.Add(name.Trim());
                }
            }
        }
        catch { }
        return list;
    }

    private static string? TryReadRegistryString(RegistryKey hive, string subKey, string valueName)
    {
        try
        {
            using var key = hive.OpenSubKey(subKey);
            return key?.GetValue(valueName) as string;
        }
        catch
        {
            return null;
        }
    }

    private static string? FindFirstExisting(params string?[] candidates)
    {
        foreach (var path in candidates)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                return path;
        }
        return null;
    }

    private static string? FindOnPath(string exeName)
    {
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
            return null;

        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(dir.Trim(), exeName);
                if (File.Exists(candidate))
                    return candidate;
            }
            catch { }
        }
        return null;
    }
}
