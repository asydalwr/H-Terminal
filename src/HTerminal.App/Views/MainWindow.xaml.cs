// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using HTerminal.App.Controls;
using HTerminal.App.Models;
using HTerminal.Configuration;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;
using HTerminal.Diagnostics;
using HTerminal.Platform.Windows;
using HTerminal.Plugins;
using HTerminal.Rendering;
using HTerminal.Services;

namespace HTerminal.App.Views;

public partial class MainWindow : Window, IPluginContext
{
    private readonly SettingsService _settingsService = new();
    private readonly HistoryService _historyService = new();
    private readonly SessionRestoreService _sessionRestoreService = new();
    private readonly ProfileService _profileService = new();
    private readonly PluginManager _pluginManager = new();

    private AppSettings _settings;
    private List<TerminalProfile> _profiles = [];
    private readonly List<TabItemModel> _tabs = [];
    private TabItemModel? _activeTab;
    private TabItemModel? _draggedTab;

    private readonly List<(string Label, Action Execute)> _paletteCommands = [];
    private readonly bool _isSecondaryWindow;

    public MainWindow() : this(isSecondaryWindow: false) { }

    public MainWindow(bool isSecondaryWindow)
    {
        _isSecondaryWindow = isSecondaryWindow;
        InitializeComponent();
        LoadBrandAssetsSafe();
        _settings = _settingsService.Load();
        _profiles = _profileService.BuildEffectiveProfiles(_settings);
        _pluginManager.LoadBuiltInAndLocalPlugins(this, trustedSha256Hashes: _settings.TrustedPluginHashes);

        BuildPaletteCommands();
        Loaded += MainWindow_Loaded;
        StateChanged += (_, _) =>
        {
            if (MaxRestoreIcon is not null)
            {
                MaxRestoreIcon.Data = WindowState == WindowState.Maximized
                    ? Geometry.Parse("M7,5 L19,5 L19,17 M5,8 L16,8 L16,19 L5,19 Z")
                    : Geometry.Parse("M5,5 L19,5 L19,19 L5,19 Z");
            }
        };
    }

