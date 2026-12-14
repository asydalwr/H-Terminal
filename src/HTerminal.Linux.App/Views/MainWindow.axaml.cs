// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using HTerminal.Configuration;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;
using HTerminal.Diagnostics;
using HTerminal.Linux.App.Models;
using HTerminal.Plugins;
using HTerminal.Services;

namespace HTerminal.Linux.App.Views;

public partial class MainWindow : Window, IPluginContext
{
    private readonly SettingsService _settingsService = new();
    private static readonly HistoryService _historyService = new();
    private SavedSessionSnapshot? _initialWindow;
    private bool _additional;
    private readonly SessionRestoreService _sessionRestoreService = new();
    private readonly ProfileService _profileService = new();
    private readonly PluginManager _pluginManager = new();
    private readonly Func<PtyStartOptions, ITerminalPtyProcess>? _ptyFactoryOverride;

    private AppSettings _settings;
    private List<TerminalProfile> _profiles;
    private readonly List<LinuxTabItemModel> _tabs = [];
    private LinuxTabItemModel? _activeTab;
    private readonly List<(string Label, Action Execute)> _paletteCommands = [];
    private LinuxTabItemModel? _dragSourceTab;
    private Point _dragStartPoint;

    public IReadOnlyList<LinuxTabItemModel> Tabs => _tabs;
    public AppSettings CurrentSettings => _settings;

    public MainWindow() : this(null) { }

