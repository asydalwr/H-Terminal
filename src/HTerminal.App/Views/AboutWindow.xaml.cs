// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using HTerminal.Core;
using HTerminal.Core.Abstractions;

namespace HTerminal.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        LoadBrandAssetsSafe();
        PopulateMetadata();
    }

    private void LoadBrandAssetsSafe()
    {
        try
        {
            if (UriParser.IsKnownScheme("pack"))
            {
                Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/h-terminal.ico"));
                BrandBadgeImage.Source = new BitmapImage(new Uri("pack://application:,,,/Assets/h-terminal-256.png"));
                return;
            }
        }
        catch { }

        try
        {
            string localIcon = Path.Combine(AppContext.BaseDirectory, "Assets", "h-terminal-256.png");
            if (File.Exists(localIcon))
                BrandBadgeImage.Source = new BitmapImage(new Uri(localIcon));
        }
        catch { }
    }

    private void PopulateMetadata()
    {
        VersionText.Text = $"الإصدار الفعلي: v{AppMetadata.GetVersionString()}";
        DeveloperText.Text = $"المبرمج وصاحب المشروع: {AppMetadata.Developer}";
        PhoneText.Text = $"رقم التواصل الرسمي: {AppMetadata.Phone}";
        CopyrightText.Text = AppMetadata.CopyrightNoticeFull;

        var cap = PtyBackendRegistry.Capabilities?.GetReport();
        PlatformInfoText.Text = cap is not null
            ? $"النظام: {cap.PlatformName} ({cap.ReleaseName})\nالمعمارية: {cap.Architecture}\nمحرك الطرفية: {cap.PtyBackendName} ({(cap.SupportsNativePty ? "مفعل" : "احتياطي")})\nدعم الخلفية: {(cap.SupportsBackdropEffects ? "Mica / Acrylic متاح" : "قياسي")}"
            : $"النظام: {RuntimeInformation.OSDescription}\nالمعمارية: {RuntimeInformation.OSArchitecture}\nالإطار: {RuntimeInformation.FrameworkDescription}";
    }

    private void ViewNoticesButton_Click(object sender, RoutedEventArgs e)
    {
        string content = TryReadThirdPartyNotices();
        var viewer = new Window
        {
            Owner = this,
            Title = "THIRD_PARTY_NOTICES.md",
            Width = 680,
            Height = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Background,
            Foreground = Foreground,
            Content = new TextBox
            {
                Margin = new Thickness(12),
                Text = content,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = Background,
                Foreground = Foreground,
                BorderThickness = new Thickness(0)
            }
        };
        viewer.ShowDialog();
    }

    private static string TryReadThirdPartyNotices()
    {
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "THIRD_PARTY_NOTICES.md"),
            Path.Combine(Directory.GetCurrentDirectory(), "THIRD_PARTY_NOTICES.md")
        ];

        foreach (string path in candidates)
        {
            if (File.Exists(path))
                return File.ReadAllText(path);
        }

        return """
               H-Terminal — Third-Party Open Source Notices
               - .NET 8 Runtime & WPF / BCL (MIT License) — Microsoft Corporation
               - Inno Setup (Inno Setup License) — Jordan Russell (Windows Installer Packager)
               - xUnit (Apache-2.0 / MIT License) — .NET Foundation
               """;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
