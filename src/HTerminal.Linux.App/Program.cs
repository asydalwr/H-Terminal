// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using Avalonia;
using HTerminal.Diagnostics;
using HTerminal.Platform.Linux;

namespace HTerminal.Linux.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (OperatingSystem.IsLinux())
                LinuxPlatformBootstrapper.Initialize();

            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            StructuredLogger.Default.RecordCrashRecovery("ProgramMain", ex);
            Console.Error.WriteLine($"H-Terminal fatal startup error: {ex.Message}");
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .UseSkia()
            .LogToTrace();
}