    public MainWindow(Func<PtyStartOptions, ITerminalPtyProcess>? ptyFactoryOverride)
    {
        _ptyFactoryOverride = ptyFactoryOverride;
        InitializeComponent();

        _settings = _settingsService.Load();
        _profiles = _profileService.BuildEffectiveProfiles(_settings);
        _pluginManager.LoadBuiltInAndLocalPlugins(this);

        BuildPaletteCommands();
        SetupDragDropPaste();

        CommandDraft.TextChanged += (_, _) => RefreshHistorySuggestions(CommandDraft.Text ?? "");
        CommandDraft.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter || _activeTab?.FocusedPane.Session is not { } session ||
                string.IsNullOrWhiteSpace(CommandDraft.Text)) return;
            e.Handled = true;
            string command = CommandDraft.Text!;
            if (command.Any(char.IsControl)) return;
            OnCommandSubmitted(command);
            CommandDraft.Text = "";
            _activeTab.FocusedPane.TerminalView?.Focus();
            await session.SendTextAsync(command + "\r");
        };
        Opened += MainWindow_Opened;
        Closing += MainWindow_Closing;
        AddHandler(KeyDownEvent, MainWindow_KeyDown, RoutingStrategies.Tunnel);
    }

    private void MainWindow_Opened(object? sender, EventArgs e)
    {
        ApplyThemeAndAppearance();
        UpdatePlatformStatus();
        RefreshToolbarVisibility();

        if (_tabs.Count == 0)
            InitializeInitialTabs();

        RefreshHistorySuggestions(string.Empty);
    }

    private void InitializeInitialTabs()
    {
        bool restored = false;
        if (_settings.RestoreSessionsOnStartup && _ptyFactoryOverride is null)
        {
            var snap = _additional ? _initialWindow : _sessionRestoreService.Load();
            if (snap is not null && snap.Tabs.Count > 0)
            {
                foreach (var saved in snap.Tabs)
                {
                    try
                    {
                        if (saved.RootPane is not null)
                        {
                            var root = PaneNode.CreateFromSavedState(
                                saved.RootPane,
                                ResolveProfileById,
                                _settings,
                                OnPaneFocused,
                                OnCommandSubmitted,
                                UpdateActivePaneDimensions,
                                _ptyFactoryOverride);
                            OpenTabFromRoot(root, string.IsNullOrWhiteSpace(saved.Title) ? "H-Terminal" : saved.Title, saved.IsPinned);
                        }
                        else
                        {
                            var p = ResolveProfileById(saved.ProfileId);
                            OpenNewTab(p, saved.Title, saved.WorkingDirectory);
                        }
                    }
                    catch (Exception ex)
                    {
                        StructuredLogger.Default.LogWarning("SessionRestore", ex.Message);
                    }
                }

                if (snap.ActiveTabIndex >= 0 && snap.ActiveTabIndex < _tabs.Count)
                    SelectTab(_tabs[snap.ActiveTabIndex]);
                restored = _tabs.Count > 0;
                if (!_additional)
                    foreach (var savedWindow in snap.AdditionalWindows ?? [])
                        new MainWindow { _additional = true, _initialWindow = savedWindow }.Show();
            }
        }

        if (!restored)
        {
            try
            {
                OpenNewTab(_profileService.GetDefaultProfile(_settings));
            }
            catch (Exception ex)
            {
                StructuredLogger.Default.LogError("StartupTab", "Failed to spawn initial terminal session", ex);
                StatusMessageText.Text = $"تنبيه: تعذر تشغيل Shell الافتراضي ({ex.Message})";
            }
        }
    }

    public LinuxTabItemModel OpenNewTab(TerminalProfile profile, string? titleOverride = null, string? workingDirOverride = null)
    {
        var effective = new TerminalProfile
        {
            Id = profile.Id,
            Name = profile.Name,
            CommandLine = profile.CommandLine,
            Arguments = profile.Arguments,
            WorkingDirectory = string.IsNullOrWhiteSpace(workingDirOverride) ? profile.WorkingDirectory : workingDirOverride,
            IconGlyph = profile.IconGlyph,
            StartupCommand = profile.StartupCommand,
            ThemeId = profile.ThemeId,
            EnvironmentVariables = new(profile.EnvironmentVariables)
        };

        var leaf = PaneNode.CreateLeaf(
            effective,
            _settings,
            OnPaneFocused,
            OnCommandSubmitted,
            UpdateActivePaneDimensions,
            _ptyFactoryOverride);

        string title = string.IsNullOrWhiteSpace(titleOverride) ? effective.Name : titleOverride;
        return OpenTabFromRoot(leaf, title, isPinned: false);
    }

    public LinuxTabItemModel OpenTabFromRoot(PaneNode root, string title, bool isPinned)
    {
        PaneNode firstLeaf = root.GetLeaves().First();
        foreach (var leaf in root.GetLeaves())
            WirePaneControl(leaf);

        var tab = new LinuxTabItemModel
        {
            RootPane = root,
            FocusedPane = firstLeaf,
            Title = title,
            IsPinned = isPinned
        };

        _tabs.Add(tab);
        SelectTab(tab);
        return tab;
    }

    public void SelectTab(LinuxTabItemModel tab)
    {
        _activeTab = tab;
        RebuildTabsStrip();
        RebuildWorkspaceVisual();
        UpdateActivePaneDimensions();
        Dispatcher.UIThread.Post(() => _activeTab?.FocusedPane.TerminalView?.Focus(), DispatcherPriority.Input);
    }

    public void CloseTab(LinuxTabItemModel tab)
    {
        if (_tabs.Count <= 1)
        {
            Close();
            return;
        }

        int idx = _tabs.IndexOf(tab);
        _tabs.Remove(tab);
        tab.RootPane.Dispose();

        if (_activeTab == tab)
        {
            int nextIdx = Math.Clamp(idx, 0, _tabs.Count - 1);
            SelectTab(_tabs[nextIdx]);
        }
        else
        {
            RebuildTabsStrip();
        }
    }

    public void SplitActivePane(PaneSplitDirection direction, TerminalProfile? profile = null)
    {
        if (_activeTab is null)
            return;

        var p = profile ?? _profileService.GetDefaultProfile(_settings);
        var focused = _activeTab.FocusedPane;
        var newLeaf = focused.Split(direction, p, _settings, OnPaneFocused, OnCommandSubmitted, UpdateActivePaneDimensions, _ptyFactoryOverride);
        WirePaneControl(newLeaf);
        _activeTab.FocusedPane = newLeaf;

        RebuildWorkspaceVisual();
        UpdateActivePaneDimensions();
        Dispatcher.UIThread.Post(() => newLeaf.TerminalView?.Focus(), DispatcherPriority.Input);
    }

    public void CloseFocusedPane()
    {
        if (_activeTab is null) return;
        var tab = _activeTab;
        if (tab.FocusedPane.Parent is null)
        {
            CloseTab(tab);
            return;
        }

        if (tab.RootPane.TryCloseLeaf(tab.FocusedPane, out PaneNode? promotedRoot))
        {
            if (promotedRoot is not null)
                tab.RootPane = promotedRoot;
            tab.FocusedPane = tab.RootPane.GetLeaves().First();
            RebuildWorkspaceVisual();
            UpdateActivePaneDimensions();
        }
    }

    public void ApplyThemeAndAppearance()
    {
        var theme = ThemeCatalog.ResolveTheme(_settings);
        if (Application.Current is not null)
            Application.Current.RequestedThemeVariant = theme.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;

        byte bgAlpha = (byte)Math.Clamp((int)(_settings.BackgroundOpacity * 255), 50, 255);
        var bg = Color.Parse(theme.BackgroundHex);
        RootBorder.Background = new SolidColorBrush(Color.FromArgb(bgAlpha, bg.R, bg.G, bg.B));
        RootBorder.BorderBrush = Brush.Parse(theme.BorderHex);

        ChromeBar.Background = Brush.Parse(theme.ChromeHex);
        ChromeBar.BorderBrush = Brush.Parse(theme.BorderHex);
        SearchBar.Background = Brush.Parse(theme.SurfaceHex);
        SearchBar.BorderBrush = Brush.Parse(theme.BorderHex);
        PaletteOverlay.Background = Brush.Parse(theme.SurfaceHex);
        PaletteOverlay.BorderBrush = Brush.Parse(theme.AccentHex);
        CommandAssistBar.IsVisible = _settings.EnableCommandSuggestions;
        CommandAssistBar.Background = Brush.Parse(theme.ChromeHex);
        CommandAssistBar.BorderBrush = Brush.Parse(theme.BorderHex);
        StatusBar.Background = Brush.Parse(theme.ChromeHex);
        StatusBar.BorderBrush = Brush.Parse(theme.BorderHex);

        foreach (var tab in _tabs)
        {
            foreach (var leaf in tab.RootPane.GetLeaves())
                leaf.TerminalView?.ApplySettings(_settings);
        }

        RebuildTabsStrip();
    }

    private void RefreshToolbarVisibility()
    {
        var vis = new HashSet<string>(_settings.VisibleToolbarItems ?? [], StringComparer.OrdinalIgnoreCase);
        BtnSearch.IsVisible = vis.Count == 0 || vis.Contains("Search");
        BtnPalette.IsVisible = vis.Count == 0 || vis.Contains("Palette");
        BtnSplitV.IsVisible = vis.Count == 0 || vis.Contains("SplitV");
        BtnSplitH.IsVisible = vis.Count == 0 || vis.Contains("SplitH");
        BtnNewWindow.IsVisible = vis.Count == 0 || vis.Contains("NewWindow");
        BtnSettings.IsVisible = vis.Count == 0 || vis.Contains("Settings");
        BtnAbout.IsVisible = vis.Count == 0 || vis.Contains("About");
    }

    private void WirePaneControl(PaneNode leaf)
    {
        if (leaf.TerminalView is not { } view) return;
        view.ConfirmPasteAsync = ConfirmSecurityPasteAsync;
        view.RequestSplitHorizontal += (_, _) => SplitActivePane(PaneSplitDirection.Horizontal);
        view.RequestSplitVertical += (_, _) => SplitActivePane(PaneSplitDirection.Vertical);
        view.RequestExportTranscript += (_, _) => _ = ExportActiveTranscriptAsync();
        view.StatusInfoChanged += (_, msg) => Dispatcher.UIThread.Post(() => StatusMessageText.Text = msg);
    }

    private async Task<bool> ConfirmSecurityPasteAsync(string warningMessage)
    {
        bool approved = false;
        var dlg = new Window
        {
            Title = "تحذير أمان الحافظة — H-Terminal",
            Width = 480,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        var yesBtn = new Button { Content = "متابعة اللصق", Padding = new Thickness(12, 6) };
        var noBtn = new Button { Content = "إلغاء", Padding = new Thickness(12, 6) };
        yesBtn.Click += (_, _) => { approved = true; dlg.Close(); };
        noBtn.Click += (_, _) => { approved = false; dlg.Close(); };

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = warningMessage, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { noBtn, yesBtn }
                }
            }
        };

        await dlg.ShowDialog(this);
        return approved;
    }

    private void RebuildTabsStrip()
    {
        TabsPanel.Children.Clear();
        var theme = ThemeCatalog.ResolveTheme(_settings);

        foreach (var tab in _tabs)
        {
            bool isActive = tab == _activeTab;
            var border = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 4),
                Background = isActive ? Brush.Parse(theme.SurfaceHex) : Brushes.Transparent,
                BorderBrush = isActive ? Brush.Parse(theme.AccentHex) : Brush.Parse(theme.BorderHex),
                BorderThickness = new Thickness(0, 0, 0, isActive ? 3 : 0),
                Cursor = new Cursor(StandardCursorType.Hand)
            };

            string pinPrefix = tab.IsPinned ? "📌 " : string.Empty;
            var label = new TextBlock
            {
                Text = pinPrefix + tab.Title,
                FontSize = 12.5,
                Foreground = Brush.Parse(isActive ? theme.ForegroundHex : theme.MutedForegroundHex),
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 175,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var closeBtn = new Button
            {
                Content = "✕",
                Padding = new Thickness(4, 0),
                FontSize = 11,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(6, 0, 0, 0)
            };
            closeBtn.Click += (_, e) => { e.Handled = true; CloseTab(tab); };

            border.Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { label, closeBtn }
            };

            border.PointerPressed += (_, e) =>
            {
                var pt = e.GetPosition(TabsPanel);
                _dragSourceTab = tab;
                _dragStartPoint = pt;
                SelectTab(tab);
            };
            border.PointerMoved += (_, e) =>
            {
                if (_dragSourceTab == tab && e.GetCurrentPoint(TabsPanel).Properties.IsLeftButtonPressed)
                {
                    var nowPt = e.GetPosition(TabsPanel);
                    if (Math.Abs(nowPt.X - _dragStartPoint.X) > 38)
                    {
                        int cur = _tabs.IndexOf(tab);
                        int target = nowPt.X > _dragStartPoint.X ? cur + 1 : cur - 1;
                        if (target >= 0 && target < _tabs.Count)
                        {
                            (_tabs[cur], _tabs[target]) = (_tabs[target], _tabs[cur]);
                            _dragStartPoint = nowPt;
                            RebuildTabsStrip();
                        }
                    }
                }
            };
            border.PointerReleased += (_, _) => _dragSourceTab = null;

            border.ContextMenu = BuildTabContextMenu(tab);
            TabsPanel.Children.Add(border);
        }
    }

    private ContextMenu BuildTabContextMenu(LinuxTabItemModel tab)
    {
        var pin = new MenuItem { Header = tab.IsPinned ? "إلغاء التثبيت" : "تثبيت التبويب" };
        pin.Click += (_, _) => { tab.IsPinned = !tab.IsPinned; RebuildTabsStrip(); };

        var rename = new MenuItem { Header = "إعادة تسمية التبويب..." };
        rename.Click += (_, _) => _ = RenameTabAsync(tab);

        var dup = new MenuItem { Header = "تكرار التبويب" };
        dup.Click += (_, _) =>
        {
            var p = ResolveProfileById(tab.FocusedPane.ProfileId);
            OpenNewTab(p);
        };

        var close = new MenuItem { Header = "إغلاق التبويب" };
        close.Click += (_, _) => CloseTab(tab);

        return new ContextMenu { Items = { rename, pin, dup, new Separator(), close } };
    }

    private async Task RenameTabAsync(LinuxTabItemModel tab)
    {
        var dlg = new Window
        {
            Title = "إعادة تسمية التبويب",
            Width = 360,
            Height = 140,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        var box = new TextBox { Text = tab.Title };
        var ok = new Button { Content = "موافق", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 5) };
        ok.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(box.Text))
                tab.Title = box.Text.Trim();
            RebuildTabsStrip();
            dlg.Close();
        };

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(14),
            Spacing = 10,
            Children = { box, ok }
        };
        await dlg.ShowDialog(this);
    }

    private static void DetachChildrenRecursively(Control control)
    {
        if (control is Border b)
        {
            var child = b.Child;
            b.Child = null;
            if (child is not null)
                DetachChildrenRecursively(child);
        }
        else if (control is Panel panel)
        {
            foreach (var child in panel.Children.ToList())
                DetachChildrenRecursively(child);
            panel.Children.Clear();
        }
    }

    private void RebuildWorkspaceVisual()
    {
        foreach (var child in WorkspaceHost.Children.ToList())
            DetachChildrenRecursively(child);
        WorkspaceHost.Children.Clear();
        if (_activeTab is null)
            return;

        WorkspaceHost.Children.Add(BuildPaneElement(_activeTab.RootPane, _activeTab.FocusedPane));
    }

    private Control BuildPaneElement(PaneNode node, PaneNode focused)
    {
        var theme = ThemeCatalog.ResolveTheme(_settings);
        if (node.IsLeaf)
        {
            bool multi = (_activeTab?.RootPane.GetLeaves().Count() ?? 1) > 1;
            var border = new Border
            {
                BorderThickness = new Thickness(multi ? 1.5 : 0),
                BorderBrush = node == focused ? Brush.Parse(theme.AccentHex) : Brush.Parse(theme.BorderHex),
                Child = node.TerminalView
            };
            return border;
        }

        var grid = new Grid();
        double r1 = Math.Clamp(node.SplitRatio, 0.15, 0.85);
        double r2 = 1.0 - r1;

        if (node.SplitDirection == PaneSplitDirection.Horizontal)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(r1, GridUnitType.Star));
            grid.ColumnDefinitions.Add(new ColumnDefinition(3, GridUnitType.Pixel));
            grid.ColumnDefinitions.Add(new ColumnDefinition(r2, GridUnitType.Star));

            var first = BuildPaneElement(node.FirstChild!, focused);
            var splitter = new GridSplitter
            {
                ResizeDirection = GridResizeDirection.Columns,
                Background = Brush.Parse(theme.BorderHex)
            };
            var second = BuildPaneElement(node.SecondChild!, focused);

            Grid.SetColumn(first, 0);
            Grid.SetColumn(splitter, 1);
            Grid.SetColumn(second, 2);
            grid.Children.Add(first);
            grid.Children.Add(splitter);
            grid.Children.Add(second);
            splitter.DragCompleted += (_, _) =>
            {
                double a = first.Bounds.Width, b = second.Bounds.Width;
                if (node.SplitDirection != PaneSplitDirection.Horizontal)
                    (a, b) = (first.Bounds.Height, second.Bounds.Height);
                if (a + b > 0) node.SplitRatio = Math.Clamp(a / (a + b), 0.15, 0.85);
            };
        }
        else
        {
            grid.RowDefinitions.Add(new RowDefinition(r1, GridUnitType.Star));
            grid.RowDefinitions.Add(new RowDefinition(3, GridUnitType.Pixel));
            grid.RowDefinitions.Add(new RowDefinition(r2, GridUnitType.Star));

            var first = BuildPaneElement(node.FirstChild!, focused);
            var splitter = new GridSplitter
            {
                ResizeDirection = GridResizeDirection.Rows,
                Background = Brush.Parse(theme.BorderHex)
            };
            var second = BuildPaneElement(node.SecondChild!, focused);

            Grid.SetRow(first, 0);
            Grid.SetRow(splitter, 1);
            Grid.SetRow(second, 2);
            grid.Children.Add(first);
            grid.Children.Add(splitter);
            grid.Children.Add(second);
            splitter.DragCompleted += (_, _) =>
            {
                double a = first.Bounds.Width, b = second.Bounds.Width;
                if (node.SplitDirection != PaneSplitDirection.Horizontal)
                    (a, b) = (first.Bounds.Height, second.Bounds.Height);
                if (a + b > 0) node.SplitRatio = Math.Clamp(a / (a + b), 0.15, 0.85);
            };
        }

        return grid;
    }

    private void OnPaneFocused(PaneNode node)
    {
        if (_activeTab is null || _activeTab.FocusedPane == node)
            return;
        _activeTab.FocusedPane = node;
        RebuildWorkspaceVisual();
        UpdateActivePaneDimensions();
    }

    private void OnCommandSubmitted(string cmd)
    {
        string profileId = _activeTab?.FocusedPane.ProfileId ?? _settings.DefaultProfileId;
        _historyService.RecordCommand(cmd, profileId);
        RefreshHistorySuggestions(string.Empty);
    }

    private void RefreshHistorySuggestions(string prefix)
    {
        SuggestionsPanel.Children.Clear();
        CommandAssistBar.IsVisible = _settings.EnableCommandSuggestions;
        if (!_settings.EnableCommandSuggestions)
        {
            CommandAssistBar.IsVisible = false;
            return;
        }

        var suggestions = string.IsNullOrWhiteSpace(prefix) ? Array.Empty<string>() : _historyService.GetSuggestions(prefix, 6);
        if (suggestions.Count == 0) return;

        CommandAssistBar.IsVisible = true;
        foreach (string s in suggestions)
        {
            var btn = new Button
            {
                Content = s,
                FontSize = 11.5,
                Padding = new Thickness(7, 2)
            };
            btn.Click += (_, _) =>
            {
                CommandDraft.Text = s;
                CommandDraft.CaretIndex = s.Length;
                CommandDraft.Focus();
            };
            SuggestionsPanel.Children.Add(btn);
        }
    }

    private void UpdatePlatformStatus()
    {
        var cap = PtyBackendRegistry.Capabilities?.GetReport();
        PlatformStatusText.Text = cap is null
            ? $"{RuntimeInformation.OSDescription} | {RuntimeInformation.OSArchitecture}"
            : $"{cap.ReleaseName} | {cap.DesktopEnvironment} ({cap.DisplayServer}) | {cap.Architecture}";
        VersionStatusText.Text = $"{AppMetadata.ProductName} v{AppMetadata.GetVersionString()}";
    }

    private void UpdateActivePaneDimensions()
    {
        var view = _activeTab?.FocusedPane.TerminalView;
        if (view is null) return;
        DimensionsStatusText.Text = $"{view.CurrentColumns}×{view.CurrentRows} | {view.ActiveFontSize:0}pt";
    }

    private TerminalProfile ResolveProfileById(string? id) =>
        _profiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? _profileService.GetDefaultProfile(_settings);

    private void BuildPaletteCommands()
    {
        _paletteCommands.Clear();
        _paletteCommands.Add(("مسح سجل الأوامر المحلي", () =>
        {
            _historyService.Clear();
            SuggestionsPanel.Children.Clear();
        }));
        _paletteCommands.Add(("تبويب جديد (Ctrl+Shift+T)", () => OpenNewTab(_profileService.GetDefaultProfile(_settings))));
        _paletteCommands.Add(("نافذة جديدة (Ctrl+Shift+N)", OpenAdditionalWindow));
        _paletteCommands.Add(("تقسيم عمودي (Alt+Shift+D)", () => SplitActivePane(PaneSplitDirection.Horizontal)));
        _paletteCommands.Add(("تقسيم أفقي (Alt+Shift+E)", () => SplitActivePane(PaneSplitDirection.Vertical)));
        _paletteCommands.Add(("إغلاق اللوحة النشطة (Ctrl+Shift+W)", CloseFocusedPane));
        _paletteCommands.Add(("بحث في المحطة (Ctrl+F)", ToggleSearchBar));
        _paletteCommands.Add(("تكبير الخط (Ctrl+=)", () => _activeTab?.FocusedPane.TerminalView?.AdjustZoom(1)));
        _paletteCommands.Add(("تصغير الخط (Ctrl+-)", () => _activeTab?.FocusedPane.TerminalView?.AdjustZoom(-1)));
        _paletteCommands.Add(("إعادة ضبط الخط (Ctrl+0)", () => _activeTab?.FocusedPane.TerminalView?.ResetZoom()));
        _paletteCommands.Add(("ملء الشاشة (F11)", ToggleFullscreen));
        _paletteCommands.Add(("تصدير المخرجات (TXT / Markdown / HTML)", () => _ = ExportActiveTranscriptAsync()));
        _paletteCommands.Add(("الإعدادات والملفات (Ctrl+,)", OpenSettingsDialog));
        _paletteCommands.Add(("حول H-Terminal", OpenAboutDialog));

        foreach (var theme in ThemeCatalog.BuiltInThemes.Concat(_settings.CustomThemes))
        {
            var t = theme;
            _paletteCommands.Add(($"تبديل السمة: {t.Name}", () =>
            {
                _settings.ActiveThemeId = t.Id;
                _settingsService.Save(_settings);
                ApplyThemeAndAppearance();
            }));
        }

        foreach (var p in _profiles)
        {
            var prof = p;
            _paletteCommands.Add(($"تشغيل Shell: {prof.Name}", () => OpenNewTab(prof)));
        }

        foreach (var cmd in _pluginManager.Commands)
        {
            var c = cmd;
            _paletteCommands.Add(($"\u2699 إضافة: {c.DisplayName}", () => c.Execute(this)));
        }
    }

    private void SetupDragDropPaste()
    {
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            var files = e.DataTransfer.TryGetFiles();
            if (files is null || files.Length == 0) return;

            if (files.Any(f => !f.Path.IsFile || f.Path.LocalPath.Any(char.IsControl))) return;
            var quoted = files.Select(f =>
            {
                string p = f.Path.LocalPath;
                return $"'{p.Replace("'", "'\\''")}'";
            });
            string payload = string.Join(" ", quoted) + " ";
            _ = _activeTab?.FocusedPane.Session?.SendPasteAsync(payload);
        });
    }

    private void MainWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        var mods = e.KeyModifiers;
        if (mods == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            switch (e.Key)
            {
                case Key.P:
                    ToggleCommandPalette();
                    e.Handled = true;
                    return;
                case Key.T:
                    OpenNewTab(_profileService.GetDefaultProfile(_settings));
                    e.Handled = true;
                    return;
                case Key.W:
                    CloseFocusedPane();
                    e.Handled = true;
                    return;
                case Key.N:
                    OpenAdditionalWindow();
                    e.Handled = true;
                    return;
            }
        }
        else if (mods == (KeyModifiers.Alt | KeyModifiers.Shift))
        {
            if (e.Key == Key.D) { SplitActivePane(PaneSplitDirection.Horizontal); e.Handled = true; return; }
            if (e.Key == Key.E) { SplitActivePane(PaneSplitDirection.Vertical); e.Handled = true; return; }
        }
        else if (mods == KeyModifiers.Control)
        {
            if (e.Key == Key.F) { ToggleSearchBar(); e.Handled = true; return; }
            if (e.Key == Key.OemComma) { OpenSettingsDialog(); e.Handled = true; return; }
            if (e.Key == Key.OemPlus || e.Key == Key.Add) { _activeTab?.FocusedPane.TerminalView?.AdjustZoom(1); UpdateActivePaneDimensions(); e.Handled = true; return; }
            if (e.Key == Key.OemMinus || e.Key == Key.Subtract) { _activeTab?.FocusedPane.TerminalView?.AdjustZoom(-1); UpdateActivePaneDimensions(); e.Handled = true; return; }
            if (e.Key == Key.D0) { _activeTab?.FocusedPane.TerminalView?.ResetZoom(); UpdateActivePaneDimensions(); e.Handled = true; return; }
            if (e.Key == Key.Tab && _tabs.Count > 1)
            {
                int next = (_tabs.IndexOf(_activeTab!) + 1) % _tabs.Count;
                SelectTab(_tabs[next]);
                e.Handled = true;
                return;
            }
        }
        else if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (PaletteOverlay.IsVisible) { PaletteOverlay.IsVisible = false; e.Handled = true; }
            else if (SearchBar.IsVisible) { CloseSearchBar(); e.Handled = true; }
        }
    }

    private void ToggleFullscreen()
    {
        WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
    }

    private void ToggleSearchBar()
    {
        SearchBar.IsVisible = !SearchBar.IsVisible;
        if (SearchBar.IsVisible)
            Dispatcher.UIThread.Post(() => SearchInputBox.Focus(), DispatcherPriority.Input);
        else
            CloseSearchBar();
    }

    private void CloseSearchBar()
    {
        SearchBar.IsVisible = false;
        _activeTab?.FocusedPane.TerminalView?.SetSearchQuery(string.Empty);
        SearchCountText.Text = "0/0";
        _activeTab?.FocusedPane.TerminalView?.Focus();
    }

    private void ToggleCommandPalette()
    {
        BuildPaletteCommands();
        PaletteOverlay.IsVisible = !PaletteOverlay.IsVisible;
        if (PaletteOverlay.IsVisible)
        {
            PaletteFilterBox.Text = string.Empty;
            UpdatePaletteItems(string.Empty);
            Dispatcher.UIThread.Post(() => PaletteFilterBox.Focus(), DispatcherPriority.Input);
        }
    }

    private void UpdatePaletteItems(string filter)
    {
        var matches = string.IsNullOrWhiteSpace(filter)
            ? _paletteCommands
            : _paletteCommands.Where(c => c.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

        PaletteCommandsList.ItemsSource = matches.Select(m => m.Label).ToList();
        PaletteCommandsList.Tag = matches;
        if (matches.Count > 0)
            PaletteCommandsList.SelectedIndex = 0;
    }

    private void ExecuteSelectedPaletteItem()
    {
        if (PaletteCommandsList.Tag is List<(string Label, Action Execute)> list &&
            PaletteCommandsList.SelectedIndex >= 0 &&
            PaletteCommandsList.SelectedIndex < list.Count)
        {
            var action = list[PaletteCommandsList.SelectedIndex].Execute;
            PaletteOverlay.IsVisible = false;
            action();
        }
    }

    private async Task ExportActiveTranscriptAsync()
    {
        var session = _activeTab?.FocusedPane.Session;
        if (session is null) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "تصدير سجل الطرفية",
            SuggestedFileName = $"hterminal-transcript-{DateTime.Now:yyyyMMdd-HHmmss}.md",
            FileTypeChoices =
            [
                new FilePickerFileType("Markdown") { Patterns = ["*.md"] },
                new FilePickerFileType("Plain Text") { Patterns = ["*.txt"] },
                new FilePickerFileType("HTML") { Patterns = ["*.html"] }
            ]
        });

        if (file is null) return;
        string dump = session.ReadState(s => s.ActiveBuffer.DumpAllLogicalText());
        string path = file.Path.LocalPath;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        var theme = ThemeCatalog.ResolveTheme(_settings);

        if (ext is ".html" or ".htm")
        {
            ExportService.ExportAsHtml(dump, _activeTab?.Title ?? "H-Terminal", theme.BackgroundHex, theme.ForegroundHex, path);
        }
        else if (ext == ".md")
        {
            string md = $"# {_activeTab?.Title ?? "H-Terminal"}\n\n```text\n{dump}\n```\n";
            await File.WriteAllTextAsync(path, md);
        }
        else
        {
            ExportService.ExportAsText(dump, path);
        }
        StatusMessageText.Text = $"تم تصدير المخرجات إلى {Path.GetFileName(path)}";
    }

    private void OpenAdditionalWindow()
    {
        var win = new MainWindow(_ptyFactoryOverride) { _additional = true };
        win.Show();
    }

    private async void OpenSettingsDialog()
    {
        var dlg = new SettingsWindow(_settings, _settingsService, _profileService, _pluginManager);
        await dlg.ShowDialog(this);
        if (dlg.Saved)
        {
            _settings = _settingsService.Load();
            _profiles = _profileService.BuildEffectiveProfiles(_settings);
            BuildPaletteCommands();
            ApplyThemeAndAppearance();
            RefreshToolbarVisibility();
        }
    }

    private async void OpenAboutDialog()
    {
        var about = new AboutWindow();
        await about.ShowDialog(this);
    }

    private void ProfileDropdownButton_Click(object? sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var prof in _profiles)
        {
            var p = prof;
            var item = new MenuItem { Header = $"{p.IconGlyph}  {p.Name}" };
            item.Click += (_, _) => OpenNewTab(p);
            menu.Items.Add(item);
        }
        menu.Open(ProfileDropdownButton);
    }

    private void NewTabButton_Click(object? sender, RoutedEventArgs e) => OpenNewTab(_profileService.GetDefaultProfile(_settings));
    private void ToggleSearch_Click(object? sender, RoutedEventArgs e) => ToggleSearchBar();
    private void TogglePalette_Click(object? sender, RoutedEventArgs e) => ToggleCommandPalette();
    private void SplitVertical_Click(object? sender, RoutedEventArgs e) => SplitActivePane(PaneSplitDirection.Vertical);
    private void SplitHorizontal_Click(object? sender, RoutedEventArgs e) => SplitActivePane(PaneSplitDirection.Horizontal);
    private void NewWindow_Click(object? sender, RoutedEventArgs e) => OpenAdditionalWindow();
    private void OpenSettings_Click(object? sender, RoutedEventArgs e) => OpenSettingsDialog();
    private void OpenAbout_Click(object? sender, RoutedEventArgs e) => OpenAboutDialog();

    private void SearchInputBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        var view = _activeTab?.FocusedPane.TerminalView;
        if (view is null) return;
        view.SetSearchQuery(SearchInputBox.Text ?? string.Empty);
        SearchCountText.Text = view.SearchMatchCount > 0 ? $"1/{view.SearchMatchCount}" : "0/0";
    }

    private void SearchInputBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter || e.Key == Key.Return)
            SearchNext_Click(sender, e);
        else if (e.Key == Key.Escape)
            CloseSearchBar();
    }

    private void SearchPrev_Click(object? sender, RoutedEventArgs e)
    {
        if (_activeTab?.FocusedPane.TerminalView is { } v)
        {
            var (cur, tot) = v.StepSearchMatch(-1);
            SearchCountText.Text = $"{cur}/{tot}";
        }
    }

    private void SearchNext_Click(object? sender, RoutedEventArgs e)
    {
        if (_activeTab?.FocusedPane.TerminalView is { } v)
        {
            var (cur, tot) = v.StepSearchMatch(1);
            SearchCountText.Text = $"{cur}/{tot}";
        }
    }

    private void CloseSearch_Click(object? sender, RoutedEventArgs e) => CloseSearchBar();
    private void PaletteFilterBox_TextChanged(object? sender, TextChangedEventArgs e) => UpdatePaletteItems(PaletteFilterBox.Text ?? string.Empty);
    private void PaletteFilterBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter || e.Key == Key.Return) ExecuteSelectedPaletteItem();
        else if (e.Key == Key.Down && PaletteCommandsList.ItemCount > 0) PaletteCommandsList.Focus();
    }
    private void PaletteCommandsList_DoubleTapped(object? sender, TappedEventArgs e) => ExecuteSelectedPaletteItem();
    private void PaletteCommandsList_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter || e.Key == Key.Return) ExecuteSelectedPaletteItem();
    }

    private void MainWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (_ptyFactoryOverride is null && _settings.RestoreSessionsOnStartup && _tabs.Count > 0)
        {
            var snap = new SavedSessionSnapshot
            {
                ActiveTabIndex = _activeTab is null ? 0 : Math.Max(0, _tabs.IndexOf(_activeTab)),
                Tabs = _tabs.Select(t => new SavedTabState
                {
                    ProfileId = t.FocusedPane.ProfileId ?? _settings.DefaultProfileId,
                    Title = t.Title,
                    IsPinned = t.IsPinned,
                    RootPane = t.RootPane.ToSaveNode()
                }).ToList()
            };
            _sessionRestoreService.SaveWindow(snap);
        }

        foreach (var tab in _tabs)
            tab.RootPane.Dispose();
        _tabs.Clear();
    }

    // IPluginContext
    public void SendTextToActiveSession(string text)
    {
        if (_activeTab?.FocusedPane.Session is { } sess)
            _ = sess.SendTextAsync(text);
    }

    public void ShowNotification(string title, string message)
    {
        Dispatcher.UIThread.Post(() => StatusMessageText.Text = $"[{title}] {message}");
    }

    public PlatformCapabilityReport? GetPlatformCapabilities() => PtyBackendRegistry.Capabilities?.GetReport();
}
