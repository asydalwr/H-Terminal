// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using HTerminal.Core;
using HTerminal.Core.Abstractions;

namespace HTerminal.Linux.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        PopulateMetadata();
    }

    private void PopulateMetadata()
    {
        VersionText.Text = $"الإصدار الفعلي: v{AppMetadata.GetVersionString()}";
        DeveloperText.Text = $"المبرمج وصاحب المشروع: {AppMetadata.Developer}";
        PhoneText.Text = $"رقم التواصل الرسمي: {AppMetadata.Phone}";
        CopyrightText.Text = AppMetadata.CopyrightNoticeFull;

        var cap = PtyBackendRegistry.Capabilities?.GetReport();
        if (cap is not null)
        {
            PlatformInfoText.Text =
                $"النظام: {cap.PlatformName} ({cap.ReleaseName})\n" +
                $"المعمارية: {cap.Architecture}\n" +
                $"بيئة سطح المكتب: {cap.DesktopEnvironment} | خادم العرض: {cap.DisplayServer}\n" +
                $"محرك PTY: {cap.PtyBackendName} ({(cap.SupportsNativePty ? "مفعل" : "احتياطي")})";
        }
        else
        {
            PlatformInfoText.Text =
                $"النظام: {RuntimeInformation.OSDescription}\n" +
                $"المعمارية: {RuntimeInformation.OSArchitecture}\n" +
                $"الإطار التشغيلي: {RuntimeInformation.FrameworkDescription}";
        }
    }

    private async void ViewNoticesButton_Click(object? sender, RoutedEventArgs e)
    {
        string content = TryReadThirdPartyNotices();
        var viewer = new Window
        {
            Title = "THIRD_PARTY_NOTICES.md",
            Width = 680,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new Grid
            {
                Margin = new Avalonia.Thickness(14),
                Children =
                {
                    new TextBox
                    {
                        Text = content,
                        IsReadOnly = true,
                        AcceptsReturn = true,
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    }
                }
            }
        };
        await viewer.ShowDialog(this);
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
               - .NET 8 Runtime & BCL (MIT License) — Microsoft Corporation
               - Avalonia UI 12.2.0 (MIT License) — AvaloniaUI OÜ
               - SkiaSharp 3.x (MIT License) — .NET Foundation / Skia Authors (BSD-3-Clause)
               - HarfBuzzSharp 8.x (MIT License) — .NET Foundation / HarfBuzz Authors (Old MIT License)
               - xUnit (Apache-2.0 / MIT License) — .NET Foundation
               """;
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e) => Close();
}
