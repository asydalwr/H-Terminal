// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;

namespace HTerminal.Linux.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow() : this(null) { }

    public AboutWindow(TerminalTheme? theme)
    {
        InitializeComponent();
        if (theme is not null)
            ApplyTheme(theme);
        PopulateMetadata();
    }

    private void ApplyTheme(TerminalTheme theme)
    {
        Background = Brush.Parse(theme.BackgroundHex);
        var surface = Brush.Parse(theme.SurfaceHex);
        var border = Brush.Parse(theme.BorderHex);
        var fg = Brush.Parse(theme.ForegroundHex);
        var muted = Brush.Parse(theme.MutedForegroundHex);
        var accent = Brush.Parse(theme.AccentHex);

        foreach (var card in new[] { HeaderCard, DeveloperCard, PlatformCard, NoticesCard })
        {
            card.Background = surface;
            card.BorderBrush = border;
        }

        TitleText.Foreground = fg;
        SubtitleText.Foreground = accent;
        VersionText.Foreground = muted;
        DeveloperHeading.Foreground = fg;
        DeveloperText.Foreground = fg;
        PhoneText.Foreground = muted;
        CopyrightText.Foreground = accent;
        PlatformHeading.Foreground = fg;
        PlatformInfoText.Foreground = fg;
        NoticesHeading.Foreground = fg;
        NoticesSummaryText.Foreground = muted;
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

        string avaloniaVer = GetAssemblyVersion(typeof(Application).Assembly);
        string skiaVer = GetAssemblyVersion(typeof(SkiaSharp.SKCanvas).Assembly);
        string hbVer = GetAssemblyVersion(typeof(HarfBuzzSharp.Blob).Assembly);
        NoticesSummaryText.Text =
            $"يعتمد هذا التطبيق على مكتبات مفتوحة المصدر: {RuntimeInformation.FrameworkDescription}، " +
            $"Avalonia UI ({avaloniaVer})، SkiaSharp ({skiaVer})، HarfBuzzSharp ({hbVer})، وxUnit للاختبارات.";
    }

    private static string GetAssemblyVersion(Assembly asm) =>
        asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0]
        ?? asm.GetName().Version?.ToString(3)
        ?? "unknown";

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
                Margin = new Thickness(14),
                Children =
                {
                    new TextBox
                    {
                        Text = content,
                        IsReadOnly = true,
                        AcceptsReturn = true,
                        TextWrapping = TextWrapping.Wrap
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

        string avaloniaVer = GetAssemblyVersion(typeof(Application).Assembly);
        string skiaVer = GetAssemblyVersion(typeof(SkiaSharp.SKCanvas).Assembly);
        string hbVer = GetAssemblyVersion(typeof(HarfBuzzSharp.Blob).Assembly);
        return $"""
                H-Terminal — Third-Party Open Source Notices
                - {RuntimeInformation.FrameworkDescription} (MIT License) — Microsoft Corporation
                - Avalonia UI {avaloniaVer} (MIT License) — AvaloniaUI OÜ
                - SkiaSharp {skiaVer} (MIT License) — .NET Foundation / Skia Authors (BSD-3-Clause)
                - HarfBuzzSharp {hbVer} (MIT License) — .NET Foundation / HarfBuzz Authors (Old MIT License)
                - xUnit (Apache-2.0 / MIT License) — .NET Foundation
                """;
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e) => Close();
}
