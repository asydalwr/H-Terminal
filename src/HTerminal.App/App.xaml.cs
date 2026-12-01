using System.IO;
using System.Windows;
using HTerminal.Platform.Windows;

namespace HTerminal.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        WindowsPlatformBootstrapper.Initialize();
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                string logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "HTerminal");
                Directory.CreateDirectory(logDir);
                File.WriteAllText(
                    Path.Combine(logDir, "last-error.log"),
                    $"{DateTimeOffset.UtcNow:O}{Environment.NewLine}{args.Exception}");
            }
            catch { }

            MessageBox.Show(
                $"حدث خطأ غير متوقع في H-Terminal:\n{args.Exception.Message}",
                "H-Terminal — استرداد آمن",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            args.Handled = true;
        };
    }
}
