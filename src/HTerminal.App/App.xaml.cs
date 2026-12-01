// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Windows;
using System.Windows.Threading;
using HTerminal.App.Views;
using HTerminal.Diagnostics;
using HTerminal.Platform.Windows;

namespace HTerminal.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        WindowsPlatformBootstrapper.Initialize();
        StructuredLogger.Default.LogInfo("AppStartup", "H-Terminal Windows edition started.");
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            StructuredLogger.Default.RecordCrashRecovery("WpfDispatcher", args.Exception);

            MessageBox.Show(
                $"حدث خطأ غير متوقع في H-Terminal:\n{args.Exception.Message}",
                "H-Terminal — استرداد آمن",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            args.Handled = true;
        };

        var splash = new SplashWindow();
        splash.Show();

        await Task.Delay(380);
        await Dispatcher.InvokeAsync(() =>
        {
            var mainWindow = new MainWindow();
            MainWindow = mainWindow;
            mainWindow.Show();
            mainWindow.Activate();
            splash.Close();
        }, DispatcherPriority.ApplicationIdle);
    }
}