    private void LoadBrandAssetsSafe()
    {
        try
        {
            if (UriParser.IsKnownScheme("pack"))
            {
                Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/h-terminal.ico"));
                ChromeBrandImage.Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/h-terminal-256.png"));
            }
        }
        catch { }
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        ApplyThemeAndBackdrop();
        RefreshToolbarVisibility();
        UpdateOsStatus();

        bool restored = false;
        if (_settings.RestoreSessionsOnStartup && !_isSecondaryWindow)
        {
            var snap = _sessionRestoreService.Load();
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
                                id => _profiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
                                      ?? _profileService.GetDefaultProfile(_settings),
                                _settings,
                                OnViewportFocused,
                                OnCommandSubmitted);
                            OpenTabFromRoot(root, string.IsNullOrWhiteSpace(saved.Title) ? "H-Terminal" : saved.Title);
                        }
                        else
                        {
                            var profile = _profiles.FirstOrDefault(p => string.Equals(p.Id, saved.ProfileId, StringComparison.OrdinalIgnoreCase))
                                          ?? _profileService.GetDefaultProfile(_settings);
                            OpenNewTab(profile, saved.Title, saved.WorkingDirectory);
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
            }
        }

        if (!restored)
            OpenNewTab(_profileService.GetDefaultProfile(_settings));
    }

    private void ApplyThemeAndBackdrop()
    {
        var theme = ThemeCatalog.ResolveTheme(_settings);
        UpdateDynamicResourceBrush("ThemeBackgroundBrush", theme.BackgroundHex);
        UpdateDynamicResourceBrush("ThemeSurfaceBrush", theme.SurfaceHex);
        UpdateDynamicResourceBrush("ThemeChromeBrush", theme.ChromeHex);
        UpdateDynamicResourceBrush("ThemeForegroundBrush", theme.ForegroundHex);
        UpdateDynamicResourceBrush("ThemeMutedBrush", theme.MutedForegroundHex);
        UpdateDynamicResourceBrush("ThemeAccentBrush", theme.AccentHex);
        UpdateDynamicResourceBrush("ThemeBorderBrush", theme.BorderHex);

        var hoverColor = theme.IsDark ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0);
        var pressedColor = theme.IsDark ? Color.FromArgb(56, 255, 255, 255) : Color.FromArgb(44, 0, 0, 0);
        Application.Current.Resources["ThemeHoverBrush"] = CreateFrozenBrush(hoverColor);
        Application.Current.Resources["ThemePressedBrush"] = CreateFrozenBrush(pressedColor);

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            DwmBackdropHelper.ApplyWindowStyle(hwnd, theme.IsDark, _settings.Backdrop);
        }

        foreach (var tab in _tabs)
        {
            foreach (var leaf in tab.RootPane.EnumerateLeaves())
                leaf.Viewport?.ApplySettings(_settings);
        }

        StatusArabicText.Text = _settings.EnableArabicShaping && _settings.EnableBidiLayout
            ? "العربية: DirectWrite + Bidi مفعّل"
            : "العربية: وضع مخصص";
        StatusZoomText.Text = $"الخط: {_settings.FontSize:0}pt";
        RebuildTabsBar();
        RebuildWorkspaceVisual();
    }

    private static void UpdateDynamicResourceBrush(string key, string hex)
    {
        var c = TerminalColor.FromHex(hex);
        Application.Current.Resources[key] = CreateFrozenBrush(Color.FromRgb(c.R, c.G, c.B));
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private void UpdateOsStatus()
    {
        var caps = WindowsVersionCompatibility.Current;
        string mode = caps.SupportsConPty ? "ConPTY" : "Pipe Fallback";
        StatusOsText.Text = $"{caps.FriendlyReleaseName} ({caps.Architecture}) • {mode}";
    }

    private void OpenNewTab(TerminalProfile profile, string? customTitle = null, string? workingDirOverride = null)
    {
        var leaf = PaneNode.CreateLeaf(
            profile,
            _settings,
            OnViewportFocused,
            OnCommandSubmitted,
            workingDirOverride);

        OpenTabFromRoot(leaf, customTitle ?? profile.Name);
    }

    private void OpenTabFromRoot(PaneNode rootPane, string title)
    {
        var tab = new TabItemModel(title, rootPane);
        foreach (var leaf in rootPane.EnumerateLeaves())
            WireLeafSessionEvents(tab, leaf);

        _tabs.Add(tab);
        SelectTab(tab);
    }

    private void WireLeafSessionEvents(TabItemModel tab, PaneNode leaf)
    {
        if (leaf.Session is null) return;
        string baseName = leaf.Profile?.Name ?? "H-Terminal";

        leaf.Session.TitleChanged += (_, newTitle) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(tab.ActivePane, leaf))
                {
                    tab.Title = string.IsNullOrWhiteSpace(newTitle) ? baseName : newTitle;
                    RebuildTabsBar();
                }
            });
        };

        leaf.Session.WorkingDirectoryChanged += (_, cwd) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(_activeTab, tab) && ReferenceEquals(tab.ActivePane, leaf))
                    StatusCwdText.Text = cwd;
            });
        };

        leaf.Session.SessionExited += (_, code) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(_activeTab, tab) && ReferenceEquals(tab.ActivePane, leaf))
                    StatusProfileText.Text = $"{baseName} (انتهت: {code})";
            });
        };

        if (leaf.Viewport is not null)
        {
            leaf.Viewport.StatusInfoChanged += (_, gridText) =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (ReferenceEquals(_activeTab, tab) && ReferenceEquals(tab.ActivePane, leaf))
                        StatusGridText.Text = gridText;
                });
            };
        }
    }

    private void OnViewportFocused(TerminalViewportControl vp)
    {
        if (_activeTab is null) return;
        var leaf = _activeTab.RootPane.FindLeafByViewport(vp);
        if (leaf is null) return;

        _activeTab.ActivePane = leaf;
        var theme = ThemeCatalog.ResolveTheme(_settings);
        SplitPaneHost.UpdateFocusBorders(
            WorkspaceHost.Content as UIElement,
            _activeTab.ActivePane,
            ParseBrush(theme.AccentHex),
            ParseBrush(theme.BorderHex));
        UpdateActiveStatus();
    }

    private void OnCommandSubmitted(string cmd, TerminalProfile prof)
    {
        _historyService.RecordCommand(cmd, prof.Id);
    }

    private void SelectTab(TabItemModel tab)
    {
        bool changed = !ReferenceEquals(_activeTab, tab);
        _activeTab = tab;
        RebuildTabsBar();
        if (changed || WorkspaceHost.Content is null)
            RebuildWorkspaceVisual();
        UpdateActiveStatus();
        tab.ActivePane.Viewport?.Focus();
    }

    private void CycleTab(int delta)
    {
        if (_tabs.Count <= 1 || _activeTab is null) return;
        int idx = _tabs.IndexOf(_activeTab);
        int next = (idx + delta + _tabs.Count) % _tabs.Count;
        SelectTab(_tabs[next]);
    }

    private void CloseTab(TabItemModel tab)
    {
        int idx = _tabs.IndexOf(tab);
        if (idx < 0) return;

        _tabs.RemoveAt(idx);
        tab.Dispose();

        if (_tabs.Count == 0)
        {
            Close();
            return;
        }

        SelectTab(_tabs[Math.Clamp(idx - 1, 0, _tabs.Count - 1)]);
    }

    private void RebuildTabsBar()
    {
        TabsPanel.Children.Clear();
        var theme = ThemeCatalog.ResolveTheme(_settings);
        var activeBg = ParseBrush(theme.SurfaceHex);
        var accent = ParseBrush(theme.AccentHex);
        var fg = ParseBrush(theme.ForegroundHex);

        foreach (var tab in _tabs)
        {
            bool isActive = ReferenceEquals(tab, _activeTab);
            var tabBorder = new Border
            {
                Background = isActive ? activeBg : Brushes.Transparent,
                BorderBrush = isActive ? accent : Brushes.Transparent,
                BorderThickness = isActive ? new Thickness(0, 0, 0, 2) : new Thickness(0),
                CornerRadius = new CornerRadius(6, 6, 0, 0),
                Padding = new Thickness(10, 4, 6, 4),
                Margin = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                AllowDrop = true,
                Tag = tab
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock
            {
                Text = tab.Title,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 160,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var closeBtn = new Button
            {
                Content = "✕",
                FontSize = 10,
                Margin = new Thickness(8, 0, 0, 0),
                Style = (Style)FindResource("FluentIconButton")
            };
            closeBtn.Click += (_, ev) => { ev.Handled = true; CloseTab(tab); };
            row.Children.Add(closeBtn);

            tabBorder.Child = row;
            tabBorder.MouseLeftButtonDown += (_, _) =>
            {
                _draggedTab = tab;
                SelectTab(tab);
            };
            tabBorder.MouseLeftButtonUp += (_, _) => _draggedTab = null;
            tabBorder.MouseDown += (_, ev) =>
            {
                if (ev.ChangedButton == MouseButton.Middle)
                {
                    ev.Handled = true;
                    CloseTab(tab);
                }
            };
            tabBorder.MouseMove += (_, ev) =>
            {
                if (ev.LeftButton == MouseButtonState.Pressed && _draggedTab is not null)
                {
                    try { DragDrop.DoDragDrop(tabBorder, _draggedTab, DragDropEffects.Move); }
                    finally { _draggedTab = null; }
                }
            };
            tabBorder.Drop += (_, ev) =>
            {
                if (ev.Data.GetData(typeof(TabItemModel)) is TabItemModel source && !ReferenceEquals(source, tab))
                {
                    int oldIdx = _tabs.IndexOf(source);
                    int newIdx = _tabs.IndexOf(tab);
                    if (oldIdx >= 0 && newIdx >= 0)
                    {
                        _tabs.RemoveAt(oldIdx);
                        _tabs.Insert(newIdx, source);
                        RebuildTabsBar();
                    }
                }
            };

            tabBorder.ContextMenu = BuildTabContextMenu(tab);
            TabsPanel.Children.Add(tabBorder);
        }
    }

    private ContextMenu BuildTabContextMenu(TabItemModel tab)
    {
        var menu = new ContextMenu();

        var renameItem = new MenuItem { Header = "إعادة تسمية التبويب" };
        renameItem.Click += (_, _) =>
        {
            string? next = PromptSimpleText("إعادة تسمية التبويب", tab.Title);
            if (!string.IsNullOrWhiteSpace(next))
            {
                tab.Title = next;
                RebuildTabsBar();
            }
        };

        var dupItem = new MenuItem { Header = "نسخ التبويب (Duplicate)" };
        dupItem.Click += (_, _) =>
        {
            var prof = tab.ActivePane.Profile ?? _profileService.GetDefaultProfile(_settings);
            OpenNewTab(prof, tab.Title + " (نسخة)", tab.ActivePane.Session?.CurrentWorkingDirectory);
        };

        var splitV = new MenuItem { Header = "تقسيم عمودي (يمين/يسار)" };
        splitV.Click += (_, _) => { SelectTab(tab); SplitActivePane(Orientation.Horizontal); };

        var splitH = new MenuItem { Header = "تقسيم أفقي (أعلى/أسفل)" };
        splitH.Click += (_, _) => { SelectTab(tab); SplitActivePane(Orientation.Vertical); };

        var closeOthers = new MenuItem { Header = "إغلاق التبويبات الأخرى" };
        closeOthers.Click += (_, _) =>
        {
            var toClose = _tabs.Where(t => !ReferenceEquals(t, tab)).ToList();
            foreach (var other in toClose)
            {
                _tabs.Remove(other);
                other.Dispose();
            }
            SelectTab(tab);
        };

        var closeItem = new MenuItem { Header = "إغلاق التبويب" };
        closeItem.Click += (_, _) => CloseTab(tab);

        menu.Items.Add(renameItem);
        menu.Items.Add(dupItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(splitV);
        menu.Items.Add(splitH);
        menu.Items.Add(new Separator());
        menu.Items.Add(closeOthers);
        menu.Items.Add(closeItem);
        return menu;
    }

    private void SplitActivePane(Orientation orientation)
    {
        if (_activeTab is null) return;
        var activeLeaf = _activeTab.ActivePane;
        if (!activeLeaf.IsLeaf)
            activeLeaf = _activeTab.RootPane.EnumerateLeaves().First();

        var profile = activeLeaf.Profile ?? _profileService.GetDefaultProfile(_settings);

        var newLeaf = activeLeaf.Split(
            orientation,
            profile,
            _settings,
            OnViewportFocused,
            OnCommandSubmitted);

        WireLeafSessionEvents(_activeTab, newLeaf);
        _activeTab.ActivePane = newLeaf;
        RebuildWorkspaceVisual();
        UpdateActiveStatus();
        newLeaf.Viewport?.Focus();
    }

    private void CloseActivePane()
    {
        if (_activeTab is null) return;
        var pane = _activeTab.ActivePane;
        if (pane.Parent is null)
        {
            CloseTab(_activeTab);
            return;
        }

        var parent = pane.Parent;
        var sibling = ReferenceEquals(parent.FirstChild, pane) ? parent.SecondChild! : parent.FirstChild!;
        pane.Dispose();

        if (parent.Parent is null)
        {
            sibling.Parent = null;
            _activeTab.RootPane = sibling;
        }
        else
        {
            var grand = parent.Parent;
            sibling.Parent = grand;
            if (ReferenceEquals(grand.FirstChild, parent)) grand.FirstChild = sibling;
            else grand.SecondChild = sibling;
        }

        _activeTab.ActivePane = sibling.EnumerateLeaves().First();
        RebuildWorkspaceVisual();
        UpdateActiveStatus();
        _activeTab.ActivePane.Viewport?.Focus();
    }

    private void RebuildWorkspaceVisual()
    {
        SplitPaneHost.DetachTree(WorkspaceHost.Content as UIElement);
        WorkspaceHost.Content = null;

        if (_activeTab is null)
            return;

        var theme = ThemeCatalog.ResolveTheme(_settings);
        WorkspaceHost.Content = SplitPaneHost.BuildVisualTree(
            _activeTab.RootPane,
            _activeTab.ActivePane,
            ParseBrush(theme.AccentHex),
            ParseBrush(theme.BorderHex));
    }

    private void UpdateActiveStatus()
    {
        if (_activeTab?.ActivePane is { } pane && pane.Viewport is { } vp)
        {
            StatusProfileText.Text = pane.Profile?.Name ?? "Shell";
            StatusGridText.Text = $"{vp.CurrentColumns}×{vp.CurrentRows}";
            StatusCwdText.Text = pane.Session?.CurrentWorkingDirectory ?? pane.Profile?.WorkingDirectory ?? string.Empty;
        }
    }

    private void BuildPaletteCommands()
    {
        _paletteCommands.Clear();
        _paletteCommands.Add(("تبويب جديد (Default Shell)", () => OpenNewTab(_profileService.GetDefaultProfile(_settings))));
        _paletteCommands.Add(("نسخ التبويب الحالي (Duplicate Tab)", () =>
        {
            if (_activeTab is not null)
            {
                var prof = _activeTab.ActivePane.Profile ?? _profileService.GetDefaultProfile(_settings);
                OpenNewTab(prof, _activeTab.Title + " (نسخة)", _activeTab.ActivePane.Session?.CurrentWorkingDirectory);
            }
        }));
        _paletteCommands.Add(("التبويب التالي (Next Tab)", () => CycleTab(1)));
        _paletteCommands.Add(("التبويب السابق (Previous Tab)", () => CycleTab(-1)));
        _paletteCommands.Add(("تقسيم عمودي (Split Vertical)", () => SplitActivePane(Orientation.Horizontal)));
        _paletteCommands.Add(("تقسيم أفقي (Split Horizontal)", () => SplitActivePane(Orientation.Vertical)));
        _paletteCommands.Add(("إغلاق اللوحة النشطة (Close Pane)", CloseActivePane));
        _paletteCommands.Add(("بحث في الطرفية (Find)", ToggleSearch));
        _paletteCommands.Add(("نسخ النص المحدد (Copy)", () => _activeTab?.ActivePane.Viewport?.CopySelectedText()));
        _paletteCommands.Add(("لصق آمن (Paste)", () => _ = _activeTab?.ActivePane.Viewport?.PasteFromClipboardAsync()));
        _paletteCommands.Add(("مسح الشاشة (Clear Terminal)", () => _ = _activeTab?.ActivePane.Session?.SendBytesAsync([0x0C])));
        _paletteCommands.Add(("إرسال Ctrl+C للمقاطعة", () => _ = _activeTab?.ActivePane.Session?.SendCtrlCAsync()));
        _paletteCommands.Add(("إرسال Ctrl+Break للمقاطعة", () => _ = _activeTab?.ActivePane.Session?.SendCtrlBreakAsync()));
        _paletteCommands.Add(("تصدير مخرجات الجلسة (Export TXT/HTML)", ExportActiveSessionOutput));
        _paletteCommands.Add(("إيقاف العملية العالقة (Terminate Process Tree)", () => _activeTab?.ActivePane.Session?.TerminateStuckProcess()));
        _paletteCommands.Add(("مسح سجل الأوامر المحلي (Clear Command History)", () => _historyService.Clear()));
        _paletteCommands.Add(("نافذة جديدة (Ctrl+Shift+N)", OpenAdditionalWindow));
        _paletteCommands.Add(("فتح الإعدادات (Settings)", OpenSettingsDialog));
        _paletteCommands.Add(("حول H-Terminal", OpenAboutDialog));

        foreach (var theme in ThemeCatalog.BuiltInThemes.Concat(_settings.CustomThemes))
        {
            var captured = theme;
            _paletteCommands.Add(($"تغيير السمة إلى: {captured.Name}", () =>
            {
                _settings.ActiveThemeId = captured.Id;
                _settingsService.Save(_settings);
                ApplyThemeAndBackdrop();
            }));
        }

        foreach (var prof in _profiles)
        {
            var captured = prof;
            _paletteCommands.Add(($"فتح Shell جديد: {captured.Name}", () => OpenNewTab(captured)));
        }

        foreach (var pluginCmd in _pluginManager.Commands)
        {
            var cmd = pluginCmd;
            _paletteCommands.Add((cmd.DisplayName, () => cmd.Execute(this)));
        }
    }

    private void RefreshToolbarVisibility()
    {
        var items = _settings.VisibleToolbarItems;
        var vis = items is null || items.Count == 0
            ? new HashSet<string>(["Search", "Palette", "SplitV", "SplitH", "NewWindow", "Settings", "About"], StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(items, StringComparer.OrdinalIgnoreCase);

        BtnToolbarSearch.Visibility = vis.Contains("Search") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarPalette.Visibility = vis.Contains("Palette") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSplitV.Visibility = vis.Contains("SplitV") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSplitH.Visibility = vis.Contains("SplitH") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarNewWindow.Visibility = vis.Contains("NewWindow") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarSettings.Visibility = vis.Contains("Settings") ? Visibility.Visible : Visibility.Collapsed;
        BtnToolbarAbout.Visibility = vis.Contains("About") ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NewTabDefault_Click(object sender, RoutedEventArgs e) =>
        OpenNewTab(_profileService.GetDefaultProfile(_settings));

    private void OpenProfileMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = ProfileDropdownBtn,
            Placement = PlacementMode.Bottom
        };

        foreach (var prof in _profiles)
        {
            var captured = prof;
            string prefix = string.Equals(captured.Id, _settings.DefaultProfileId, StringComparison.OrdinalIgnoreCase) || captured.IsDefault
                ? "★ "
                : "▸ ";
            var item = new MenuItem { Header = prefix + captured.Name };
            item.Click += (_, _) => OpenNewTab(captured);
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        var settingsItem = new MenuItem { Header = "⚙ إدارة ملفات Shell والإعدادات..." };
        settingsItem.Click += (_, _) => OpenSettingsDialog();
        menu.Items.Add(settingsItem);

        menu.IsOpen = true;
    }

    private void SplitVertical_Click(object sender, RoutedEventArgs e) => SplitActivePane(Orientation.Horizontal);
    private void SplitHorizontal_Click(object sender, RoutedEventArgs e) => SplitActivePane(Orientation.Vertical);
    private void NewWindow_Click(object sender, RoutedEventArgs e) => OpenAdditionalWindow();
    private void ToggleSearch_Click(object sender, RoutedEventArgs e) => ToggleSearch();
    private void ToggleCommandPalette_Click(object sender, RoutedEventArgs e) => ToggleCommandPalette();
    private void OpenSettings_Click(object sender, RoutedEventArgs e) => OpenSettingsDialog();
    private void OpenAbout_Click(object sender, RoutedEventArgs e) => OpenAboutDialog();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaxRestoreBtn.Content = WindowState == WindowState.Maximized ? "❐" : "☐";
    }
    private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleSearch()
    {
        SearchBar.Visibility = SearchBar.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (SearchBar.Visibility == Visibility.Visible)
        {
            SearchInput.Focus();
            SearchInput.SelectAll();
        }
        else
        {
            _activeTab?.ActivePane.Viewport?.Focus();
        }
    }

    private void CloseSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBar.Visibility = Visibility.Collapsed;
        _activeTab?.ActivePane.Viewport?.SetSearchQuery(string.Empty);
        _activeTab?.ActivePane.Viewport?.Focus();
    }

    private void SearchInput_TextChanged(object sender, TextChangedEventArgs e) => RunSearchQuery();
    private void SearchCaseCheck_Changed(object sender, RoutedEventArgs e) => RunSearchQuery();

    private void RunSearchQuery()
    {
        if (_activeTab?.ActivePane.Viewport is { } vp)
        {
            vp.SetSearchQuery(SearchInput.Text, SearchCaseCheck.IsChecked == true);
            SearchCountText.Text = vp.SearchMatchCount > 0 ? $"{vp.SearchMatchCount} نتيجة" : "0 / 0";
        }
    }

    private void SearchInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SearchNext_Click(sender, e);
        else if (e.Key == Key.Escape) CloseSearch_Click(sender, e);
    }

    private void SearchPrev_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab?.ActivePane.Viewport is { } vp)
        {
            var (cur, tot) = vp.StepSearchMatch(-1);
            SearchCountText.Text = $"{cur} / {tot}";
        }
    }

    private void SearchNext_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab?.ActivePane.Viewport is { } vp)
        {
            var (cur, tot) = vp.StepSearchMatch(1);
            SearchCountText.Text = $"{cur} / {tot}";
        }
    }

    private void ToggleCommandPalette()
    {
        bool open = CommandPaletteOverlay.Visibility != Visibility.Visible;
        CommandPaletteOverlay.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open)
        {
            PaletteFilterInput.Text = string.Empty;
            RefreshPaletteList(string.Empty);
            PaletteFilterInput.Focus();
        }
        else
        {
            _activeTab?.ActivePane.Viewport?.Focus();
        }
    }

    private void RefreshPaletteList(string filter)
    {
        PaletteList.ItemsSource = _paletteCommands
            .Where(c => string.IsNullOrWhiteSpace(filter) || c.Label.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Label)
            .ToList();
        if (PaletteList.Items.Count > 0) PaletteList.SelectedIndex = 0;
    }

    private void PaletteFilterInput_TextChanged(object sender, TextChangedEventArgs e) =>
        RefreshPaletteList(PaletteFilterInput.Text);

    private void PaletteFilterInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CommandPaletteOverlay.Visibility = Visibility.Collapsed;
            _activeTab?.ActivePane.Viewport?.Focus();
        }
        else if (e.Key == Key.Enter)
        {
            ExecuteSelectedPaletteCommand();
        }
        else if (e.Key == Key.Down && PaletteList.Items.Count > 0)
        {
            PaletteList.SelectedIndex = (PaletteList.SelectedIndex + 1) % PaletteList.Items.Count;
            PaletteList.ScrollIntoView(PaletteList.SelectedItem);
        }
        else if (e.Key == Key.Up && PaletteList.Items.Count > 0)
        {
            PaletteList.SelectedIndex = (PaletteList.SelectedIndex - 1 + PaletteList.Items.Count) % PaletteList.Items.Count;
            PaletteList.ScrollIntoView(PaletteList.SelectedItem);
        }
    }

    private void PaletteList_MouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        ExecuteSelectedPaletteCommand();

    private void ExecuteSelectedPaletteCommand()
    {
        if (PaletteList.SelectedItem is string label)
        {
            var match = _paletteCommands.FirstOrDefault(c => c.Label == label);
            CommandPaletteOverlay.Visibility = Visibility.Collapsed;
            match.Execute?.Invoke();
        }
    }

    private void QuickCommandInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        SuggestionsPanel.Children.Clear();
        if (!_settings.EnableCommandSuggestions) return;

        var suggestions = _historyService.GetSuggestions(QuickCommandInput.Text, 5);
        foreach (var suggestion in suggestions)
        {
            var chip = new Button
            {
                Content = suggestion,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(8, 2, 8, 2),
                FontSize = 11,
                Style = (Style)FindResource("FluentIconButton")
            };
            chip.Click += (_, _) =>
            {
                QuickCommandInput.Text = suggestion;
                QuickCommandInput.CaretIndex = suggestion.Length;
                QuickCommandInput.Focus();
            };
            SuggestionsPanel.Children.Add(chip);
        }
    }

    private void QuickCommandInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SendQuickCommand_Click(sender, e);
            e.Handled = true;
        }
    }

    private async void SendQuickCommand_Click(object sender, RoutedEventArgs e)
    {
        string cmd = QuickCommandInput.Text;
        if (string.IsNullOrWhiteSpace(cmd) || _activeTab?.ActivePane.Session is null) return;

        var warning = SecurityGuard.EvaluatePaste(cmd, _settings);
        if (warning.RequiresConfirmation && !string.IsNullOrEmpty(warning.WarningMessage))
        {
            var result = MessageBox.Show(this, warning.WarningMessage, "تحذير أمان", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
                return;
        }

        string profId = _activeTab.ActivePane.Profile?.Id ?? "default";
        _historyService.RecordCommand(cmd, profId);
        QuickCommandInput.Clear();
        SuggestionsPanel.Children.Clear();

        await _activeTab.ActivePane.Session.SendTextAsync(cmd + "\r");
        _activeTab.ActivePane.Viewport?.Focus();
    }

    private void SendCtrlC_Click(object sender, RoutedEventArgs e)
    {
        _ = _activeTab?.ActivePane.Session?.SendCtrlCAsync();
        _activeTab?.ActivePane.Viewport?.Focus();
    }

    private void ClearTerminal_Click(object sender, RoutedEventArgs e)
    {
        _ = _activeTab?.ActivePane.Session?.SendBytesAsync([0x0C]);
        _activeTab?.ActivePane.Viewport?.Focus();
    }

    private void ExportOutput_Click(object sender, RoutedEventArgs e) => ExportActiveSessionOutput();

    private void ExportActiveSessionOutput()
    {
        if (_activeTab?.ActivePane.Viewport is null) return;
        var dlg = new SaveFileDialog
        {
            Title = "تصدير مخرجات الطرفية",
            Filter = "Text File (*.txt)|*.txt|Markdown (*.md)|*.md|HTML Document (*.html)|*.html",
            FileName = $"HTerminal-{DateTime.Now:yyyyMMdd-HHmmss}"
        };

        if (dlg.ShowDialog(this) == true)
        {
            string dump = _activeTab.ActivePane.Viewport.ExportAllLogicalText();
            if (dlg.FileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            {
                var theme = ThemeCatalog.ResolveTheme(_settings);
                ExportService.ExportAsHtml(dump, _activeTab.Title, theme.BackgroundHex, theme.ForegroundHex, dlg.FileName);
            }
            else if (dlg.FileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            {
                ExportService.ExportAsMarkdown(dump, _activeTab.Title, dlg.FileName);
            }
            else
            {
                ExportService.ExportAsText(dump, dlg.FileName);
            }
        }
    }

    private void KillStuckSession_Click(object sender, RoutedEventArgs e)
    {
        _activeTab?.ActivePane.Session?.TerminateStuckProcess();
    }

    private void OpenAdditionalWindow()
    {
        var win = new MainWindow(isSecondaryWindow: true);
        win.Show();
    }

    private void OpenAboutDialog()
    {
        var about = new AboutWindow { Owner = this };
        about.ShowDialog();
    }

    private void OpenSettingsDialog()
    {
        var dlg = new SettingsWindow(_settings, _settingsService, _profiles, _historyService) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            _settings = dlg.UpdatedSettings;
            _settingsService.Save(_settings);
            _profiles = _profileService.BuildEffectiveProfiles(_settings);
            BuildPaletteCommands();
            ApplyThemeAndBackdrop();
            RefreshToolbarVisibility();
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        Key actualKey = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && actualKey == Key.N)
        {
            OpenAdditionalWindow();
            e.Handled = true;
            return;
        }

        string? action = MatchConfiguredAction(actualKey, Keyboard.Modifiers);
        if (action is null) return;

        switch (action)
        {
            case "NewTab":
                OpenNewTab(_profileService.GetDefaultProfile(_settings));
                e.Handled = true;
                break;
            case "ClosePane":
                CloseActivePane();
                e.Handled = true;
                break;
            case "NextTab":
                CycleTab(1);
                e.Handled = true;
                break;
            case "PreviousTab":
                CycleTab(-1);
                e.Handled = true;
                break;
            case "SplitVertical":
                SplitActivePane(Orientation.Horizontal);
                e.Handled = true;
                break;
            case "SplitHorizontal":
                SplitActivePane(Orientation.Vertical);
                e.Handled = true;
                break;
            case "CommandPalette":
                ToggleCommandPalette();
                e.Handled = true;
                break;
            case "Find":
                ToggleSearch();
                e.Handled = true;
                break;
            case "Copy":
                if (_activeTab?.ActivePane.Viewport is { } vpCopy)
                {
                    vpCopy.CopySelectedText();
                    e.Handled = true;
                }
                break;
            case "Paste":
                if (_activeTab?.ActivePane.Viewport is { } vpPaste && vpPaste.IsKeyboardFocusWithin)
                {
                    _ = vpPaste.PasteFromClipboardAsync();
                    e.Handled = true;
                }
                break;
            case "Settings":
                OpenSettingsDialog();
                e.Handled = true;
                break;
            case "ZoomIn":
                _settings.FontSize = Math.Min(36, _settings.FontSize + 1);
                _settingsService.Save(_settings);
                ApplyThemeAndBackdrop();
                e.Handled = true;
                break;
            case "ZoomOut":
                _settings.FontSize = Math.Max(8, _settings.FontSize - 1);
                _settingsService.Save(_settings);
                ApplyThemeAndBackdrop();
                e.Handled = true;
                break;
            case "ZoomReset":
                _settings.FontSize = 14;
                _settingsService.Save(_settings);
                ApplyThemeAndBackdrop();
                e.Handled = true;
                break;
            case "ClearBuffer":
                _ = _activeTab?.ActivePane.Session?.SendBytesAsync([0x0C]);
                e.Handled = true;
                break;
        }
    }

    private string? MatchConfiguredAction(Key key, ModifierKeys mods)
    {
        foreach (var kb in _settings.KeyBindings)
        {
            if (TryParseGesture(kb.Gesture, out var targetMods, out var targetKey))
            {
                if (mods == targetMods && IsKeyMatch(key, targetKey))
                    return kb.Action;
            }
        }
        return null;
    }

    private static bool IsKeyMatch(Key actual, Key expected)
    {
        if (actual == expected) return true;
        if (expected == Key.OemPlus && actual == Key.Add) return true;
        if (expected == Key.OemMinus && actual == Key.Subtract) return true;
        return false;
    }

    public static bool TryParseGesture(string gesture, out ModifierKeys mods, out Key key)
    {
        mods = ModifierKeys.None;
        key = Key.None;
        if (string.IsNullOrWhiteSpace(gesture)) return false;

        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    mods |= ModifierKeys.Control;
                    break;
                case "SHIFT":
                    mods |= ModifierKeys.Shift;
                    break;
                case "ALT":
                    mods |= ModifierKeys.Alt;
                    break;
            }
        }

        string last = parts[^1];
        if (string.Equals(last, "Plus", StringComparison.OrdinalIgnoreCase))
        {
            key = Key.OemPlus;
            return true;
        }
        if (string.Equals(last, "Minus", StringComparison.OrdinalIgnoreCase))
        {
            key = Key.OemMinus;
            return true;
        }
        return Enum.TryParse(last, ignoreCase: true, out key) && key != Key.None;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_settings.RestoreSessionsOnStartup && !_isSecondaryWindow)
        {
            var snap = new SavedSessionSnapshot
            {
                ActiveTabIndex = _activeTab is not null ? _tabs.IndexOf(_activeTab) : 0,
                Tabs = _tabs.Select(t => new SavedTabState
                {
                    Title = t.Title,
                    ProfileId = t.ActivePane.Profile?.Id ?? _settings.DefaultProfileId,
                    WorkingDirectory = t.ActivePane.Session?.CurrentWorkingDirectory ?? "%USERPROFILE%",
                    RootPane = t.RootPane.ToSavedState(_settings.DefaultProfileId)
                }).ToList()
            };
            _sessionRestoreService.Save(snap);
        }

        foreach (var tab in _tabs)
            tab.Dispose();
    }

    private static SolidColorBrush ParseBrush(string hex)
    {
        var c = TerminalColor.FromHex(hex);
        var b = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private static string? PromptSimpleText(string title, string initialValue)
    {
        var win = new Window
        {
            Title = title,
            Width = 360,
            Height = 145,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Background = Application.Current.Resources["ThemeSurfaceBrush"] as Brush ?? Brushes.Black,
            Foreground = Application.Current.Resources["ThemeForegroundBrush"] as Brush ?? Brushes.White,
            ResizeMode = ResizeMode.NoResize
        };
        var box = new TextBox { Text = initialValue, Margin = new Thickness(14, 14, 14, 10), Padding = new Thickness(6) };
        var ok = new Button { Content = "حفظ", Width = 80, Margin = new Thickness(0, 0, 14, 12), HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };

        var panel = new StackPanel();
        panel.Children.Add(box);
        panel.Children.Add(ok);
        win.Content = panel;
        return win.ShowDialog() == true ? box.Text : null;
    }

    // IPluginContext
    public void SendTextToActiveSession(string text)
    {
        if (_activeTab?.ActivePane.Session is { } sess)
            _ = sess.SendTextAsync(text);
    }

    public void ShowNotification(string title, string message)
    {
        Dispatcher.BeginInvoke(() => StatusProfileText.Text = $"[{title}] {message}");
    }

    public PlatformCapabilityReport? GetPlatformCapabilities() => PtyBackendRegistry.Capabilities?.GetReport();
}
