// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Windows;
using System.Windows.Media.Imaging;
using HTerminal.Core;

namespace HTerminal.App.Views;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        LoadBrandAssetsSafe();
        CopyrightText.Text = $"v{AppMetadata.GetVersionString()} · © 2026 {AppMetadata.Developer}";
    }

    private void LoadBrandAssetsSafe()
    {
        try
        {
            if (UriParser.IsKnownScheme("pack"))
            {
                Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/h-terminal.ico"));
                SplashBadgeImage.Source = new BitmapImage(new Uri("pack://application:,,,/Assets/h-terminal-256.png"));
            }
        }
        catch { }
    }
}
