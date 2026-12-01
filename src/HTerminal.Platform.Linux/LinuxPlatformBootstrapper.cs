// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.CompilerServices;
using HTerminal.Core.Abstractions;

[assembly: InternalsVisibleTo("HTerminal.LinuxPlatformTests")]

namespace HTerminal.Platform.Linux;

public static class LinuxPlatformBootstrapper
{
    private static int _initialized;

#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void ModuleInit() => Initialize();
#pragma warning restore CA2255

    public static void Initialize()
    {
        if (!OperatingSystem.IsLinux())
            return;

        if (Interlocked.Exchange(ref _initialized, 1) != 0)
            return;

        PtyBackendRegistry.RegisterPtyFactory(LinuxPtyProcess.Start);
        PtyBackendRegistry.RegisterShellDiscovery(new LinuxShellDiscovery());
        PtyBackendRegistry.RegisterCapabilities(new LinuxEnvironmentDetector());
    }
}
