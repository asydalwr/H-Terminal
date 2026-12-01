// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.InteropServices;
using HTerminal.Core.Abstractions;

namespace HTerminal.Platform.Linux;

public sealed record LinuxDistroInfo(
    string Id,
    string Name,
    string VersionId,
    string PrettyName,
    string IdLike,
    string DistroFamily,
    string PackageFormat,
    bool IsOfficiallyTargeted);

/// <summary>
/// Detects Linux distribution (/etc/os-release), CPU architecture, desktop environment,
/// display server (Wayland / X11), and POSIX PTY readiness.
/// </summary>
public sealed class LinuxEnvironmentDetector : IPlatformCapabilityProvider
{
    private static readonly Dictionary<string, (string Family, string Pkg)> KnownDistros = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ubuntu"] = ("Debian/Ubuntu", "deb"),
        ["debian"] = ("Debian", "deb"),
        ["linuxmint"] = ("Debian/Ubuntu", "deb"),
        ["pop"] = ("Debian/Ubuntu", "deb"),
        ["zorin"] = ("Debian/Ubuntu", "deb"),
        ["elementary"] = ("Debian/Ubuntu", "deb"),
        ["kali"] = ("Debian", "deb"),
        ["fedora"] = ("Red Hat / Fedora", "rpm"),
        ["rhel"] = ("Red Hat Enterprise", "rpm"),
        ["rocky"] = ("Red Hat Enterprise", "rpm"),
        ["almalinux"] = ("Red Hat Enterprise", "rpm"),
        ["opensuse-leap"] = ("SUSE", "rpm"),
        ["opensuse-tumbleweed"] = ("SUSE", "rpm"),
        ["arch"] = ("Arch Linux", "pkg.tar.zst"),
        ["manjaro"] = ("Arch Linux", "pkg.tar.zst")
    };

    public static IReadOnlyCollection<string> TargetedDistroIds => KnownDistros.Keys;

    public PlatformCapabilityReport GetReport()
    {
        string osReleaseContent = File.Exists("/etc/os-release")
            ? File.ReadAllText("/etc/os-release")
            : File.Exists("/usr/lib/os-release")
                ? File.ReadAllText("/usr/lib/os-release")
                : string.Empty;

        LinuxDistroInfo distro = ParseOsRelease(osReleaseContent);
        string desktop = DetectDesktopEnvironment(
            Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"),
            Environment.GetEnvironmentVariable("XDG_SESSION_DESKTOP"),
            Environment.GetEnvironmentVariable("DESKTOP_SESSION"));
        string display = DetectDisplayServer(
            Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"),
            Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"),
            Environment.GetEnvironmentVariable("DISPLAY"));

        string arch = RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => "x86_64 (AMD64)",
            Architecture.Arm64 => "ARM64 (AArch64)",
            _ => RuntimeInformation.OSArchitecture.ToString()
        };

        return new PlatformCapabilityReport(
            PlatformName: "Linux",
            OsVersion: string.IsNullOrEmpty(distro.VersionId) ? Environment.OSVersion.Version.ToString() : distro.VersionId,
            ReleaseName: $"{distro.PrettyName} [{distro.PackageFormat}]",
            Architecture: arch,
            DesktopEnvironment: desktop,
            DisplayServer: display,
            PtyBackendName: "POSIX PTY (openpty/fork/termios)",
            SupportsNativePty: OperatingSystem.IsLinux(),
            SupportsBackdropEffects: display.Contains("Wayland", StringComparison.OrdinalIgnoreCase) ||
                                     desktop.Contains("KDE", StringComparison.OrdinalIgnoreCase) ||
                                     desktop.Contains("GNOME", StringComparison.OrdinalIgnoreCase),
            FallbackDiagnostic: OperatingSystem.IsLinux() ? null : "Running outside Linux host");
    }

    public static LinuxDistroInfo ParseOsRelease(string content)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (string rawLine in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.StartsWith('#'))
                continue;

            int eq = line.IndexOf('=');
            if (eq <= 0)
                continue;

            string key = line[..eq].Trim();
            string val = line[(eq + 1)..].Trim().Trim('"').Trim('\'');
            values[key] = val;
        }

        string id = values.GetValueOrDefault("ID", "linux").ToLowerInvariant();
        string name = values.GetValueOrDefault("NAME", "Linux");
        string versionId = values.GetValueOrDefault("VERSION_ID", values.GetValueOrDefault("BUILD_ID", string.Empty));
        string pretty = values.GetValueOrDefault("PRETTY_NAME", string.IsNullOrEmpty(versionId) ? name : $"{name} {versionId}");
        string idLike = values.GetValueOrDefault("ID_LIKE", string.Empty);

        bool known = KnownDistros.TryGetValue(id, out var info);
        if (!known)
        {
            string family = idLike.Contains("debian", StringComparison.OrdinalIgnoreCase) ? "Debian Derivative" :
                            idLike.Contains("fedora", StringComparison.OrdinalIgnoreCase) || idLike.Contains("rhel", StringComparison.OrdinalIgnoreCase) ? "RPM Derivative" :
                            idLike.Contains("arch", StringComparison.OrdinalIgnoreCase) ? "Arch Derivative" :
                            idLike.Contains("suse", StringComparison.OrdinalIgnoreCase) ? "SUSE Derivative" : "Generic Linux";

            string pkg = family.StartsWith("Debian", StringComparison.Ordinal) ? "deb" :
                         family.StartsWith("RPM", StringComparison.Ordinal) || family.StartsWith("SUSE", StringComparison.Ordinal) ? "rpm" :
                         family.StartsWith("Arch", StringComparison.Ordinal) ? "pkg.tar.zst" : "tar.gz/AppImage";
            info = (family, pkg);
        }

        return new LinuxDistroInfo(
            Id: id,
            Name: name,
            VersionId: versionId,
            PrettyName: pretty,
            IdLike: idLike,
            DistroFamily: info.Family,
            PackageFormat: info.Pkg,
            IsOfficiallyTargeted: known);
    }

    public static string DetectDesktopEnvironment(string? xdgCurrentDesktop, string? xdgSessionDesktop, string? desktopSession)
    {
        string raw = string.Join(" ", new[] { xdgCurrentDesktop, xdgSessionDesktop, desktopSession }
            .Where(s => !string.IsNullOrWhiteSpace(s)));

        if (string.IsNullOrWhiteSpace(raw))
            return "Unknown / TTY";

        if (raw.Contains("GNOME", StringComparison.OrdinalIgnoreCase) || raw.Contains("ubuntu", StringComparison.OrdinalIgnoreCase) || raw.Contains("zorin", StringComparison.OrdinalIgnoreCase))
            return "GNOME";
        if (raw.Contains("KDE", StringComparison.OrdinalIgnoreCase) || raw.Contains("plasma", StringComparison.OrdinalIgnoreCase))
            return "KDE Plasma";
        if (raw.Contains("XFCE", StringComparison.OrdinalIgnoreCase))
            return "XFCE";
        if (raw.Contains("X-Cinnamon", StringComparison.OrdinalIgnoreCase) || raw.Contains("Cinnamon", StringComparison.OrdinalIgnoreCase))
            return "Cinnamon (Linux Mint)";
        if (raw.Contains("Pantheon", StringComparison.OrdinalIgnoreCase))
            return "Pantheon (elementary OS)";
        if (raw.Contains("COSMIC", StringComparison.OrdinalIgnoreCase) || raw.Contains("pop", StringComparison.OrdinalIgnoreCase))
            return "COSMIC / GNOME (Pop!_OS)";
        if (raw.Contains("MATE", StringComparison.OrdinalIgnoreCase))
            return "MATE";
        if (raw.Contains("LXQt", StringComparison.OrdinalIgnoreCase))
            return "LXQt";
        if (raw.Contains("Hyprland", StringComparison.OrdinalIgnoreCase))
            return "Hyprland";
        if (raw.Contains("sway", StringComparison.OrdinalIgnoreCase))
            return "Sway";

        return xdgCurrentDesktop ?? xdgSessionDesktop ?? desktopSession ?? "Generic XDG Desktop";
    }

    public static string DetectDisplayServer(string? xdgSessionType, string? waylandDisplay, string? x11Display)
    {
        if (string.Equals(xdgSessionType, "wayland", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(waylandDisplay))
            return !string.IsNullOrWhiteSpace(x11Display) ? "Wayland (XWayland available)" : "Wayland";

        if (string.Equals(xdgSessionType, "x11", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(x11Display))
            return "X11";

        return "TTY / Headless";
    }
}
