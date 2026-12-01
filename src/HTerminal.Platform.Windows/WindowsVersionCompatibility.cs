// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.InteropServices;

namespace HTerminal.Platform.Windows;

public sealed record WindowsCapabilityReport(
    Version OsVersion,
    uint BuildNumber,
    string FriendlyReleaseName,
    string Architecture,
    bool IsWindows11OrGreater,
    bool SupportsConPty,
    bool SupportsRoundedCorners,
    bool SupportsImmersiveDarkMode,
    bool SupportsSystemBackdropMica,
    string? FallbackDiagnostic);

/// <summary>
/// Runtime OS detection, Windows 11 feature detection, and API availability checks.
/// Never assumes all Windows 11 builds expose identical APIs.
/// </summary>
public static class WindowsVersionCompatibility
{
    private static readonly Lazy<WindowsCapabilityReport> CachedReport = new(DetectCore);

    public static WindowsCapabilityReport Current => CachedReport.Value;

    private static WindowsCapabilityReport DetectCore()
    {
        Version osVer = Environment.OSVersion.Version;
        uint build = (uint)osVer.Build;

        if (OperatingSystem.IsWindows())
        {
            try
            {
                var info = new NativeMethods.OSVERSIONINFOEXW
                {
                    dwOSVersionInfoSize = (uint)Marshal.SizeOf<NativeMethods.OSVERSIONINFOEXW>()
                };
                if (NativeMethods.RtlGetVersion(ref info) == 0)
                {
                    osVer = new Version((int)info.dwMajorVersion, (int)info.dwMinorVersion, (int)info.dwBuildNumber);
                    build = info.dwBuildNumber;
                }
            }
            catch
            {
                // Fall back to Environment.OSVersion safely.
            }
        }

        bool isWin11 = osVer.Major >= 10 && build >= 22000;
        bool supportsConPty = OperatingSystem.IsWindows() && build >= 17763 && HasKernel32Export("CreatePseudoConsole");
        bool supportsDarkMode = OperatingSystem.IsWindows() && build >= 19041 && HasDwmExport("DwmSetWindowAttribute");
        bool supportsRoundedCorners = OperatingSystem.IsWindows() && build >= 22000 && supportsDarkMode;
        bool supportsSystemBackdrop = OperatingSystem.IsWindows() && build >= 22621 && supportsDarkMode;

        string releaseName = build switch
        {
            >= 26100 => "Windows 11 24H2+",
            >= 22631 => "Windows 11 23H2",
            >= 22621 => "Windows 11 22H2",
            >= 22000 => "Windows 11 21H2",
            >= 19041 => "Windows 10 (2004+)",
            _ => $"Windows Build {build}"
        };

        string? diag = null;
        if (!supportsConPty)
        {
            diag = "Windows Pseudo Console (ConPTY) API is unavailable on this OS build. Falling back to redirected standard I/O pipe mode with reduced interactive VT support.";
        }
        else if (!supportsSystemBackdrop)
        {
            diag = "DWM System Backdrop (Mica/Acrylic API) requires Windows 11 22H2 (Build 22621) or later. Falling back gracefully to solid Fluent theme surfaces.";
        }

        return new WindowsCapabilityReport(
            OsVersion: osVer,
            BuildNumber: build,
            FriendlyReleaseName: releaseName,
            Architecture: RuntimeInformation.OSArchitecture.ToString(),
            IsWindows11OrGreater: isWin11,
            SupportsConPty: supportsConPty,
            SupportsRoundedCorners: supportsRoundedCorners,
            SupportsImmersiveDarkMode: supportsDarkMode,
            SupportsSystemBackdropMica: supportsSystemBackdrop,
            FallbackDiagnostic: diag);
    }

    private static bool HasKernel32Export(string exportName)
    {
        try
        {
            if (NativeLibrary.TryLoad("kernel32.dll", out var handle))
            {
                try { return NativeLibrary.TryGetExport(handle, exportName, out _); }
                finally { NativeLibrary.Free(handle); }
            }
        }
        catch { }
        return false;
    }

    private static bool HasDwmExport(string exportName)
    {
        try
        {
            if (NativeLibrary.TryLoad("dwmapi.dll", out var handle))
            {
                try { return NativeLibrary.TryGetExport(handle, exportName, out _); }
                finally { NativeLibrary.Free(handle); }
            }
        }
        catch { }
        return false;
    }
}
