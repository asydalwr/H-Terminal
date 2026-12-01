# تقرير التقييم الهندسي للتحويل متعدد الأنظمة (`CROSS_PLATFORM_AUDIT_AR.md`)

**المشروع:** H-Terminal  
**المالك والمبرمج:** Hayder Fuad (`+967776797221`)  
**التاريخ:** 2026-12-01  

---

## 1. تقييم البنية الحالية وقابلية إعادة الاستخدام

| الطبقة الحالية | إطار الهدف الحالي | جاهزية Linux | الإجراء المعماري المطلوب |
|---|---|---|---|
| `HTerminal.Core` | `net8.0` | جاهز | إضافة واجهات التجريد `ITerminalPtyProcess`, `IShellDiscoveryProvider`, `IPlatformCapabilityProvider`, `PtyBackendRegistry`. |
| `HTerminal.Arabic` | `net8.0` | جاهز | إبقاء المحرك المشترك وإضافة تكامل HarfBuzz لـ Linux مع DirectWrite في Windows. |
| `HTerminal.Configuration` | `net8.0` | يحتاج XDG | دعم مسارات XDG (`~/.config/hterminal`, `~/.local/share/hterminal`) على Linux مع إبقاء `%LocalAppData%\HTerminal` في Windows. |
| `HTerminal.Engine` | `net8.0-windows10.0.19041.0` | **مقيد بـ Windows** | فك الارتباط بـ `HTerminal.Platform.Windows` وتحويله إلى `net8.0` النقي عبر `ITerminalPtyProcess`. |
| `HTerminal.Services` | `net8.0-windows10.0.19041.0` | **مقيد بـ Windows** | فك الارتباط بـ `HTerminal.Platform.Windows` وتحويله إلى `net8.0` عبر `IShellDiscoveryProvider`. |
| `HTerminal.Platform.Windows` | `net8.0-windows10.0.19041.0` | خاص بـ Windows | تطبيق `ITerminalPtyProcess` و `IShellDiscoveryProvider` دون تغيير سلوك ConPTY أو DWM الحالي. |
| `HTerminal.Rendering` و `HTerminal.App` | `net8.0-windows10.0.19041.0` (WPF) | خاص بـ Windows | **الاحتفاظ الكامل بنسخة Windows WPF** وتزويدها بنافذة `About` والملحقات والتسجيل وتعدد النوافذ. |

---

## 2. تقييم إطار الواجهة لـ Linux (`Avalonia UI` مقابل البدائل)

- **البديل 1 (WPF)**: يعمل حصرياً على Windows ولا يدعم Linux (X11/Wayland).
- **البديل 2 (GTK# / GtkSharp)**: يواجه فجوات توافق حديثة مع Wayland و.NET 8/9 والاعتماديات الرسومية الموزعة.
- **الخيار المعتمد (`Avalonia UI 12.2.0` + `SkiaSharp` + `HarfBuzzSharp`)**:
  - يدعم `.NET 8.0 LTS` رسمياً تحت **MIT License**.
  - يعمل على Linux (X11 و Wayland) عبر بيئات **GNOME و KDE Plasma و XFCE** وكذلك Windows/macOS.
  - يوفّر تكاملاً أصيلاً مع **HarfBuzz (`HarfBuzzSharp`) و Skia/FreeType** لتشكيل النصوص العربية والتشكيل والـ Ligatures والـ Emoji بدقة عالية.
  - يتيح أيضاً تشغيل **اختبارات واجهة ورسم HarfBuzz بدون شاشة (`Avalonia.Headless.XUnit`)** آلياً.

---

## 3. المكونات الجديدة المطلوب بناؤها

1. **`HTerminal.Diagnostics`** (`net8.0`): تسجيل منظم (`StructuredLogger`) واسترداد الأعطال وتصاريح التشخيص.
2. **`HTerminal.Plugins`** (`net8.0`): بنية إضافات (`IHTerminalPlugin`, `PluginManager`) تدعم إضافات مدمجة وخارجية.
3. **`HTerminal.Platform.Linux`** (`net8.0`): `LinuxPtyProcess` (`openpty`, `fork`, `setsid`, `TIOCSCTTY`, `TIOCSWINSZ`, `termios`, `poll`, `execvp`, `waitpid`, `kill`), `LinuxShellDiscovery` (Bash, Zsh, Fish, Dash, Sh, Nu, pwsh), `LinuxEnvironmentDetector` (قراءة `/etc/os-release` و XDG Desktop و Wayland/X11).
4. **`HTerminal.Linux.App`** (`net8.0` Avalonia UI + HarfBuzz/Skia): محاكي طرفية كامل لنظام Linux + نافذة About + الإعدادات + السمات + التبويبات + تقسيم الشاشات + السحب والإفلات + القوائم.
5. **حزم Linux و GitHub Actions CI**: قوالب AppImage, DEB, RPM, Flatpak, Arch PKGBUILD، واختبارات متكاملة عبر CI (مع التوضيح الصريح أن البيئة المحلية هي Windows Server 2022 بدون Docker Daemon أو WSL فعّال).
