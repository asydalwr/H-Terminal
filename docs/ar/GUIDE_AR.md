# الدليل الكامل لتشغيل وتطوير H-Terminal (النسخة العربية)

**إعداد:** Hayder Fuad | **التواصل:** `+967776797221` | **الإصدار:** `2.0.0`

---

## 1. ملخص التطوير والتحويل إلى نظام متعدد المنصات

تم إعادة هندسة مشروع **H-Terminal** ليعمل كمحاكي طرفية احترافي على نظامي **Windows** و**Linux** مع الحفاظ التام على نسخة Windows الأصلية (`WPF + ConPTY + DirectWrite`) وإطلاق نسخة Linux الأصلية (`Avalonia 12.2.0 + POSIX PTY + HarfBuzzSharp + SkiaSharp`).

### الطبقات البرمجية المشتركة والخاصة بالنظام:
- `HTerminal.Core`: النماذج المشتركة، واجهات `ITerminalPtyProcess` و`PtyBackendRegistry`، والمسارات القياسية للنظامين (`AppPaths` و`AppMetadata`).
- `HTerminal.Engine`: محاكي VT100/ANSI/TrueColor، الشاشة البديلة (`vim`/`htop`)، وسجل التمرير.
- `HTerminal.Arabic`: معالجة Unicode والعربية (UAX #9 + تجميع العناقيد Grapheme Clusters + منع عكس النصوص عند النسخ).
- `HTerminal.Platform.Windows`: محرك Windows ConPTY وإدارة Job Objects واكتشاف PowerShell/CMD/WSL.
- `HTerminal.Platform.Linux`: محرك POSIX PTY الأصلي (`openpty`/`posix_openpt` + `fork`/`setsid`/`execve` بدون تخصيص ذاكرة + `termios IUTF8` + `poll`) واكتشاف التوزيعات الـ 15 وبيئات سطح المكتب (`GNOME`, `KDE Plasma`, `XFCE`) وخوادم العرض (`Wayland` / `X11`) والـ Shells (`Bash`, `Zsh`, `Fish`, `Dash`, `Nushell`, `PowerShell`).
- `HTerminal.Linux.App`: واجهة Linux الرسمية عبر `Avalonia UI` ومحرك رسم النصوص العربية عبر `HarfBuzzSharp` و`SkiaSharp`.
- `HTerminal.Plugins` و`HTerminal.Diagnostics`: دعم الإضافات البرمجية وسجل التشخيص المحلي المنظّم بصيغة `JSONL`.

## 2. اختصارات لوحة المفاتيح الافتراضية

| الاختصار | الوظيفة |
|---|---|
| `Ctrl+Shift+T` | فتح تبويب Shell جديد |
| `Ctrl+Shift+N` | فتح نافذة مستقلة جديدة |
| `Ctrl+Shift+W` | إغلاق اللوحة أو التبويب النشط |
| `Alt+Shift+D` | تقسيم اللوحة عمودياً |
| `Alt+Shift+E` | تقسيم اللوحة أفقياً |
| `Ctrl+Shift+P` | فتح لوحة الأوامر (Command Palette) |
| `Ctrl+F` | فتح شريط البحث داخل المخرجات |
| `Ctrl+Shift+C` / `Ctrl+Shift+V` | نسخ / لصق آمن من الحافظة |
| `Ctrl+` `+` / `-` / `0` | تكبير / تصغير / استعادة حجم الخط |
| `F11` | وضع ملء الشاشة (Linux) |
