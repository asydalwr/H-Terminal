// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using Avalonia.Controls;
using HTerminal.Core;

namespace HTerminal.Linux.App.Views;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        CopyrightText.Text = $"v{AppMetadata.GetVersionString()} · © 2026 {AppMetadata.Developer}";
    }
}
