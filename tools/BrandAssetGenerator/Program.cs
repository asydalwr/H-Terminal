using System.Text;
using SkiaSharp;

namespace BrandAssetGenerator;

internal static class Program
{
    private static void Main(string[] args)
    {
        string repoRoot = args.Length > 0
            ? Path.GetFullPath(args[0])
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

        string brandingRoot = Path.Combine(repoRoot, "assets", "branding");
        string sourceDir = Path.Combine(brandingRoot, "source");
        string logoDir = Path.Combine(brandingRoot, "logo");
        string iconsDir = Path.Combine(brandingRoot, "icons");
        string windowsDir = Path.Combine(brandingRoot, "windows");
        string linuxDir = Path.Combine(brandingRoot, "linux");

        Directory.CreateDirectory(sourceDir);
        Directory.CreateDirectory(logoDir);
        Directory.CreateDirectory(iconsDir);
        Directory.CreateDirectory(windowsDir);
        Directory.CreateDirectory(linuxDir);

        Console.WriteLine($"Generating H-Terminal brand assets into: {brandingRoot}");

        // 1. Write master SVG vector sources
        WriteSvgSources(sourceDir);

        // 2. Render primary App Icon across standard sizes
        int[] iconSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256, 512, 1024];
        var icoFrames = new List<SKBitmap>();
        int[] icoSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

        foreach (int sz in iconSizes)
        {
            using var bmp = RenderAppIconBitmap(sz, lightModeVariant: false);
            SavePng(bmp, Path.Combine(iconsDir, $"h-terminal-{sz}.png"));

            if (sz <= 256)
                SavePng(bmp, Path.Combine(windowsDir, $"h-terminal-{sz}.png"));

            if (icoSizes.Contains(sz))
                icoFrames.Add(bmp.Copy());

            // Linux hicolor icon theme tree
            if (sz is 16 or 24 or 32 or 48 or 64 or 128 or 256 or 512)
            {
                string hicolorDir = Path.Combine(linuxDir, "hicolor", $"{sz}x{sz}", "apps");
                Directory.CreateDirectory(hicolorDir);
                SavePng(bmp, Path.Combine(hicolorDir, "h-terminal.png"));
            }
        }

        SaveMultiSizeIco(icoFrames, Path.Combine(windowsDir, "h-terminal.ico"));
        foreach (var f in icoFrames) f.Dispose();

        using (var light256 = RenderAppIconBitmap(256, lightModeVariant: true))
            SavePng(light256, Path.Combine(iconsDir, "h-terminal-light-256.png"));

        // 3. System Tray Icons (high contrast crisp tiny icons)
        int[] traySizes = [16, 24, 32];
        var trayIcoFrames = new List<SKBitmap>();
        foreach (int sz in traySizes)
        {
            using var tDark = RenderTrayBitmap(sz, forDarkTaskbar: true);
            SavePng(tDark, Path.Combine(iconsDir, $"tray-{sz}.png"));
            SavePng(tDark, Path.Combine(iconsDir, $"tray-dark-{sz}.png"));
            SavePng(tDark, Path.Combine(windowsDir, $"tray-{sz}.png"));
            trayIcoFrames.Add(tDark.Copy());

            using var tLight = RenderTrayBitmap(sz, forDarkTaskbar: false);
            SavePng(tLight, Path.Combine(iconsDir, $"tray-light-{sz}.png"));
        }
        SaveMultiSizeIco(trayIcoFrames, Path.Combine(windowsDir, "h-terminal-tray.ico"));
        foreach (var f in trayIcoFrames) f.Dispose();

        Directory.CreateDirectory(Path.Combine(linuxDir, "tray"));
        using (var linuxTray = RenderTrayBitmap(64, forDarkTaskbar: true))
            SavePng(linuxTray, Path.Combine(linuxDir, "tray", "h-terminal-tray.png"));
        File.Copy(Path.Combine(sourceDir, "h-terminal-tray.svg"), Path.Combine(linuxDir, "tray", "h-terminal-tray.svg"), true);

        // Linux scalable SVG + AppImage + Flatpak assets
        string scalableDir = Path.Combine(linuxDir, "hicolor", "scalable", "apps");
        Directory.CreateDirectory(scalableDir);
        File.Copy(Path.Combine(sourceDir, "h-terminal-icon.svg"), Path.Combine(scalableDir, "h-terminal.svg"), true);

