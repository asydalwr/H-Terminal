# تقرير الاختبارات الشامل والتحقق الميداني (`TEST_REPORT_AR.md`)

**تاريخ التنفيذ:** 2026-12-01  
**بيئة التشغيل الفعلية:** Windows Server 2022 Datacenter (`Microsoft Windows NT 10.0.20348.0`, Build `20348`, x64) + .NET SDK `8.0.428` + Inno Setup 6.7.1  
**أمر البناء والاختبار:** `pwsh -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release` (`0 Error(s)`، `0 Warning(s)`)

---

## 1. ملخص النتائج الإجمالية (52 / 52 اختبار xUnit ناجح)

| مجموعة الاختبارات | إجمالي الحالات | ناجح | فاشل | الزمن المسجل |
|---|---|---|---|---|
| `HTerminal.UnitTests` (الوحدة + VT + الأمان + DirectWrite + WPF UI) | 21 | **21** | 0 | 4.46 ثانية |
| `HTerminal.ArabicTests` (العربية + UAX #9 + التشكيل + النسخ الجزئي/الكلي) | 20 | **20** | 0 | 5.37 ثانية |
| `HTerminal.IntegrationTests` (ConPTY + Shells + التوافق) | 7 | **7** | 0 | 33.28 ثانية |
| `HTerminal.PerformanceTests` (الضغط والسرعة و DirectWrite) | 4 | **4** | 0 | 7.45 ثانية |
| **الإجمالي العام لـ xUnit** | **52** | **52** | **0** | **~50.6 ثانية** |

---

## 2. تفاصيل ما تم اختباره فعلياً

### 2.1 اختبارات `HTerminal.UnitTests` (21 اختباراً)
- **محلل VT (`VtParserAndStateTests` — 9 اختبارات)**:
  - تمرير تيار مجزأ بايتاً تلو بايت (UTF-8 عربي + TrueColor SGR).
  - صيغة ألوان ISO `38:2::R:G:B` والتسطير المزدوج `4:2`.
  - الحفاظ على الشاشة الرئيسية عند التبديل إلى Alternate Screen (`?1049h/l`).
  - سلاسل OSC للعنوان `OSC 0/2` مع نص عربي يحتوي `U+061C` (`0x9C`) دون انقطاع، وروابط `OSC 8`، ومسار العمل `OSC 9;9`.
  - تجاهل `DCS` (`ESC P ... ESC \`) دون تسرب، ودعم `ICH/@`, `DCH/P`, `REP/b`, `DSR 6n`, `DEC Line Drawing`, والمحارف العريضة (`🚀` بعرض خليتين)، و DEC Private Modes، وذاكرة Ring Buffer `O(1)`.
- **الإدخال والأمان والإعدادات (`InputEncoderAndSecurityTests` — 8 اختبارات)**:
  - الحفاظ على الأوامر العربية بدون عكس، دعم `Ctrl+Break` والمعدلات والماوس SGR، و Bracketed Paste.
  - كشف اللصق متعدد الأسطر وحقن المسارات وصور الخلفية، وتنظيف ألوان CSS في التصدير HTML، واكتشاف روابط HTTP الآمنة فقط.
  - استبعاد كلمات المرور و `Authorization: Bearer` من `HistoryService` ومسح السجل.
  - استنساخ الإعدادات واستعادة اللوحات المقسمة ومجلدات العمل في `SessionRestoreService`.
- **DirectWrite والواجهة الرسومية (`WpfUiAndDirectWriteTests` — 4 اختبارات على STA Thread)**:
  - التحقق من `DirectWriteInterop.IsAvailable` و `FontSupportsArabic("Segoe UI" / "Courier New")` وقياس `"السَّلَامُ عَلَيْكُمْ وَرَحْمَةُ اللَّهِ"` عبر `dwrite.dll`.
  - رسم نص عربي متعدد الألوان (`\x1b[32mمرحبا\x1b[0m \x1b[31mالعالم\x1b[0m`) ومختلط داخل `TerminalViewportControl` عبر `RenderTargetBitmap`.
  - التحقق من ملكية اللوحات الورقية في `PaneNode.Split` وإعادة بناء `SplitPaneHost` دون أخطاء أب منطقي.
  - تحليل اختصارات لوحة المفاتيح القابلة للتعديل (`MainWindow.TryParseGesture`).

### 2.2 اختبارات اللغة العربية (`HTerminal.ArabicTests` — 20 اختباراً)
- التحقق من الحفاظ التام على النص المنطقي عند النسخ الكلي والجزئي لعبارات:
  - `"مرحبا بالعالم"`, `"Hello مرحبا 123"`, `"المستخدم: Hayder"`, `"C:\Users\Hayder\Desktop"`, `"اكتب الأمر التالي: Get-ChildItem"`, `"السَّلَامُ عَلَيْكُمْ وَرَحْمَةُ اللَّهِ"`, `"العدد ١٢٣٤٥ و 67890"`, `"الموقع: https://learn.microsoft.com/windows"`, `"Hello (مرحبا) العالم"`, `"النص (بين أقواس) [ومربعات]"`, `"المسار: \"C:\\Users\\حيدر\\Desktop\""`, `"🚀 مرحبا بالعالم"`.
- اختبار التشكيل السياقي، `لا/بلا` Ligatures، شفافية الحركات، الحروف الفارسية والكردية والأردية (`پ چ ژ گ ڤ ہ`)، قاعدة `N0` للأقواس المزدوجة، وحماية أزواج البدائل والتشكيل عند التحديد الجزئي.

### 2.3 اختبارات ConPTY الحية (`HTerminal.IntegrationTests` — 7 اختبارات)
- `CMD`: تشغيل `cmd.exe` وقراءة `H-TERMINAL-OK مرحبا` عبر ConPTY بدون تسرب للعملية الأب.
- `Windows PowerShell 5.1`: جلسة تفاعلية مع متغيرات البيئة وتغيير الحجم `Resize(72, 20)` والتحقق من `$Host.UI.RawUI.WindowSize.Width = 72` والخروج.
- `PowerShell 7+`: تشغيل `pwsh.exe` وإخراج النص العربي `PWSH7-مرحبا بالعالم`.
- `Git Bash`: تشغيل `bash.exe` والتحقق من المخرجات.
- الجلسات المتزامنة (3 جلسات ConPTY معاً) + `Ctrl+C` + إنهاء شجرة العمليات (`TerminateStuckProcess`).
- `ShellDiscovery` + `WindowsVersionCompatibility` + `DwmBackdropHelper`.

### 2.4 اختبارات الأداء (`HTerminal.PerformanceTests` — 4 اختبارات)
- معالجة 1,000,000 حرف في `VtParser` + `TerminalState`: **~1 ثانية** (`554ms`–`1s`).
- تمرير 50,000 سطر في Ring Buffer محدود بـ 10,000 سطر مع قراءة `O(1)`: **747ms**.
- تخطيط 10,000 سطر عربي مختلط: **772ms**.
- 500 عملية قياس عربية عبر DirectWrite COM (`dwrite.dll`): **~1 ثانية** (`337ms`–`1s`).

---

## 3. نتائج اختبار الحزم والمُثبّت الفعلي (`verify-release.ps1`)

تم تشغيل سكريبت التحقق الفعلي على النظام باستخدام **UI Automation (`UIAutomationClient`)**:
1. **النسخة المحمولة `H-Terminal.exe` (`win-x64`)**:
   - التشغيل بنجاح بدون نافذة استرداد أخطاء (`Title=H-Terminal`).
   - التحقق من وجود حقل الأوامر السريعة `QuickCommandInput` وزر فتح تبويب جديد `＋` وتنفيذ فتح تبويب ثانٍ وإرسال أمر PowerShell باللغة العربية `Write-Output "VERIFY-OK مرحبا"` ثم الإغلاق السلس بـ `CloseMainWindow()`.
2. **ملف التثبيت `H-Terminal-Setup-x64.exe`**:
   - نجاح التثبيت عبر Inno Setup (`ExitCode = 0`).
   - التحقق من وجود `H-Terminal.exe` و `unins000.exe` في مجلد التثبيت.
   - التحقق من إنشاء اختصار قائمة البدء (`Start Menu\Programs\H-Terminal\H-Terminal.lnk`) واختصار سطح المكتب (`Desktop\H-Terminal.lnk`) ومفتاح سجل الإزالة `Uninstall`.
   - تشغيل التطبيق المُثبّت والتحقق منه عبر UI Automation (تبويب ثانٍ + أمر عربي + إغلاق سلس).
   - تشغيل `unins000.exe` والتحقق من إزالة التطبيق والاختصارات نظيفاً (`Uninstaller removed application cleanly: True`).

---

## 4. قيود التغطية وما لم يُختبر مباشرة في هذه البيئة

- **مؤثرات Windows 11 الخاصة (Mica / MicaAlt / Acrylic / Rounded Corners)**: بيئة الاختبار الحالية هي Windows Server 2022 (Build `20348`)؛ لذلك تم التحقق فعلياً من مسار **Feature Detection والتراجع الآمن (Fallback)** وإطفاء/تفعيل `DWMWA_USE_IMMERSIVE_DARK_MODE`، بينما مسارات `DWMWA_SYSTEMBACKDROP_TYPE` (Build `22621+`) و `DWMWA_WINDOW_CORNER_PREFERENCE` (Build `22000+`) لم تُشغّل على جهاز Windows 11 22H2/23H2/24H2 فعلي في هذه الجلسة.
- **معمارية `win-arm64`**: تم تجميع ونشر `H-Terminal-win-arm64-Portable.zip` بنجاح، ولكن لم تُشغّل الملفات التنفيذية لـ ARM64 لكون الجهاز المضيف `x64`.
- **توزيعة WSL الفعلية**: تم التحقق من `wsl.exe` واكتشاف التوزيعات في الكود؛ لم تُشغّل جلسة Linux فعلية لعدم وجود توزيعة WSL مثبتة ومُعدّة مسبقاً على الخادم.
- **النقر البشري التفاعلي المطوّل بالماوس/IME في جلسة مصورة**: تم التحقق من العرض عبر `RenderTargetBitmap` ومن التبويبات والأوامر عبر `UIAutomationClient`، بينما تجربة الكتابة اليدوية المطوّلة بلوحة مفاتيح عربية لم تُقَم بصرياً من مستخدم بشري.
