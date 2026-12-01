// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.CompilerServices;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;

namespace HTerminal.Platform.Windows;

public sealed class WindowsShellDiscoveryProvider : IShellDiscoveryProvider
{
    public List<TerminalProfile> DiscoverInstalledShells() => ShellDiscovery.DiscoverInstalledShells();
}

public sealed class WindowsPlatformCapabilityProvider : IPlatformCapabilityProvider
{
    public PlatformCapabilityReport GetReport()
    {
        var r = WindowsVersionCompatibility.Current;
        return new PlatformCapabilityReport(
            PlatformName: "Windows",
            OsVersion: r.OsVersion.ToString(),
            ReleaseName: r.FriendlyReleaseName,
            Architecture: r.Architecture,
            DesktopEnvironment: "Windows Desktop (Win32/DWM)",
            DisplayServer: "Win32",
            PtyBackendName: r.SupportsConPty ? "Windows ConPTY" : "Pipe Fallback",
            SupportsNativePty: r.SupportsConPty,
            SupportsBackdropEffects: r.SupportsSystemBackdropMica,
            FallbackDiagnostic: r.FallbackDiagnostic);
    }
}

public static class WindowsPlatformBootstrapper
{
    private static int _initialized;

#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void ModuleInit() => Initialize();
#pragma warning restore CA2255

    public static void Initialize()
    {
        if (!OperatingSystem.IsWindows())
            return;

        if (Interlocked.Exchange(ref _initialized, 1) != 0)
            return;

        PtyBackendRegistry.RegisterPtyFactory(ConPtyProcess.Start);
        PtyBackendRegistry.RegisterShellDiscovery(new WindowsShellDiscoveryProvider());
        PtyBackendRegistry.RegisterCapabilities(new WindowsPlatformCapabilityProvider());
    }
}
