using HTerminal.Core.Models;
using HTerminal.Platform.Windows;

namespace HTerminal.Services;

public sealed class ProfileService
{
    public List<TerminalProfile> BuildEffectiveProfiles(AppSettings settings)
    {
        var discovered = ShellDiscovery.DiscoverInstalledShells();
        var merged = new List<TerminalProfile>();

        // Keep user-configured profiles first
        foreach (var p in settings.Profiles)
            merged.Add(p);

        // Append auto-discovered shells that aren't already present
        foreach (var auto in discovered)
        {
            bool exists = merged.Any(p =>
                string.Equals(p.Id, auto.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.CommandLine, auto.CommandLine, StringComparison.OrdinalIgnoreCase));
            if (!exists)
                merged.Add(auto);
        }

        // Ultimate fallback if running in a minimal environment
        if (merged.Count == 0)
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
