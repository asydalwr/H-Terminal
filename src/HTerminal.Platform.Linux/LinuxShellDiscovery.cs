// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;

namespace HTerminal.Platform.Linux;

/// <summary>
/// Discovers installed Linux shells from $SHELL, /etc/shells, and standard system locations.
/// </summary>
public sealed class LinuxShellDiscovery : IShellDiscoveryProvider
{
    public List<TerminalProfile> DiscoverInstalledShells()
    {
        string? envShell = Environment.GetEnvironmentVariable("SHELL");
        string etcShells = File.Exists("/etc/shells") ? File.ReadAllText("/etc/shells") : string.Empty;
        return DiscoverFromContent(etcShells, envShell, File.Exists);
    }

    /// <summary>
    /// Pure helper allowing deterministic verification of /etc/shells and $SHELL parsing across any host OS.
    /// </summary>
    public static List<TerminalProfile> DiscoverFromContent(
        string etcShellsContent,
        string? envShell,
        Func<string, bool> existsCheck)
    {
        string defaultHome = AppPaths.GetDefaultHomeDirectory();
        var seenPaths = new HashSet<string>(StringComparer.Ordinal);
        var discovered = new List<TerminalProfile>();

        void TryAddCandidate(string rawPath)
        {
            string trimmed = rawPath.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
                return;

            // Normalize /bin/<shell> vs /usr/bin/<shell> when symlinked on usrmerge distros.
            if (!existsCheck(trimmed))
                return;

            string baseName = Path.GetFileName(trimmed);
            if (!seenPaths.Add(trimmed))
                return;

            var (id, name, icon) = DescribeShell(baseName);
            if (discovered.Any(p => p.CommandLine.EndsWith("/" + baseName, StringComparison.Ordinal)))
            {
                // Avoid duplicate Bash entries when both /bin/bash and /usr/bin/bash exist on usrmerge systems.
                return;
            }

            bool isDefault = !string.IsNullOrWhiteSpace(envShell) &&
                             string.Equals(Path.GetFileName(envShell.Trim()), baseName, StringComparison.Ordinal);

            discovered.Add(new TerminalProfile
            {
                Id = id,
                Name = name,
                CommandLine = trimmed,
                Arguments = string.Empty,
                WorkingDirectory = defaultHome,
                IconGlyph = icon,
                IsAutoDiscovered = true,
                IsDefault = isDefault
            });
        }

        if (!string.IsNullOrWhiteSpace(envShell))
            TryAddCandidate(envShell);

        foreach (string line in etcShellsContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            TryAddCandidate(line);

        string[] fallbackPaths =
        [
            "/bin/bash",
            "/usr/bin/bash",
            "/usr/bin/zsh",
            "/bin/zsh",
            "/usr/bin/fish",
            "/usr/bin/nu",
            "/usr/bin/pwsh",
            "/bin/dash",
            "/bin/sh"
        ];

        foreach (string path in fallbackPaths)
            TryAddCandidate(path);

        if (discovered.Count == 0)
        {
            discovered.Add(new TerminalProfile
            {
                Id = "sh",
                Name = "POSIX Shell (/bin/sh)",
                CommandLine = "/bin/sh",
                WorkingDirectory = defaultHome,
                IconGlyph = "$",
                IsAutoDiscovered = true,
                IsDefault = true
            });
        }
        else if (!discovered.Any(p => p.IsDefault))
        {
            discovered[0].IsDefault = true;
        }

        return discovered;
    }

    private static (string Id, string Name, string Icon) DescribeShell(string executableName) =>
        executableName switch
        {
            "bash" => ("bash", "GNU Bash", "$_"),
            "zsh" => ("zsh", "Z Shell (zsh)", "Z>"),
            "fish" => ("fish", "Fish Shell", "🐟"),
            "pwsh" => ("pwsh", "PowerShell 7", "PS>"),
            "nu" => ("nushell", "Nushell", "nu>"),
            "dash" => ("dash", "Debian Almquist Shell (dash)", "d$"),
            "ksh" or "mksh" => ("ksh", "KornShell (ksh)", "k$"),
            "tcsh" or "csh" => (executableName, $"C Shell ({executableName})", "%"),
            "sh" => ("sh", "POSIX Shell (sh)", "$"),
            _ => (executableName.ToLowerInvariant(), $"Shell ({executableName})", ">_")
        };
}