        string appImageDir = Path.Combine(linuxDir, "appimage");
        Directory.CreateDirectory(appImageDir);
        File.Copy(Path.Combine(iconsDir, "h-terminal-256.png"), Path.Combine(appImageDir, "h-terminal.png"), true);
        File.Copy(Path.Combine(iconsDir, "h-terminal-256.png"), Path.Combine(appImageDir, ".DirIcon"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-icon.svg"), Path.Combine(appImageDir, "h-terminal.svg"), true);

        string flatpakDir = Path.Combine(linuxDir, "flatpak");
        Directory.CreateDirectory(flatpakDir);
        File.Copy(Path.Combine(iconsDir, "h-terminal-256.png"), Path.Combine(flatpakDir, "io.github.hayderfuad.HTerminal-256.png"), true);
        File.Copy(Path.Combine(iconsDir, "h-terminal-512.png"), Path.Combine(flatpakDir, "io.github.hayderfuad.HTerminal.png"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-icon.svg"), Path.Combine(flatpakDir, "io.github.hayderfuad.HTerminal.svg"), true);

        // Sync canonical assets/icons and Linux app embedded assets
        File.Copy(Path.Combine(iconsDir, "h-terminal-256.png"), Path.Combine(repoRoot, "assets", "icons", "h-terminal.png"), true);
        File.Copy(Path.Combine(iconsDir, "h-terminal-512.png"), Path.Combine(repoRoot, "assets", "icons", "h-terminal-512.png"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-icon.svg"), Path.Combine(repoRoot, "assets", "icons", "h-terminal.svg"), true);
        Directory.CreateDirectory(Path.Combine(repoRoot, "src", "HTerminal.Linux.App", "Assets"));
        File.Copy(Path.Combine(iconsDir, "h-terminal-256.png"), Path.Combine(repoRoot, "src", "HTerminal.Linux.App", "Assets", "h-terminal.png"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-mark-transparent.svg"), Path.Combine(repoRoot, "src", "HTerminal.Linux.App", "Assets", "h-terminal-mark.svg"), true);

        // 4. Transparent Mark + Dark & Light Logos (Horizontal & Vertical)
        using (var mark = RenderTransparentMarkBitmap(512, darkBackgroundTheme: true))
            SavePng(mark, Path.Combine(logoDir, "h-terminal-mark-transparent.png"));
        using (var markLight = RenderTransparentMarkBitmap(512, darkBackgroundTheme: false))
            SavePng(markLight, Path.Combine(logoDir, "h-terminal-mark-light-transparent.png"));
        using (var badgeDark = RenderAppIconBitmap(512, lightModeVariant: false))
            SavePng(badgeDark, Path.Combine(logoDir, "h-terminal-badge-dark.png"));
        using (var badgeLight = RenderAppIconBitmap(512, lightModeVariant: true))
            SavePng(badgeLight, Path.Combine(logoDir, "h-terminal-badge-light.png"));

        using (var hDark = RenderHorizontalLogoBitmap(1440, 320, darkBackground: true, transparentBg: false))
            SavePng(hDark, Path.Combine(logoDir, "h-terminal-logo-horizontal-dark.png"));
        using (var hLight = RenderHorizontalLogoBitmap(1440, 320, darkBackground: false, transparentBg: false))
            SavePng(hLight, Path.Combine(logoDir, "h-terminal-logo-horizontal-light.png"));
        using (var hTransDark = RenderHorizontalLogoBitmap(1440, 320, darkBackground: true, transparentBg: true))
            SavePng(hTransDark, Path.Combine(logoDir, "h-terminal-logo-horizontal-transparent.png"));
        using (var hTransLight = RenderHorizontalLogoBitmap(1440, 320, darkBackground: false, transparentBg: true))
            SavePng(hTransLight, Path.Combine(logoDir, "h-terminal-logo-horizontal-light-transparent.png"));

        using (var vDark = RenderVerticalLogoBitmap(680, 680, darkBackground: true, transparentBg: false))
            SavePng(vDark, Path.Combine(logoDir, "h-terminal-logo-vertical-dark.png"));
        using (var vLight = RenderVerticalLogoBitmap(680, 680, darkBackground: false, transparentBg: false))
            SavePng(vLight, Path.Combine(logoDir, "h-terminal-logo-vertical-light.png"));
        using (var vTrans = RenderVerticalLogoBitmap(680, 680, darkBackground: true, transparentBg: true))
            SavePng(vTrans, Path.Combine(logoDir, "h-terminal-logo-vertical-transparent.png"));

        File.Copy(Path.Combine(sourceDir, "h-terminal-mark-transparent.svg"), Path.Combine(logoDir, "h-terminal-mark-transparent.svg"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-logo-horizontal-dark.svg"), Path.Combine(logoDir, "h-terminal-logo-horizontal-dark.svg"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-logo-horizontal-light.svg"), Path.Combine(logoDir, "h-terminal-logo-horizontal-light.svg"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-logo-horizontal-transparent.svg"), Path.Combine(logoDir, "h-terminal-logo-horizontal-transparent.svg"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-logo-vertical-dark.svg"), Path.Combine(logoDir, "h-terminal-logo-vertical-dark.svg"), true);
        File.Copy(Path.Combine(sourceDir, "h-terminal-logo-vertical-light.svg"), Path.Combine(logoDir, "h-terminal-logo-vertical-light.svg"), true);

        // 5. Inno Setup 6 Windows Installer Wizard Bitmaps (24bpp uncompressed BMP)
        using (var banner = RenderInstallerWizardBanner(164, 314))
            SaveRgb24Bmp(banner, Path.Combine(windowsDir, "installer-wizard-banner.bmp"));
        using (var smallImg = RenderInstallerSmallBitmap(55, 58))
            SaveRgb24Bmp(smallImg, Path.Combine(windowsDir, "installer-wizard-small.bmp"));

        // 6. Visual Inspection Contact Sheet
        using (var sheet = RenderVisualAuditSheet())
            SavePng(sheet, Path.Combine(brandingRoot, "brand-audit-sheet.png"));

        Console.WriteLine("All branding assets generated cleanly.");
    }

    private static SKShader CreateLinear(SKPoint a, SKPoint b, SKColor[] colors, float[]? stops = null) =>
        SKShader.CreateLinearGradient(a, b, colors, stops, SKShaderTileMode.Clamp);

    private static SKShader CreateRadial(SKPoint center, float radius, SKColor[] colors) =>
        SKShader.CreateRadialGradient(center, radius, colors, (float[]?)null, SKShaderTileMode.Clamp);

    // Core normalized 100x100 geometry:
    // Symmetrical full-height 'H' pillars framing an illuminated '>_' terminal prompt core!
    // Left Pillar:  x=[17..29.5], y=[21..79] (chamfered futuristic top-left edge)
    // Right Pillar: x=[70.5..83], y=[21..79] (chamfered bottom-right edge for kinetic balance)
    // Core '>':     x=[34.5..51.5], y=[36..64] (crisp glowing chevron bridge)
    // Core '_':     x=[50..67.5], y=[56.5..64.5] (vivid cyan-to-violet cursor bar bridging across to right stem)
    private static SKPath BuildLeftPillarPath(float scale)
    {
        var p = new SKPath();
        p.MoveTo(22.5f * scale, 21f * scale);
        p.LineTo(27.5f * scale, 21f * scale);
        p.QuadTo(29.5f * scale, 21f * scale, 29.5f * scale, 23f * scale);
        p.LineTo(29.5f * scale, 77f * scale);
        p.QuadTo(29.5f * scale, 79f * scale, 27.5f * scale, 79f * scale);
        p.LineTo(19f * scale, 79f * scale);
        p.QuadTo(17f * scale, 79f * scale, 17f * scale, 77f * scale);
        p.LineTo(17f * scale, 26.5f * scale);
        p.Close();
        return p;
    }

    private static SKPath BuildRightPillarPath(float scale)
    {
        var p = new SKPath();
        p.MoveTo(72.5f * scale, 21f * scale);
        p.LineTo(81f * scale, 21f * scale);
        p.QuadTo(83f * scale, 21f * scale, 83f * scale, 23f * scale);
        p.LineTo(83f * scale, 73.5f * scale);
        p.LineTo(77.5f * scale, 79f * scale);
        p.LineTo(72.5f * scale, 79f * scale);
        p.QuadTo(70.5f * scale, 79f * scale, 70.5f * scale, 77f * scale);
        p.LineTo(70.5f * scale, 23f * scale);
        p.QuadTo(70.5f * scale, 21f * scale, 72.5f * scale, 21f * scale);
        p.Close();
        return p;
    }

    private static SKPath BuildChevronPath(float scale)
    {
        var p = new SKPath();
        p.MoveTo(34.5f * scale, 36.5f * scale);
        p.LineTo(40.8f * scale, 36.5f * scale);
        p.LineTo(51.8f * scale, 48.2f * scale);
        p.QuadTo(53.4f * scale, 50f * scale, 51.8f * scale, 51.8f * scale);
        p.LineTo(40.8f * scale, 63.5f * scale);
        p.LineTo(34.5f * scale, 63.5f * scale);
        p.QuadTo(33.3f * scale, 63.5f * scale, 34.3f * scale, 61.9f * scale);
        p.LineTo(43.8f * scale, 50f * scale);
        p.LineTo(34.3f * scale, 38.1f * scale);
        p.QuadTo(33.3f * scale, 36.5f * scale, 34.5f * scale, 36.5f * scale);
        p.Close();
        return p;
    }

    private static SKPath BuildUnderscoreCursorPath(float scale)
    {
        var p = new SKPath();
        p.AddRoundRect(new SKRoundRect(
            SKRect.Create(49.5f * scale, 56f * scale, 18f * scale, 7.5f * scale),
            2f * scale, 2f * scale));
        return p;
    }

    // Thicker micro-grid geometry for 16px-24px crisp readability without antialias washout
    private static SKPath BuildMicroChevronPath(float scale)
    {
        var p = new SKPath();
        p.MoveTo(33f * scale, 34f * scale);
        p.LineTo(42.5f * scale, 34f * scale);
        p.LineTo(55f * scale, 50f * scale);
        p.LineTo(42.5f * scale, 66f * scale);
        p.LineTo(33f * scale, 66f * scale);
        p.LineTo(44f * scale, 50f * scale);
        p.Close();
        return p;
    }

    private static SKPath BuildMicroCursorPath(float scale)
    {
        var p = new SKPath();
        p.AddRect(SKRect.Create(49f * scale, 54.5f * scale, 19f * scale, 11.5f * scale));
        return p;
    }

    private static SKPath BuildSquirclePath(float size, float insetPercent = 4f, float cornerRadiusPercent = 22f)
    {
        float pad = size * (insetPercent / 100f);
        float w = size - pad * 2f;
        float r = size * (cornerRadiusPercent / 100f);
        var path = new SKPath();
        path.AddRoundRect(new SKRoundRect(SKRect.Create(pad, pad, w, w), r, r));
        return path;
    }

    private static SKBitmap RenderAppIconBitmap(int size, bool lightModeVariant)
    {
        var bmp = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);

        bool isTiny = size <= 24;
        bool isSmall = size <= 32;
        float strokeW = isTiny ? 1.0f : Math.Max(1.25f, size * 0.022f);
        float insetPct = isTiny ? (strokeW * 0.5f / size * 100f) : 4f;
        float scale = size / 100f;

        using var squircle = BuildSquirclePath(size, insetPct, 22f);

        SKColor bgStart = lightModeVariant ? SKColor.Parse("#F1F5FD") : SKColor.Parse("#060A13");
        SKColor bgEnd = lightModeVariant ? SKColor.Parse("#DDE7FC") : SKColor.Parse("#111A30");
        using (var bgPaint = new SKPaint
        {
            IsAntialias = true,
            Shader = CreateLinear(new SKPoint(0, 0), new SKPoint(size, size), [bgStart, bgEnd])
        })
        {
            canvas.DrawPath(squircle, bgPaint);
        }

        if (!isSmall)
        {
            canvas.Save();
            canvas.ClipPath(squircle, antialias: true);

            using var cyanGlow = new SKPaint
            {
                IsAntialias = true,
                Shader = CreateRadial(
                    new SKPoint(size * 0.25f, size * 0.22f),
                    size * 0.56f,
                    [
                        lightModeVariant ? SKColor.Parse("#3006B6D4") : SKColor.Parse("#3C06B6D4"),
                        SKColors.Transparent
                    ])
            };
            canvas.DrawRect(0, 0, size, size, cyanGlow);

            using var violetGlow = new SKPaint
            {
                IsAntialias = true,
                Shader = CreateRadial(
                    new SKPoint(size * 0.80f, size * 0.82f),
                    size * 0.52f,
                    [
                        lightModeVariant ? SKColor.Parse("#2B7C3AED") : SKColor.Parse("#408B5CF6"),
                        SKColors.Transparent
                    ])
            };
            canvas.DrawRect(0, 0, size, size, violetGlow);

            using var scanPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1f, size * 0.007f),
                Color = lightModeVariant ? SKColor.Parse("#141D4ED8") : SKColor.Parse("#12E2E8F0")
            };
            canvas.DrawLine(size * 0.12f, size * 0.96f, size * 0.96f, size * 0.12f, scanPaint);

            canvas.Restore();
        }

        using (var rimPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeW,
            Shader = CreateLinear(
                new SKPoint(0, 0),
                new SKPoint(size, size),
                lightModeVariant
                    ? [SKColor.Parse("#2563EB"), SKColor.Parse("#0891B2"), SKColor.Parse("#7C3AED")]
                    : [SKColor.Parse("#38BDF8"), SKColor.Parse("#3B82F6"), SKColor.Parse("#A855F7")],
                [0f, 0.5f, 1f])
        })
        {
            canvas.DrawPath(squircle, rimPaint);
        }

        DrawMonogram(canvas, scale, darkBackground: !lightModeVariant, withGlow: !isSmall, microSize: isTiny);
        return bmp;
    }

    private static SKBitmap RenderTransparentMarkBitmap(int size, bool darkBackgroundTheme)
    {
        var bmp = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        DrawMonogram(canvas, size / 100f, darkBackground: darkBackgroundTheme, withGlow: size >= 64, microSize: size <= 24);
        return bmp;
    }

    private static void DrawMonogram(SKCanvas canvas, float scale, bool darkBackground, bool withGlow, bool microSize = false)
    {
        using var leftPillar = BuildLeftPillarPath(scale);
        using var rightPillar = BuildRightPillarPath(scale);
        using var chevron = microSize ? BuildMicroChevronPath(scale) : BuildChevronPath(scale);
        using var cursor = microSize ? BuildMicroCursorPath(scale) : BuildUnderscoreCursorPath(scale);

        if (withGlow)
        {
            using var glowPaint = new SKPaint
            {
                IsAntialias = true,
                Color = darkBackground ? SKColor.Parse("#4506B6D4") : SKColor.Parse("#252563EB"),
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(1.5f, 2.0f * scale))
            };
            canvas.DrawPath(chevron, glowPaint);
            canvas.DrawPath(cursor, glowPaint);
        }

        // H pillars: solid luminous cobalt/steel-blue on dark, crisp deep-navy-to-cobalt on light
        SKColor pillarA = darkBackground ? SKColor.Parse("#60A5FA") : SKColor.Parse("#1E3A8A");
        SKColor pillarB = darkBackground ? SKColor.Parse("#3B82F6") : SKColor.Parse("#1D4ED8");
        using (var pillarPaint = new SKPaint
        {
            IsAntialias = true,
            Shader = CreateLinear(new SKPoint(17f * scale, 21f * scale), new SKPoint(83f * scale, 79f * scale), [pillarA, pillarB])
        })
        {
            canvas.DrawPath(leftPillar, pillarPaint);
            canvas.DrawPath(rightPillar, pillarPaint);
        }

        // Central '>' Chevron Bridge: Neon Cyan
        SKColor chevA = darkBackground ? SKColor.Parse("#67E8F9") : SKColor.Parse("#0891B2");
        SKColor chevB = darkBackground ? SKColor.Parse("#06B6D4") : SKColor.Parse("#0284C7");
        using (var chevPaint = new SKPaint
        {
            IsAntialias = true,
            Shader = CreateLinear(new SKPoint(34f * scale, 36f * scale), new SKPoint(53f * scale, 64f * scale), [chevA, chevB])
        })
        {
            canvas.DrawPath(chevron, chevPaint);
        }

        // Core '_' Prompt Bar completing the H crossbar rhythm: Neon Cyan -> Violet Accent
        SKColor curA = darkBackground ? SKColor.Parse("#22D3EE") : SKColor.Parse("#0284C7");
        SKColor curB = darkBackground ? SKColor.Parse("#A855F7") : SKColor.Parse("#7C3AED");
        using (var curPaint = new SKPaint
        {
            IsAntialias = true,
            Shader = CreateLinear(new SKPoint(49.5f * scale, 60f * scale), new SKPoint(67.5f * scale, 60f * scale), [curA, curB])
        })
        {
            canvas.DrawPath(cursor, curPaint);
        }
    }

    private static SKBitmap RenderTrayBitmap(int size, bool forDarkTaskbar)
    {
        var bmp = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);

        float scale = size / 100f;
        using var squircle = BuildSquirclePath(size, 3f, 22f);

        using (var bg = new SKPaint
        {
            IsAntialias = true,
            Color = forDarkTaskbar ? SKColor.Parse("#090E1A") : SKColor.Parse("#F1F5F9")
        })
        {
            canvas.DrawPath(squircle, bg);
        }
        using (var rim = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1.0f, size * 0.05f),
            Color = forDarkTaskbar ? SKColor.Parse("#22D3EE") : SKColor.Parse("#1D4ED8")
        })
        {
            canvas.DrawPath(squircle, rim);
        }

