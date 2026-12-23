// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;

namespace HTerminal.Services;

public sealed class ProfileService
{
    private readonly IShellDiscoveryProvider? _discoveryProvider;

    public ProfileService(IShellDiscoveryProvider? discoveryProvider = null)
    {
        _discoveryProvider = discoveryProvider;
    }

    public List<TerminalProfile> BuildEffectiveProfiles(AppSettings settings)
    {
        var provider = _discoveryProvider ?? PtyBackendRegistry.ShellDiscovery;
        var discovered = provider?.DiscoverInstalledShells() ?? [];
        var merged = new List<TerminalProfile>();

        var pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        // Keep user-configured profiles first
        if (settings.Profiles is not null)
        {
            foreach (var p in settings.Profiles)
            {
                if (p is not null)
                    merged.Add(p);
            }
        }

        // Append auto-discovered shells that aren't already present
        foreach (var auto in discovered)
        {
            bool exists = merged.Any(p =>
                string.Equals(p.Id, auto.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.CommandLine, auto.CommandLine, pathComparison));
            if (!exists)
                merged.Add(auto);
        }

        // Ultimate fallback if running in a minimal environment
        if (merged.Count == 0)
        {
            if (OperatingSystem.IsWindows())
            {
                merged.Add(new TerminalProfile
                {
                    Id = "windows-powershell",
                    Name = "Windows PowerShell",
                    CommandLine = "powershell.exe",
                    Arguments = "-NoLogo",
                    WorkingDirectory = "%USERPROFILE%",
                    IsDefault = true
                });
            }
            else
            {
                string fallbackShell = Environment.GetEnvironmentVariable("SHELL") is { Length: > 0 } sh && File.Exists(sh)
                    ? sh
                    : "/bin/sh";
                merged.Add(new TerminalProfile
                {
                    Id = "unix-shell",
                    Name = Path.GetFileName(fallbackShell),
                    CommandLine = fallbackShell,
                    Arguments = "-i",
                    WorkingDirectory = AppPaths.GetDefaultHomeDirectory(),
                    IsDefault = true
                });
            }
        }

        return merged;
    }

    public TerminalProfile GetDefaultProfile(AppSettings settings)
    {
        var profiles = BuildEffectiveProfiles(settings);
        return profiles.FirstOrDefault(p => string.Equals(p.Id, settings.DefaultProfileId, StringComparison.OrdinalIgnoreCase))
            ?? profiles.FirstOrDefault(p => p.IsDefault)
            ?? profiles[0];
    }
}
