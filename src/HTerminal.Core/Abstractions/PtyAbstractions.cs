// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

namespace HTerminal.Core.Abstractions;

public enum PtySignal
{
    Interrupt,
    Break,
    Quit,
    Terminate,
    Kill
}

public sealed class PtyStartOptions
{
    public required string CommandLine { get; init; }
    public string? Executable { get; init; }
    public string? Arguments { get; init; }
    public string? WorkingDirectory { get; init; }
    public IDictionary<string, string>? EnvironmentVariables { get; init; }
    public short Columns { get; init; } = 120;
    public short Rows { get; init; } = 32;
}

public interface ITerminalPtyProcess : IDisposable
{
    Stream InputStream { get; }
    Stream OutputStream { get; }
    int ProcessId { get; }
    bool IsPtyMode { get; }
    bool HasExited { get; }
    int? ExitCode { get; }

    event EventHandler<int>? Exited;

    void Resize(short columns, short rows);
    void SendSignal(PtySignal signal);
    void Terminate();
}

public interface IShellDiscoveryProvider
{
    List<HTerminal.Core.Models.TerminalProfile> DiscoverInstalledShells();
}

public sealed record PlatformCapabilityReport(
    string PlatformName,
    string OsVersion,
    string ReleaseName,
    string Architecture,
    string DesktopEnvironment,
    string DisplayServer,
    string PtyBackendName,
    bool SupportsNativePty,
    bool SupportsBackdropEffects,
    string? FallbackDiagnostic);

public interface IPlatformCapabilityProvider
{
    PlatformCapabilityReport GetReport();
}

/// <summary>
/// Central cross-platform service locator allowing Windows (ConPTY) and Linux (Native POSIX PTY)
/// backends to register without coupling HTerminal.Engine or HTerminal.Services to OS-specific assemblies.
/// </summary>
public static class PtyBackendRegistry
{
    private static readonly object Sync = new();
    private static Func<PtyStartOptions, ITerminalPtyProcess>? _ptyFactory;
    private static IShellDiscoveryProvider? _shellDiscovery;
    private static IPlatformCapabilityProvider? _capabilityProvider;

    public static void RegisterPtyFactory(Func<PtyStartOptions, ITerminalPtyProcess> factory)
    {
        lock (Sync) _ptyFactory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    public static void RegisterShellDiscovery(IShellDiscoveryProvider provider)
    {
        lock (Sync) _shellDiscovery = provider ?? throw new ArgumentNullException(nameof(provider));
    }

    public static void RegisterCapabilities(IPlatformCapabilityProvider provider)
    {
        lock (Sync) _capabilityProvider = provider ?? throw new ArgumentNullException(nameof(provider));
    }

    public static ITerminalPtyProcess CreateProcess(PtyStartOptions options)
    {
        Func<PtyStartOptions, ITerminalPtyProcess>? factory;
        lock (Sync) factory = _ptyFactory;
        if (factory is null)
            throw new InvalidOperationException("No PTY backend has been registered for the current operating system.");
        return factory(options);
    }

    public static IShellDiscoveryProvider? ShellDiscovery
    {
        get { lock (Sync) return _shellDiscovery; }
    }

    public static IPlatformCapabilityProvider? Capabilities
    {
        get { lock (Sync) return _capabilityProvider; }
    }
}
