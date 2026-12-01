// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using HTerminal.Configuration;
using HTerminal.Core;
using HTerminal.Core.Abstractions;
using HTerminal.Core.Models;
using HTerminal.Diagnostics;
using HTerminal.Plugins;
using HTerminal.Services;

namespace HTerminal.Linux.App.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _workingSettings;
    private readonly SettingsService _settingsService;
    private readonly ProfileService _profileService;
    private readonly PluginManager? _pluginManager;
    private List<TerminalProfile> _editableProfiles;

    public bool Saved { get; private set; }

    public SettingsWindow()
        : this(new AppSettings(), new SettingsService(), new ProfileService(), null) { }

    public SettingsWindow(
        AppSettings currentSettings,
        SettingsService settingsService,
        ProfileService profileService,
        PluginManager? pluginManager = null)
    {
        InitializeComponent();
        _settingsService = settingsService;
        _profileService = profileService;
        _pluginManager = pluginManager;

        // Deep copy via JSON to permit clean cancel
        string json = JsonSerializer.Serialize(currentSettings);
        _workingSettings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        _editableProfiles = _profileService.BuildEffectiveProfiles(_workingSettings);

        LoadFields();
    }

    private void LoadFields()
    {
        var themes = ThemeCatalog.BuiltInThemes.Concat(_workingSettings.CustomThemes).ToList();
        ThemeCombo.ItemsSource = themes.Select(t => $"{t.Name} ({t.Id})").ToList();
        int themeIdx = themes.FindIndex(t => string.Equals(t.Id, _workingSettings.ActiveThemeId, StringComparison.OrdinalIgnoreCase));
        ThemeCombo.SelectedIndex = Math.Max(0, themeIdx);

        FontFamilyBox.Text = _workingSettings.FontFamily;
        ArabicFontBox.Text = _workingSettings.ArabicFallbackFontFamily;
        FontSizeBox.Value = (decimal)_workingSettings.FontSize;
        LineHeightBox.Value = (decimal)_workingSettings.LineHeightMultiplier;
        CursorShapeCombo.ItemsSource = Enum.GetNames<CursorShape>();
        CursorShapeCombo.SelectedItem = _workingSettings.CursorShape.ToString();

        OpacitySlider.Value = _workingSettings.BackgroundOpacity;
        OpacityLabel.Text = $"شفافية الخلفية: {(int)(_workingSettings.BackgroundOpacity * 100)}%";
        OpacitySlider.PropertyChanged += (_, args) =>
        {
            if (args.Property == Slider.ValueProperty)
                OpacityLabel.Text = $"شفافية الخلفية: {(int)(OpacitySlider.Value * 100)}%";
        };
        BgImagePathBox.Text = _workingSettings.BackgroundImagePath ?? string.Empty;

        EnableArabicShapingCheck.IsChecked = _workingSettings.EnableArabicShaping;
        EnableBidiCheck.IsChecked = _workingSettings.EnableBidiLayout;
        CopyOnSelectCheck.IsChecked = _workingSettings.CopyOnSelect;
        WarnMultiLinePasteCheck.IsChecked = _workingSettings.WarnOnMultiLinePaste;
        WarnLargePasteCheck.IsChecked = _workingSettings.WarnOnLargePaste;
        ClickableUrlsCheck.IsChecked = _workingSettings.EnableClickableUrls;
        CommandSuggestionsCheck.IsChecked = _workingSettings.EnableCommandSuggestions;
        RestoreSessionCheck.IsChecked = _workingSettings.RestoreSessionsOnStartup;
        ScrollbackBox.Value = _workingSettings.ScrollbackLines;

        RefreshProfilesList();

        var vis = new HashSet<string>(_workingSettings.VisibleToolbarItems ?? [], StringComparer.OrdinalIgnoreCase);
        TbSearchCheck.IsChecked = vis.Contains("Search");
        TbPaletteCheck.IsChecked = vis.Contains("Palette");
        TbSplitVCheck.IsChecked = vis.Contains("SplitV");
        TbSplitHCheck.IsChecked = vis.Contains("SplitH");
        TbNewWindowCheck.IsChecked = vis.Contains("NewWindow");
        TbSettingsCheck.IsChecked = vis.Contains("Settings");
        TbAboutCheck.IsChecked = vis.Contains("About");

        KeyBindingsBox.Text = string.Join(Environment.NewLine,
            _workingSettings.KeyBindings.Select(kb => $"{kb.Action}  ->  {kb.Gesture}"));

        var cap = PtyBackendRegistry.Capabilities?.GetReport();
        DiagnosticsReportBox.Text = cap is null
            ? $"OS: {Environment.OSVersion}\nArch: {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}"
            : $"Platform: {cap.PlatformName}\nRelease: {cap.ReleaseName}\nArch: {cap.Architecture}\nDesktop: {cap.DesktopEnvironment}\nDisplay: {cap.DisplayServer}\nPTY: {cap.PtyBackendName}";

        var pSb = new StringBuilder();
        if (_pluginManager is not null)
        {
            foreach (var p in _pluginManager.LoadedPlugins)
                pSb.AppendLine($"• {p.Name} v{p.Version} (by {p.Author}) — {p.Description}");
        }
        if (pSb.Length == 0)
            pSb.AppendLine("لا توجد إضافات نشطة.");
        PluginsListBox.Text = pSb.ToString();

        PathsInfoText.Text =
            $"مجلد الإعدادات: {AppPaths.GetConfigDirectory()}\n" +
            $"مجلد البيانات والسجلات: {AppPaths.GetLogsDirectory()}\n" +
            $"مجلد الإضافات: {AppPaths.GetPluginsDirectory()}";
    }

    private void RefreshProfilesList()
    {
        ProfilesList.ItemsSource = _editableProfiles
            .Select(p => $"{(p.Id == _workingSettings.DefaultProfileId ? "★ " : "")}{p.Name} [{p.Id}]")
            .ToList();
        if (_editableProfiles.Count > 0 && ProfilesList.SelectedIndex < 0)
            ProfilesList.SelectedIndex = 0;
    }

    private void ProfilesList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        int idx = ProfilesList.SelectedIndex;
        if (idx < 0 || idx >= _editableProfiles.Count) return;

        var p = _editableProfiles[idx];
        ProfileNameBox.Text = p.Name;
        ProfileCommandBox.Text = p.CommandLine;
        ProfileArgsBox.Text = p.Arguments;
        ProfileWorkDirBox.Text = p.WorkingDirectory;
        ProfileIconBox.Text = p.IconGlyph;
    }

    private void ApplyProfileEdits_Click(object? sender, RoutedEventArgs e)
    {
        int idx = ProfilesList.SelectedIndex;
        if (idx < 0 || idx >= _editableProfiles.Count) return;

        var p = _editableProfiles[idx];
        p.Name = string.IsNullOrWhiteSpace(ProfileNameBox.Text) ? p.Name : ProfileNameBox.Text.Trim();
        p.CommandLine = ProfileCommandBox.Text?.Trim() ?? p.CommandLine;
        p.Arguments = ProfileArgsBox.Text?.Trim() ?? string.Empty;
        string workDir = ProfileWorkDirBox.Text?.Trim() ?? AppPaths.GetDefaultHomeDirectory();
        p.WorkingDirectory = SecurityGuard.IsValidWorkingDirectory(workDir) ? workDir : AppPaths.GetDefaultHomeDirectory();
        p.IconGlyph = string.IsNullOrWhiteSpace(ProfileIconBox.Text) ? ">_" : ProfileIconBox.Text.Trim();
        RefreshProfilesList();
        ProfilesList.SelectedIndex = idx;
    }

    private void AddProfile_Click(object? sender, RoutedEventArgs e)
    {
        var np = new TerminalProfile
        {
            Id = $"custom-{Guid.NewGuid():N}"[..12],
            Name = "ملف Shell مخصص",
            CommandLine = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/bash",
            WorkingDirectory = AppPaths.GetDefaultHomeDirectory(),
            IconGlyph = ">_"
        };
        _editableProfiles.Add(np);
        RefreshProfilesList();
        ProfilesList.SelectedIndex = _editableProfiles.Count - 1;
    }

    private void DeleteProfile_Click(object? sender, RoutedEventArgs e)
    {
        int idx = ProfilesList.SelectedIndex;
        if (idx < 0 || _editableProfiles.Count <= 1) return;
        _editableProfiles.RemoveAt(idx);
        RefreshProfilesList();
    }

    private void SetDefaultProfile_Click(object? sender, RoutedEventArgs e)
    {
        int idx = ProfilesList.SelectedIndex;
        if (idx < 0 || idx >= _editableProfiles.Count) return;
        _workingSettings.DefaultProfileId = _editableProfiles[idx].Id;
        RefreshProfilesList();
        ProfilesList.SelectedIndex = idx;
    }

    private void RediscoverShells_Click(object? sender, RoutedEventArgs e)
    {
        var discovered = PtyBackendRegistry.ShellDiscovery?.DiscoverInstalledShells() ?? [];
        foreach (var d in discovered)
        {
            if (!_editableProfiles.Any(p => string.Equals(p.CommandLine, d.CommandLine, StringComparison.Ordinal)))
                _editableProfiles.Add(d);
        }
        RefreshProfilesList();
    }

    private async void BrowseBgImage_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "اختر صورة خلفية",
            AllowMultiple = false
        });
        if (files.Count > 0)
            BgImagePathBox.Text = files[0].Path.LocalPath;
    }

    private async void ExportSettings_Click(object? sender, RoutedEventArgs e)
    {
        CommitFieldsToWorking();
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "تصدير إعدادات H-Terminal",
            SuggestedFileName = "hterminal-settings.json"
        });
        if (file is not null)
        {
            string json = JsonSerializer.Serialize(_workingSettings, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(file.Path.LocalPath, json);
        }
    }

    private async void ImportSettings_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "استيراد إعدادات H-Terminal",
            AllowMultiple = false
        });
        if (files.Count == 0) return;

        try
        {
            string json = await File.ReadAllTextAsync(files[0].Path.LocalPath);
            var imported = JsonSerializer.Deserialize<AppSettings>(json);
            if (imported is not null)
            {
                _settingsService.Save(imported);
                Saved = true;
                Close();
            }
        }
        catch (Exception ex)
        {
            StructuredLogger.Default.LogWarning("SettingsImport", ex.Message);
        }
    }

    private void CommitFieldsToWorking()
    {
        var themes = ThemeCatalog.BuiltInThemes.Concat(_workingSettings.CustomThemes).ToList();
        if (ThemeCombo.SelectedIndex >= 0 && ThemeCombo.SelectedIndex < themes.Count)
            _workingSettings.ActiveThemeId = themes[ThemeCombo.SelectedIndex].Id;

        _workingSettings.FontFamily = string.IsNullOrWhiteSpace(FontFamilyBox.Text) ? _workingSettings.FontFamily : FontFamilyBox.Text.Trim();
        _workingSettings.ArabicFallbackFontFamily = string.IsNullOrWhiteSpace(ArabicFontBox.Text) ? _workingSettings.ArabicFallbackFontFamily : ArabicFontBox.Text.Trim();
        _workingSettings.FontSize = Math.Clamp((double)(FontSizeBox.Value ?? 14m), 8, 36);
        _workingSettings.LineHeightMultiplier = Math.Clamp((double)(LineHeightBox.Value ?? 1.25m), 1.0, 2.0);
        if (Enum.TryParse<CursorShape>(CursorShapeCombo.SelectedItem?.ToString(), out var cs))
            _workingSettings.CursorShape = cs;
        _workingSettings.BackgroundOpacity = Math.Clamp(OpacitySlider.Value, 0.45, 1.0);
        _workingSettings.BackgroundImagePath = string.IsNullOrWhiteSpace(BgImagePathBox.Text) ? null : BgImagePathBox.Text.Trim();

        _workingSettings.EnableArabicShaping = EnableArabicShapingCheck.IsChecked == true;
        _workingSettings.EnableBidiLayout = EnableBidiCheck.IsChecked == true;
        _workingSettings.CopyOnSelect = CopyOnSelectCheck.IsChecked == true;
        _workingSettings.WarnOnMultiLinePaste = WarnMultiLinePasteCheck.IsChecked == true;
        _workingSettings.WarnOnLargePaste = WarnLargePasteCheck.IsChecked == true;
        _workingSettings.EnableClickableUrls = ClickableUrlsCheck.IsChecked == true;
        _workingSettings.EnableCommandSuggestions = CommandSuggestionsCheck.IsChecked == true;
        _workingSettings.RestoreSessionsOnStartup = RestoreSessionCheck.IsChecked == true;
        _workingSettings.ScrollbackLines = Math.Clamp((int)(ScrollbackBox.Value ?? 10000m), 500, 100000);

        var tb = new List<string>();
        if (TbSearchCheck.IsChecked == true) tb.Add("Search");
        if (TbPaletteCheck.IsChecked == true) tb.Add("Palette");
        if (TbSplitVCheck.IsChecked == true) tb.Add("SplitV");
        if (TbSplitHCheck.IsChecked == true) tb.Add("SplitH");
        if (TbNewWindowCheck.IsChecked == true) tb.Add("NewWindow");
        if (TbSettingsCheck.IsChecked == true) tb.Add("Settings");
        if (TbAboutCheck.IsChecked == true) tb.Add("About");
        _workingSettings.VisibleToolbarItems = tb;

        _workingSettings.Profiles = _editableProfiles;
    }

    private void SaveButton_Click(object? sender, RoutedEventArgs e)
    {
        CommitFieldsToWorking();
        _settingsService.Save(_workingSettings);
        Saved = true;
        Close();
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e) => Close();
}