        DrawMonogram(canvas, scale, darkBackground: forDarkTaskbar, withGlow: false, microSize: size <= 24);
        return bmp;
    }

    private static SKBitmap RenderHorizontalLogoBitmap(int width, int height, bool darkBackground, bool transparentBg)
    {
        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);

        if (transparentBg)
        {
            canvas.Clear(SKColors.Transparent);
        }
        else
        {
            using var bgPaint = new SKPaint
            {
                Shader = CreateLinear(
                    new SKPoint(0, 0),
                    new SKPoint(width, height),
                    darkBackground
                        ? [SKColor.Parse("#060911"), SKColor.Parse("#0F172A")]
                        : [SKColor.Parse("#F8FAFC"), SKColor.Parse("#E2E8F0")])
            };
            canvas.DrawRect(0, 0, width, height, bgPaint);
        }

        int iconSize = (int)(height * 0.72f);
        int iconX = (int)(height * 0.14f);
        int iconY = (height - iconSize) / 2;

        using (var iconBmp = RenderAppIconBitmap(iconSize, lightModeVariant: !darkBackground))
            canvas.DrawBitmap(iconBmp, iconX, iconY);

        float textX = iconX + iconSize + height * 0.14f;
        float maxTextWidth = width - textX - height * 0.16f;

        var typefaceBold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                           ?? SKTypeface.FromFamilyName("DejaVu Sans", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                           ?? SKTypeface.Default;
        var typefaceRegular = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Medium, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                              ?? SKTypeface.Default;

        float titleSize = height * 0.28f;
        using var titleFont = new SKFont(typefaceBold, titleSize);
        float measuredTitle = titleFont.MeasureText("H-Terminal");
        if (measuredTitle > maxTextWidth)
            titleFont.Size = titleSize * (maxTextWidth / measuredTitle);

        using var titlePaint = new SKPaint
        {
            IsAntialias = true,
            Shader = CreateLinear(
                new SKPoint(textX, 0),
                new SKPoint(textX + Math.Min(measuredTitle, maxTextWidth), 0),
                darkBackground
                    ? [SKColor.Parse("#F8FAFC"), SKColor.Parse("#38BDF8"), SKColor.Parse("#C084FC")]
                    : [SKColor.Parse("#0F172A"), SKColor.Parse("#1D4ED8"), SKColor.Parse("#7C3AED")],
                [0f, 0.65f, 1f])
        };
        canvas.DrawText("H-Terminal", textX, height * 0.50f, SKTextAlign.Left, titleFont, titlePaint);

        const string subText = "A Modern Cross-Platform Terminal Emulator";
        float subSize = height * 0.098f;
        using var subFont = new SKFont(typefaceRegular, subSize);
        float measuredSub = subFont.MeasureText(subText);
        if (measuredSub > maxTextWidth)
            subFont.Size = subSize * (maxTextWidth / measuredSub);

        using var subPaint = new SKPaint
        {
            IsAntialias = true,
            Color = darkBackground ? SKColor.Parse("#94A3B8") : SKColor.Parse("#475569")
        };
        canvas.DrawText(subText, textX + 2f, height * 0.69f, SKTextAlign.Left, subFont, subPaint);

        return bmp;
    }

    private static SKBitmap RenderVerticalLogoBitmap(int width, int height, bool darkBackground, bool transparentBg)
    {
        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);

        if (transparentBg)
        {
            canvas.Clear(SKColors.Transparent);
        }
        else
        {
            using var bgPaint = new SKPaint
            {
                Shader = CreateLinear(
                    new SKPoint(0, 0),
                    new SKPoint(width, height),
                    darkBackground
                        ? [SKColor.Parse("#060911"), SKColor.Parse("#0F172A")]
                        : [SKColor.Parse("#F8FAFC"), SKColor.Parse("#E2E8F0")])
            };
            canvas.DrawRect(0, 0, width, height, bgPaint);
        }

        int iconSize = (int)(width * 0.44f);
        int iconX = (width - iconSize) / 2;
        int iconY = (int)(height * 0.12f);

        using (var iconBmp = RenderAppIconBitmap(iconSize, lightModeVariant: !darkBackground))
            canvas.DrawBitmap(iconBmp, iconX, iconY);

        var typefaceBold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                           ?? SKTypeface.Default;
        var typefaceRegular = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Medium, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                              ?? SKTypeface.Default;

        using var titleFont = new SKFont(typefaceBold, height * 0.115f);
        using var titlePaint = new SKPaint
        {
            IsAntialias = true,
            Shader = CreateLinear(
                new SKPoint(width * 0.2f, 0),
                new SKPoint(width * 0.8f, 0),
                darkBackground
                    ? [SKColor.Parse("#F8FAFC"), SKColor.Parse("#38BDF8"), SKColor.Parse("#A855F7")]
                    : [SKColor.Parse("#0F172A"), SKColor.Parse("#1D4ED8"), SKColor.Parse("#7C3AED")],
                [0f, 0.6f, 1f])
        };
        canvas.DrawText("H-Terminal", width * 0.5f, height * 0.72f, SKTextAlign.Center, titleFont, titlePaint);

        using var subFont = new SKFont(typefaceRegular, height * 0.036f);
        using var subPaint = new SKPaint
        {
            IsAntialias = true,
            Color = darkBackground ? SKColor.Parse("#94A3B8") : SKColor.Parse("#475569")
        };
        canvas.DrawText("CROSS-PLATFORM ARABIC & PRO TERMINAL", width * 0.5f, height * 0.81f, SKTextAlign.Center, subFont, subPaint);

        return bmp;
    }

    private static SKBitmap RenderInstallerWizardBanner(int width, int height)
    {
        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);

        using var bgPaint = new SKPaint
        {
            Shader = CreateLinear(
                new SKPoint(0, 0),
                new SKPoint(width, height),
                [SKColor.Parse("#060911"), SKColor.Parse("#0F172A"), SKColor.Parse("#1E1B4B")],
                [0f, 0.55f, 1f])
        };
        canvas.DrawRect(0, 0, width, height, bgPaint);

        using var accentBar = new SKPaint
        {
            Shader = CreateLinear(new SKPoint(0, 0), new SKPoint(0, height), [SKColor.Parse("#06B6D4"), SKColor.Parse("#3B82F6"), SKColor.Parse("#A855F7")])
        };
        canvas.DrawRect(width - 4, 0, 4, height, accentBar);

        int iconSize = 104;
        using (var icon = RenderAppIconBitmap(iconSize, lightModeVariant: false))
            canvas.DrawBitmap(icon, (width - iconSize) / 2f, 44f);

        var typeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                       ?? SKTypeface.Default;
        using var titleFont = new SKFont(typeface, 20f);
        using var whitePaint = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#F8FAFC") };
        canvas.DrawText("H-Terminal", width / 2f, 182f, SKTextAlign.Center, titleFont, whitePaint);

        using var verFont = new SKFont(typeface, 11f);
        using var cyanPaint = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#22D3EE") };
        canvas.DrawText("v2.0.0", width / 2f, 202f, SKTextAlign.Center, verFont, cyanPaint);

        using var copyFont = new SKFont(SKTypeface.Default, 9.5f);
        using var mutedPaint = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#94A3B8") };
        canvas.DrawText("© 2026 Hayder Fuad", width / 2f, height - 22f, SKTextAlign.Center, copyFont, mutedPaint);

        return bmp;
    }

    private static SKBitmap RenderInstallerSmallBitmap(int width, int height)
    {
        var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        int s = Math.Min(width, height) - 4;
        using var icon = RenderAppIconBitmap(s, lightModeVariant: false);
        canvas.DrawBitmap(icon, (width - s) / 2f, (height - s) / 2f);
        return bmp;
    }

    private static SKBitmap RenderVisualAuditSheet()
    {
        int w = 1360, h = 840;
        var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColor.Parse("#111827"));

        using var labelFont = new SKFont(SKTypeface.Default, 15f);
        using var labelPaint = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#CBD5E1") };

        // Top Left: Dark panel
        using var darkPanel = new SKPaint { Color = SKColor.Parse("#070B14") };
        canvas.DrawRect(20, 20, 650, 420, darkPanel);
        canvas.DrawText("DARK THEME AUDIT (220 / 64 / 48 / 32 / 24 / 16px + TRAY)", 36, 48, SKTextAlign.Left, labelFont, labelPaint);

        using (var i220 = RenderAppIconBitmap(210, false)) canvas.DrawBitmap(i220, 36, 70);
        using (var i64 = RenderAppIconBitmap(64, false)) canvas.DrawBitmap(i64, 270, 74);
        using (var i48 = RenderAppIconBitmap(48, false)) canvas.DrawBitmap(i48, 350, 82);
        using (var i32 = RenderAppIconBitmap(32, false)) canvas.DrawBitmap(i32, 414, 90);
        using (var i24 = RenderAppIconBitmap(24, false)) canvas.DrawBitmap(i24, 462, 94);
        using (var i16 = RenderAppIconBitmap(16, false)) canvas.DrawBitmap(i16, 502, 98);
        using (var t32 = RenderTrayBitmap(32, true)) canvas.DrawBitmap(t32, 540, 90);
        using (var t16 = RenderTrayBitmap(16, true)) canvas.DrawBitmap(t16, 586, 98);

        using (var hDark = RenderHorizontalLogoBitmap(612, 136, darkBackground: true, transparentBg: true))
            canvas.DrawBitmap(hDark, 42, 290);

        // Top Right: Light panel
        using var lightPanel = new SKPaint { Color = SKColor.Parse("#F1F5F9") };
        using var darkLabelPaint = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#0F172A") };
        canvas.DrawRect(690, 20, 650, 420, lightPanel);
        canvas.DrawText("LIGHT THEME AUDIT (220 / 64 / 48 / 32 / 24 / 16px + TRAY)", 706, 48, SKTextAlign.Left, labelFont, darkLabelPaint);

        using (var l220 = RenderAppIconBitmap(210, true)) canvas.DrawBitmap(l220, 706, 70);
        using (var l64 = RenderAppIconBitmap(64, true)) canvas.DrawBitmap(l64, 940, 74);
        using (var l48 = RenderAppIconBitmap(48, true)) canvas.DrawBitmap(l48, 1020, 82);
        using (var l32 = RenderAppIconBitmap(32, true)) canvas.DrawBitmap(l32, 1084, 90);
        using (var l24 = RenderAppIconBitmap(24, true)) canvas.DrawBitmap(l24, 1132, 94);
        using (var l16 = RenderAppIconBitmap(16, true)) canvas.DrawBitmap(l16, 1172, 98);
        using (var lt32 = RenderTrayBitmap(32, false)) canvas.DrawBitmap(lt32, 1210, 90);
        using (var lt16 = RenderTrayBitmap(16, false)) canvas.DrawBitmap(lt16, 1256, 98);

        using (var hLight = RenderHorizontalLogoBitmap(612, 136, darkBackground: false, transparentBg: true))
            canvas.DrawBitmap(hLight, 712, 290);

        // Bottom: Vertical Logos + Transparent Mark + Installer Banner
        using (var vDark = RenderVerticalLogoBitmap(340, 340, darkBackground: true, transparentBg: false))
            canvas.DrawBitmap(vDark, 20, 465);
        using (var vLight = RenderVerticalLogoBitmap(340, 340, darkBackground: false, transparentBg: false))
            canvas.DrawBitmap(vLight, 390, 465);
        using (var mark = RenderTransparentMarkBitmap(240, true))
            canvas.DrawBitmap(mark, 780, 515);
        using (var wiz = RenderInstallerWizardBanner(164, 314))
            canvas.DrawBitmap(wiz, 1090, 478);

        return bmp;
    }

    private static void WriteSvgSources(string sourceDir)
    {
        const string defsBlock = """
            <defs>
              <linearGradient id="bgGradDark" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stop-color="#060A13"/>
                <stop offset="100%" stop-color="#111A30"/>
              </linearGradient>
              <linearGradient id="bgGradLight" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stop-color="#F1F5FD"/>
                <stop offset="100%" stop-color="#DDE7FC"/>
              </linearGradient>
              <linearGradient id="rimGradDark" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stop-color="#38BDF8"/>
                <stop offset="50%" stop-color="#3B82F6"/>
                <stop offset="100%" stop-color="#A855F7"/>
              </linearGradient>
              <linearGradient id="rimGradLight" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stop-color="#2563EB"/>
                <stop offset="50%" stop-color="#0891B2"/>
                <stop offset="100%" stop-color="#7C3AED"/>
              </linearGradient>
              <linearGradient id="pillarGradDark" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stop-color="#60A5FA"/>
                <stop offset="100%" stop-color="#3B82F6"/>
              </linearGradient>
              <linearGradient id="pillarGradLight" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stop-color="#1E3A8A"/>
                <stop offset="100%" stop-color="#1D4ED8"/>
              </linearGradient>
              <linearGradient id="chevronGradDark" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stop-color="#67E8F9"/>
                <stop offset="100%" stop-color="#06B6D4"/>
              </linearGradient>
              <linearGradient id="chevronGradLight" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stop-color="#0891B2"/>
                <stop offset="100%" stop-color="#0284C7"/>
              </linearGradient>
              <linearGradient id="cursorGradDark" x1="0%" y1="0%" x2="100%" y2="0%">
                <stop offset="0%" stop-color="#22D3EE"/>
                <stop offset="100%" stop-color="#A855F7"/>
              </linearGradient>
              <linearGradient id="cursorGradLight" x1="0%" y1="0%" x2="100%" y2="0%">
                <stop offset="0%" stop-color="#0284C7"/>
                <stop offset="100%" stop-color="#7C3AED"/>
              </linearGradient>
              <linearGradient id="textGradDark" x1="0%" y1="0%" x2="100%" y2="0%">
                <stop offset="0%" stop-color="#F8FAFC"/>
                <stop offset="65%" stop-color="#38BDF8"/>
                <stop offset="100%" stop-color="#C084FC"/>
              </linearGradient>
              <linearGradient id="textGradLight" x1="0%" y1="0%" x2="100%" y2="0%">
                <stop offset="0%" stop-color="#0F172A"/>
                <stop offset="65%" stop-color="#1D4ED8"/>
                <stop offset="100%" stop-color="#7C3AED"/>
              </linearGradient>
              <radialGradient id="cyanGlow" cx="25%" cy="22%" r="56%">
                <stop offset="0%" stop-color="#06B6D4" stop-opacity="0.24"/>
                <stop offset="100%" stop-color="#06B6D4" stop-opacity="0"/>
              </radialGradient>
              <radialGradient id="violetGlow" cx="80%" cy="82%" r="52%">
                <stop offset="0%" stop-color="#8B5CF6" stop-opacity="0.25"/>
                <stop offset="100%" stop-color="#8B5CF6" stop-opacity="0"/>
              </radialGradient>
            </defs>
            """;

        string monogramPathsDark = """
              <path d="M22.5 21 H27.5 Q29.5 21 29.5 23 V77 Q29.5 79 27.5 79 H19 Q17 79 17 77 V26.5 Z" fill="url(#pillarGradDark)"/>
              <path d="M72.5 21 H81 Q83 21 83 23 V73.5 L77.5 79 H72.5 Q70.5 79 70.5 77 V23 Q70.5 21 72.5 21 Z" fill="url(#pillarGradDark)"/>
              <path d="M34.5 36.5 H40.8 L51.8 48.2 Q53.4 50 51.8 51.8 L40.8 63.5 H34.5 Q33.3 63.5 34.3 61.9 L43.8 50 L34.3 38.1 Q33.3 36.5 34.5 36.5 Z" fill="url(#chevronGradDark)"/>
              <rect x="49.5" y="56" width="18" height="7.5" rx="2" fill="url(#cursorGradDark)"/>
            """;

        string monogramPathsLight = """
              <path d="M22.5 21 H27.5 Q29.5 21 29.5 23 V77 Q29.5 79 27.5 79 H19 Q17 79 17 77 V26.5 Z" fill="url(#pillarGradLight)"/>
              <path d="M72.5 21 H81 Q83 21 83 23 V73.5 L77.5 79 H72.5 Q70.5 79 70.5 77 V23 Q70.5 21 72.5 21 Z" fill="url(#pillarGradLight)"/>
              <path d="M34.5 36.5 H40.8 L51.8 48.2 Q53.4 50 51.8 51.8 L40.8 63.5 H34.5 Q33.3 63.5 34.3 61.9 L43.8 50 L34.3 38.1 Q33.3 36.5 34.5 36.5 Z" fill="url(#chevronGradLight)"/>
              <rect x="49.5" y="56" width="18" height="7.5" rx="2" fill="url(#cursorGradLight)"/>
            """;

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-icon.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="512" height="512">
            {defsBlock}
              <rect x="4" y="4" width="92" height="92" rx="22" fill="url(#bgGradDark)"/>
              <rect x="4" y="4" width="92" height="92" rx="22" fill="url(#cyanGlow)"/>
              <rect x="4" y="4" width="92" height="92" rx="22" fill="url(#violetGlow)"/>
              <line x1="12" y1="96" x2="96" y2="12" stroke="#E2E8F0" stroke-opacity="0.07" stroke-width="0.7"/>
              <rect x="4" y="4" width="92" height="92" rx="22" fill="none" stroke="url(#rimGradDark)" stroke-width="2.2"/>
            {monogramPathsDark}
            </svg>
            """, Encoding.UTF8);

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-icon-light.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="512" height="512">
            {defsBlock}
              <rect x="4" y="4" width="92" height="92" rx="22" fill="url(#bgGradLight)" stroke="url(#rimGradLight)" stroke-width="2.2"/>
            {monogramPathsLight}
            </svg>
            """, Encoding.UTF8);

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-mark-transparent.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="512" height="512">
            {defsBlock}
            {monogramPathsDark}
            </svg>
            """, Encoding.UTF8);

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-tray.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="64" height="64">
            {defsBlock}
              <rect x="3" y="3" width="94" height="94" rx="22" fill="#090E1A" stroke="#22D3EE" stroke-width="5"/>
            {monogramPathsDark}
            </svg>
            """, Encoding.UTF8);

        string hBadge = $"""
              <g transform="translate(18, 18) scale(1.24)">
                <rect x="4" y="4" width="92" height="92" rx="22" fill="url(#bgGradDark)" stroke="url(#rimGradDark)" stroke-width="2.2"/>
                {monogramPathsDark}
              </g>
            """;

        string hBadgeLight = $"""
              <g transform="translate(18, 18) scale(1.24)">
                <rect x="4" y="4" width="92" height="92" rx="22" fill="url(#bgGradLight)" stroke="url(#rimGradLight)" stroke-width="2.2"/>
                {monogramPathsLight}
              </g>
            """;

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-logo-horizontal-dark.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 720 160" width="1440" height="320">
            {defsBlock}
              <rect width="720" height="160" rx="16" fill="url(#bgGradDark)"/>
            {hBadge}
              <text x="166" y="84" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="45" font-weight="700" fill="url(#textGradDark)">H-Terminal</text>
              <text x="168" y="114" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="15.5" font-weight="500" fill="#94A3B8">A Modern Cross-Platform Terminal Emulator</text>
            </svg>
            """, Encoding.UTF8);

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-logo-horizontal-light.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 720 160" width="1440" height="320">
            {defsBlock}
              <rect width="720" height="160" rx="16" fill="url(#bgGradLight)"/>
            {hBadgeLight}
              <text x="166" y="84" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="45" font-weight="700" fill="url(#textGradLight)">H-Terminal</text>
              <text x="168" y="114" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="15.5" font-weight="500" fill="#475569">A Modern Cross-Platform Terminal Emulator</text>
            </svg>
            """, Encoding.UTF8);

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-logo-horizontal-transparent.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 720 160" width="1440" height="320">
            {defsBlock}
            {hBadge}
              <text x="166" y="84" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="45" font-weight="700" fill="url(#textGradDark)">H-Terminal</text>
              <text x="168" y="114" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="15.5" font-weight="500" fill="#94A3B8">A Modern Cross-Platform Terminal Emulator</text>
            </svg>
            """, Encoding.UTF8);

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-logo-vertical-dark.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 340 340" width="680" height="680">
            {defsBlock}
              <rect width="340" height="340" rx="24" fill="url(#bgGradDark)"/>
              <g transform="translate(96, 40) scale(1.48)">
                <rect x="4" y="4" width="92" height="92" rx="22" fill="url(#bgGradDark)" stroke="url(#rimGradDark)" stroke-width="2.2"/>
                {monogramPathsDark}
              </g>
              <text x="170" y="242" text-anchor="middle" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="38" font-weight="700" fill="url(#textGradDark)">H-Terminal</text>
              <text x="170" y="274" text-anchor="middle" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="12" font-weight="600" fill="#94A3B8">CROSS-PLATFORM ARABIC &amp; PRO TERMINAL</text>
            </svg>
            """, Encoding.UTF8);

        File.WriteAllText(Path.Combine(sourceDir, "h-terminal-logo-vertical-light.svg"), $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 340 340" width="680" height="680">
            {defsBlock}
              <rect width="340" height="340" rx="24" fill="url(#bgGradLight)"/>
              <g transform="translate(96, 40) scale(1.48)">
                <rect x="4" y="4" width="92" height="92" rx="22" fill="url(#bgGradLight)" stroke="url(#rimGradLight)" stroke-width="2.2"/>
                {monogramPathsLight}
              </g>
              <text x="170" y="242" text-anchor="middle" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="38" font-weight="700" fill="url(#textGradLight)">H-Terminal</text>
              <text x="170" y="274" text-anchor="middle" font-family="Segoe UI, Inter, DejaVu Sans, sans-serif" font-size="12" font-weight="600" fill="#475569">CROSS-PLATFORM ARABIC &amp; PRO TERMINAL</text>
            </svg>
            """, Encoding.UTF8);
    }

    private static void SavePng(SKBitmap bmp, string path)
    {
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        using var fs = File.Create(path);
        data.SaveTo(fs);
    }

    private static void SaveMultiSizeIco(IReadOnlyList<SKBitmap> frames, string path)
    {
        var encodedFrames = new List<(int Width, int Height, byte[] PngBytes)>(frames.Count);
        foreach (var bmp in frames)
        {
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            encodedFrames.Add((bmp.Width, bmp.Height, data.ToArray()));
        }

        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);

        bw.Write((ushort)0);
        bw.Write((ushort)1);
        bw.Write((ushort)encodedFrames.Count);

        int offset = 6 + (16 * encodedFrames.Count);
        foreach (var f in encodedFrames)
        {
            bw.Write((byte)(f.Width >= 256 ? 0 : f.Width));
            bw.Write((byte)(f.Height >= 256 ? 0 : f.Height));
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)f.PngBytes.Length);
            bw.Write((uint)offset);
            offset += f.PngBytes.Length;
        }

        foreach (var f in encodedFrames)
            bw.Write(f.PngBytes);
    }

    private static void SaveRgb24Bmp(SKBitmap bmp, string path)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        int rowBytes = ((w * 3 + 3) / 4) * 4;
        int imgSize = rowBytes * h;
        int fileSize = 54 + imgSize;

        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);

        bw.Write((byte)'B');
        bw.Write((byte)'M');
        bw.Write((uint)fileSize);
        bw.Write((uint)0);
        bw.Write((uint)54);

        bw.Write((uint)40);
        bw.Write((int)w);
        bw.Write((int)h);
        bw.Write((ushort)1);
        bw.Write((ushort)24);
        bw.Write((uint)0);
        bw.Write((uint)imgSize);
        bw.Write((int)2835);
        bw.Write((int)2835);
        bw.Write((uint)0);
        bw.Write((uint)0);

        byte[] rowBuf = new byte[rowBytes];
        for (int y = h - 1; y >= 0; y--)
        {
            Array.Clear(rowBuf);
            for (int x = 0; x < w; x++)
            {
                SKColor c = bmp.GetPixel(x, y);
                int idx = x * 3;
                rowBuf[idx + 0] = c.Blue;
                rowBuf[idx + 1] = c.Green;
                rowBuf[idx + 2] = c.Red;
            }
            bw.Write(rowBuf);
        }
    }
}
