// Copyright © 2026 Hayder Fuad. All Rights Reserved.
// Contact: +967776797221 | H-Terminal Cross-Platform Terminal Emulator

using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using HTerminal.Configuration;
using HTerminal.Core.Models;
using HTerminal.Platform.Windows;
using HTerminal.Services;

namespace HTerminal.App.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly HistoryService _historyService;
    private readonly List<TerminalProfile> _discoveredProfiles;
    private List<TerminalTheme> _allThemes = [];
    public AppSettings UpdatedSettings { get; private set; }

    public SettingsWindow(
        AppSettings current,
        SettingsService settingsService,
        List<TerminalProfile> effectiveProfiles,
        HistoryService historyService)
    {
        InitializeComponent();
        try
        {
            if (UriParser.IsKnownScheme("pack"))
                Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/h-terminal.ico"));
        }
        catch { }
        _settingsService = settingsService;
        _historyService = historyService;
        UpdatedSettings = SettingsService.Clone(current);
        _discoveredProfiles = effectiveProfiles.Where(p => p.IsAutoDiscovered).ToList();

        RefreshThemesCombo();

        BackdropCombo.ItemsSource = Enum.GetValues<BackdropMaterial>();
        BackdropCombo.SelectedItem = UpdatedSettings.Backdrop;
        OsBackdropHintText.Text = WindowsVersionCompatibility.Current.SupportsSystemBackdropMica
            ? $"✓ النظام يدعم Mica / Acrylic ({WindowsVersionCompatibility.Current.FriendlyReleaseName})"
            : $"ℹ {WindowsVersionCompatibility.Current.FallbackDiagnostic ?? "تستخدم الواجهة خلفية Fluent متوافقة مع إصدار Windows الحالي."}";

        var installedFonts = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();
        FontFamilyCombo.ItemsSource = installedFonts;
        FontFamilyCombo.Text = UpdatedSettings.FontFamily;
        ArabicFontCombo.ItemsSource = installedFonts;
        ArabicFontCombo.Text = UpdatedSettings.ArabicFallbackFontFamily;

        FontSizeSlider.Value = UpdatedSettings.FontSize;
        FontSizeValueText.Text = $"{UpdatedSettings.FontSize:0}pt";
        LineHeightSlider.Value = UpdatedSettings.LineHeightMultiplier;
        LineHeightValueText.Text = $"{UpdatedSettings.LineHeightMultiplier:0.00}x";

        CursorShapeCombo.ItemsSource = Enum.GetValues<CursorShape>();
        CursorShapeCombo.SelectedItem = UpdatedSettings.CursorShape;
        ScrollbackBox.Text = UpdatedSettings.ScrollbackLines.ToString();

        OpacitySlider.Value = UpdatedSettings.BackgroundOpacity;
        BgImageBox.Text = UpdatedSettings.BackgroundImagePath ?? string.Empty;
        BgImageOpacitySlider.Value = UpdatedSettings.BackgroundImageOpacity;

        ArabicShapingCheck.IsChecked = UpdatedSettings.EnableArabicShaping;
        BidiCheck.IsChecked = UpdatedSettings.EnableBidiLayout;
        CopyOnSelectCheck.IsChecked = UpdatedSettings.CopyOnSelect;
        PasteWarningCheck.IsChecked = UpdatedSettings.WarnOnMultiLinePaste;
        LargePasteWarningCheck.IsChecked = UpdatedSettings.WarnOnLargePaste;
        ClickableUrlsCheck.IsChecked = UpdatedSettings.EnableClickableUrls;
        SuggestionsCheck.IsChecked = UpdatedSettings.EnableCommandSuggestions;
        RestoreSessionCheck.IsChecked = UpdatedSettings.RestoreSessionsOnStartup;

        var vis = new HashSet<string>(UpdatedSettings.VisibleToolbarItems ?? [], StringComparer.OrdinalIgnoreCase);
        TbSearchCheck.IsChecked = vis.Count == 0 || vis.Contains("Search");
        TbPaletteCheck.IsChecked = vis.Count == 0 || vis.Contains("Palette");
        TbSplitVCheck.IsChecked = vis.Count == 0 || vis.Contains("SplitV");
        TbSplitHCheck.IsChecked = vis.Count == 0 || vis.Contains("SplitH");
        TbNewWindowCheck.IsChecked = vis.Count == 0 || vis.Contains("NewWindow");
        TbSettingsCheck.IsChecked = vis.Count == 0 || vis.Contains("Settings");
        TbAboutCheck.IsChecked = vis.Count == 0 || vis.Contains("About");

        RefreshProfilesList();
        RefreshShortcutsList();
        UpdateFontPreview();
    }

    private void RefreshThemesCombo()
    {
        _allThemes = ThemeCatalog.BuiltInThemes.Concat(UpdatedSettings.CustomThemes).ToList();
        ThemeCombo.ItemsSource = _allThemes;
        ThemeCombo.SelectedItem = ThemeCatalog.ResolveTheme(UpdatedSettings);
        UpdateCustomThemeDeleteButton();
    }

    private void UpdateCustomThemeDeleteButton()
    {
        if (ThemeCombo.SelectedItem is TerminalTheme sel)
            DeleteCustomThemeBtn.IsEnabled = UpdatedSettings.CustomThemes.Any(t => string.Equals(t.Id, sel.Id, StringComparison.OrdinalIgnoreCase));
        else
            DeleteCustomThemeBtn.IsEnabled = false;
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateCustomThemeDeleteButton();
        if (ThemeCombo.SelectedItem is TerminalTheme sel)
        {
            CustomThemeNameBox.Text = sel.Name;
            CustomThemeBgBox.Text = sel.BackgroundHex;
            CustomThemeSurfaceBox.Text = sel.SurfaceHex;
            CustomThemeChromeBox.Text = sel.ChromeHex;
            CustomThemeFgBox.Text = sel.ForegroundHex;
            CustomThemeAccentBox.Text = sel.AccentHex;
            CustomThemeCursorBox.Text = sel.CursorHex;
            CustomThemeIsDarkCheck.IsChecked = sel.IsDark;
        }
    }

    private void SaveCustomTheme_Click(object sender, RoutedEventArgs e)
    {
        string name = CustomThemeNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("يرجى إدخال اسم للسمة المخصصة.", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var custom = new TerminalTheme
        {
            Id = "custom-" + Guid.NewGuid().ToString("N")[..8],
            Name = name,
            IsDark = CustomThemeIsDarkCheck.IsChecked == true,
            BackgroundHex = NormalizeHexOrDefault(CustomThemeBgBox.Text, "#12141A"),
            SurfaceHex = NormalizeHexOrDefault(CustomThemeSurfaceBox.Text, "#1B1F2A"),
            ChromeHex = NormalizeHexOrDefault(CustomThemeChromeBox.Text, "#0D0F14"),
            ForegroundHex = NormalizeHexOrDefault(CustomThemeFgBox.Text, "#E8ECF2"),
            MutedForegroundHex = CustomThemeIsDarkCheck.IsChecked == true ? "#94A3B8" : "#475569",
            AccentHex = NormalizeHexOrDefault(CustomThemeAccentBox.Text, "#3B82F6"),
            BorderHex = CustomThemeIsDarkCheck.IsChecked == true ? "#2A3142" : "#CBD5E1",
            CursorHex = NormalizeHexOrDefault(CustomThemeCursorBox.Text, "#60A5FA"),
            SelectionHex = NormalizeHexOrDefault(CustomThemeAccentBox.Text, "#2563EB")
        };

        UpdatedSettings.CustomThemes.Add(custom);
        UpdatedSettings.ActiveThemeId = custom.Id;
        RefreshThemesCombo();
    }

    private void DeleteCustomTheme_Click(object sender, RoutedEventArgs e)
    {
        if (ThemeCombo.SelectedItem is TerminalTheme sel)
        {
            UpdatedSettings.CustomThemes.RemoveAll(t => string.Equals(t.Id, sel.Id, StringComparison.OrdinalIgnoreCase));
            UpdatedSettings.ActiveThemeId = ThemeCatalog.BuiltInThemes[0].Id;
            RefreshThemesCombo();
        }
    }

    private static string NormalizeHexOrDefault(string raw, string fallback)
    {
        var col = TerminalColor.FromHex(raw);
        return col.Kind == ColorKind.Rgb ? $"#{col.R:X2}{col.G:X2}{col.B:X2}" : fallback;
    }

    private void FontPreview_Changed(object sender, SelectionChangedEventArgs e) => UpdateFontPreview();

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (FontSizeValueText is not null)
        {
            FontSizeValueText.Text = $"{e.NewValue:0}pt";
            UpdateFontPreview();
        }
    }

    private void LineHeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LineHeightValueText is not null)
            LineHeightValueText.Text = $"{e.NewValue:0.00}x";
    }

    private void UpdateFontPreview()
    {
        if (FontPreviewText is null) return;
        try
        {
            string combined = $"{FontFamilyCombo.Text}, {ArabicFontCombo.Text}";
            FontPreviewText.FontFamily = new FontFamily(combined);
            FontPreviewText.FontSize = Math.Clamp(FontSizeSlider.Value, 10, 28);
        }
        catch { }
    }

    private void BrowseBgImage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp" };
        if (dlg.ShowDialog() == true)
            BgImageBox.Text = dlg.FileName;
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        _historyService.Clear();
        MessageBox.Show("تم مسح سجل الأوامر المحلي بنجاح.", "H-Terminal", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RefreshProfilesList()
    {
        var merged = new List<TerminalProfile>(UpdatedSettings.Profiles);
        foreach (var auto in _discoveredProfiles)
        {
            if (!merged.Any(p => string.Equals(p.Id, auto.Id, StringComparison.OrdinalIgnoreCase)))
                merged.Add(auto);
        }
        ProfilesList.ItemsSource = merged;
    }

    private void ProfilesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not TerminalProfile p) return;
        NewProfName.Text = p.Name;
        NewProfCmd.Text = p.CommandLine;
        NewProfArgs.Text = p.Arguments;
        NewProfStartupCmd.Text = p.StartupCommand ?? string.Empty;
        NewProfDir.Text = p.WorkingDirectory;
        NewProfEnv.Text = string.Join(";", p.EnvironmentVariables.Select(kv => $"{kv.Key}={kv.Value}"));
    }

    private void BrowseProfCmd_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Executables (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|All Files (*.*)|*.*" };
        if (dlg.ShowDialog() == true)
            NewProfCmd.Text = dlg.FileName;
    }

    private void BrowseProfDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "اختر مجلد العمل الابتدائي" };
        if (dlg.ShowDialog() == true)
            NewProfDir.Text = dlg.FolderName;
    }

    private TerminalProfile? BuildProfileFromEditor(string? existingId = null)
    {
        if (string.IsNullOrWhiteSpace(NewProfName.Text) || !SecurityGuard.IsValidExecutablePath(NewProfCmd.Text))
        {
            MessageBox.Show("يرجى إدخال اسم صالح ومسار تنفيذي آمن بدون رموز حقن أوامر.", "تحقق من المدخلات", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        string dir = string.IsNullOrWhiteSpace(NewProfDir.Text) ? "%USERPROFILE%" : NewProfDir.Text.Trim();
        if (!SecurityGuard.IsValidWorkingDirectory(dir))
        {
            MessageBox.Show("مجلد العمل المحدد غير موجود أو غير آمن.", "تحقق من المجلد", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(NewProfEnv.Text))
        {
            foreach (var pair in NewProfEnv.Text.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0) env[pair[..eq].Trim()] = pair[(eq + 1)..].Trim();
            }
        }

        return new TerminalProfile
        {
            Id = existingId ?? "custom-" + Guid.NewGuid().ToString("N")[..8],
            Name = NewProfName.Text.Trim(),
            CommandLine = NewProfCmd.Text.Trim(),
            Arguments = NewProfArgs.Text.Trim(),
            StartupCommand = string.IsNullOrWhiteSpace(NewProfStartupCmd.Text) ? null : NewProfStartupCmd.Text.Trim(),
            WorkingDirectory = dir,
            EnvironmentVariables = env,
            IsAutoDiscovered = false
        };
    }

    private void AddProfile_Click(object sender, RoutedEventArgs e)
    {
        var profile = BuildProfileFromEditor();
        if (profile is null) return;

        UpdatedSettings.Profiles.Add(profile);
        RefreshProfilesList();
        ProfilesList.SelectedItem = profile;
    }

    private void UpdateProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not TerminalProfile selected)
        {
            AddProfile_Click(sender, e);
            return;
        }

        var updated = BuildProfileFromEditor(selected.Id);
        if (updated is null) return;

        int existingIdx = UpdatedSettings.Profiles.FindIndex(p => string.Equals(p.Id, selected.Id, StringComparison.OrdinalIgnoreCase));
        if (existingIdx >= 0)
            UpdatedSettings.Profiles[existingIdx] = updated;
        else
            UpdatedSettings.Profiles.Add(updated);

        RefreshProfilesList();
    }

    private void SetDefaultProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is TerminalProfile selected)
        {
            UpdatedSettings.DefaultProfileId = selected.Id;
            MessageBox.Show($"تم تعيين '{selected.Name}' كـ Shell افتراضي.", "H-Terminal", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesList.SelectedItem is not TerminalProfile selected) return;
        int removed = UpdatedSettings.Profiles.RemoveAll(p => string.Equals(p.Id, selected.Id, StringComparison.OrdinalIgnoreCase));
        if (removed == 0)
        {
            MessageBox.Show("لا يمكن حذف ملفات Shell المكتشفة تلقائياً من النظام.", "معلومة", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        RefreshProfilesList();
    }

    private void RefreshShortcutsList()
    {
        ShortcutsList.ItemsSource = UpdatedSettings.KeyBindings
            .Select(k => $"{k.Action}  →  {k.Gesture}")
            .ToList();
    }

    private void ShortcutsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int idx = ShortcutsList.SelectedIndex;
        if (idx >= 0 && idx < UpdatedSettings.KeyBindings.Count)
        {
            var kb = UpdatedSettings.KeyBindings[idx];
            ShortcutActionText.Text = $"الإجراء: {kb.Action}";
            ShortcutCaptureBox.Text = kb.Gesture;
        }
    }

    private void ShortcutCaptureBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        var mods = Keyboard.Modifiers;
        var sb = new StringBuilder();
        if ((mods & ModifierKeys.Control) != 0) sb.Append("Ctrl+");
        if ((mods & ModifierKeys.Alt) != 0) sb.Append("Alt+");
        if ((mods & ModifierKeys.Shift) != 0) sb.Append("Shift+");
        sb.Append(key == Key.OemPlus ? "Plus" : key == Key.OemMinus ? "Minus" : key.ToString());
        ShortcutCaptureBox.Text = sb.ToString();
    }

    private void ApplyShortcut_Click(object sender, RoutedEventArgs e)
    {
        int idx = ShortcutsList.SelectedIndex;
        if (idx < 0 || idx >= UpdatedSettings.KeyBindings.Count) return;

        string gesture = ShortcutCaptureBox.Text.Trim();
        if (!MainWindow.TryParseGesture(gesture, out _, out _))
        {
            MessageBox.Show("صيغة الاختصار غير صالحة.", "خطأ", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        UpdatedSettings.KeyBindings[idx].Gesture = gesture;
        RefreshShortcutsList();
        ShortcutsList.SelectedIndex = idx;
    }

    private void ResetShortcuts_Click(object sender, RoutedEventArgs e)
    {
        UpdatedSettings.KeyBindings = SettingsService.CreateDefaultKeyBindings();
        RefreshShortcutsList();
    }

    private void ExportSettings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "hterminal-settings.json" };
        if (dlg.ShowDialog(this) == true)
            _settingsService.ExportSettings(UpdatedSettings, dlg.FileName);
    }

    private void ImportSettings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                UpdatedSettings = _settingsService.ImportSettings(dlg.FileName);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"تعذر استيراد ملف الإعدادات: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (ThemeCombo.SelectedItem is TerminalTheme theme)
            UpdatedSettings.ActiveThemeId = theme.Id;

        if (BackdropCombo.SelectedItem is BackdropMaterial mat)
            UpdatedSettings.Backdrop = mat;

        if (CursorShapeCombo.SelectedItem is CursorShape curShape)
            UpdatedSettings.CursorShape = curShape;

        UpdatedSettings.FontFamily = string.IsNullOrWhiteSpace(FontFamilyCombo.Text) ? "Cascadia Mono" : FontFamilyCombo.Text.Trim();
        UpdatedSettings.ArabicFallbackFontFamily = string.IsNullOrWhiteSpace(ArabicFontCombo.Text) ? "Courier New, Segoe UI" : ArabicFontCombo.Text.Trim();
        UpdatedSettings.FontSize = FontSizeSlider.Value;
        UpdatedSettings.LineHeightMultiplier = LineHeightSlider.Value;
        UpdatedSettings.BackgroundOpacity = OpacitySlider.Value;
        UpdatedSettings.BackgroundImageOpacity = BgImageOpacitySlider.Value;
        UpdatedSettings.BackgroundImagePath = string.IsNullOrWhiteSpace(BgImageBox.Text) ? null : BgImageBox.Text.Trim();

        if (int.TryParse(ScrollbackBox.Text, out int sbLines))
            UpdatedSettings.ScrollbackLines = Math.Clamp(sbLines, 500, 100000);

        UpdatedSettings.EnableArabicShaping = ArabicShapingCheck.IsChecked == true;
        UpdatedSettings.EnableBidiLayout = BidiCheck.IsChecked == true;
        UpdatedSettings.CopyOnSelect = CopyOnSelectCheck.IsChecked == true;
        UpdatedSettings.WarnOnMultiLinePaste = PasteWarningCheck.IsChecked == true;
        UpdatedSettings.WarnOnLargePaste = LargePasteWarningCheck.IsChecked == true;
        UpdatedSettings.EnableClickableUrls = ClickableUrlsCheck.IsChecked == true;
        UpdatedSettings.EnableCommandSuggestions = SuggestionsCheck.IsChecked == true;
        UpdatedSettings.RestoreSessionsOnStartup = RestoreSessionCheck.IsChecked == true;

        var tb = new List<string>();
        if (TbSearchCheck.IsChecked == true) tb.Add("Search");
        if (TbPaletteCheck.IsChecked == true) tb.Add("Palette");
        if (TbSplitVCheck.IsChecked == true) tb.Add("SplitV");
        if (TbSplitHCheck.IsChecked == true) tb.Add("SplitH");
        if (TbNewWindowCheck.IsChecked == true) tb.Add("NewWindow");
        if (TbSettingsCheck.IsChecked == true) tb.Add("Settings");
        if (TbAboutCheck.IsChecked == true) tb.Add("About");
        if (tb.Count == 0)
            tb.Add("Settings");
        UpdatedSettings.VisibleToolbarItems = tb;

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
