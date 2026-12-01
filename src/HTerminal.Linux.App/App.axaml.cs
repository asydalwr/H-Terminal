// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using HTerminal.Diagnostics;
using HTerminal.Linux.App.Views;
using HTerminal.Platform.Linux;

namespace HTerminal.Linux.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (OperatingSystem.IsLinux())
            LinuxPlatformBootstrapper.Initialize();

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                StructuredLogger.Default.RecordCrashRecovery("LinuxAppDomain", ex);
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnLastWindowClose;
            var splash = new SplashWindow();
            desktop.MainWindow = splash;
            splash.Show();

            Avalonia.Threading.DispatcherTimer.RunOnce(() =>
            {
                var mainWindow = new MainWindow();
                desktop.MainWindow = mainWindow;
                mainWindow.Show();
                mainWindow.Activate();
                splash.Close();
            }, TimeSpan.FromMilliseconds(350));
        }

        base.OnFrameworkInitializationCompleted();
    }
}
