# تقرير الفحص الهندسي الشامل لمشروع H-Terminal (`PROJECT_AUDIT_AR.md`)

**تاريخ الفحص:** 2026-12-01  
**بيئة الفحص الفعلية:** Windows Server 2022 Datacenter (OS Build `20348`, x64) + .NET SDK `8.0.428` (مع توفر `.NET 8/9/10/11 SDKs`) + Inno Setup 6 (`ISCC.exe`) + WiX Toolset v3.14  
**الحالة المبدئية للمستودع قبل التعديل:** تم أخذ نسخة احتياطية كاملة في `backup/H-Terminal-Original-Backup.zip`.

---

## 1. البنية الحالية للمشروع والتقنيات المستخدمة

### 1.1 الحل (`H-Terminal.sln`) والمشاريع
يتكون المشروع من 8 مشاريع مصدر تحت `src/` و 4 مشاريع اختبارات تحت `tests/`:

| الطبقة / المشروع | إطار الهدف (`TargetFramework`) | المسؤولية الحالية |
|---|---|---|
| `HTerminal.Core` | `net8.0` | النماذج الأساسية: `TerminalCell`, `TerminalColor`, `TerminalProfile`, `TerminalTheme`, `AppSettings`, `ColorPalette` |
| `HTerminal.Platform.Windows` | `net8.0-windows10.0.19041.0` | واجهات Win32 P/Invoke (`NativeMethods`)، تشغيل `ConPtyProcess`، فحص توافق النظام (`WindowsVersionCompatibility`)، مؤثرات DWM (`DwmBackdropHelper`)، اكتشاف Shells (`ShellDiscovery`) |
| `HTerminal.Arabic` | `net8.0` | معالجة العربية: `ArabicUnicode`, `ArabicJoiningTable`, `ArabicShaper`, `BidiEngine`, `ArabicTextLayoutEngine` |
| `HTerminal.Engine` | `net8.0-windows10.0.19041.0` | محلل الأوامر الطرفية `VtParser`، حالة الطرفية `TerminalState`، الذاكرة الحلقية `TerminalBuffer`، ترميز الإدخال `InputEncoder`، إدارة الجلسة `TerminalSession` |
| `HTerminal.Configuration` | `net8.0` | الإعدادات `SettingsService`، السمات `ThemeCatalog`، سجل الأوامر `HistoryService`، استعادة الجلسات `SessionRestoreService` |
| `HTerminal.Services` | `net8.0-windows10.0.19041.0` | الحماية `SecurityGuard`، كاشف الروابط `UrlDetector`، التصدير `ExportService`، دمج الملفات الشخصية `ProfileService` |
| `HTerminal.Rendering` | `net8.0-windows10.0.19041.0` (WPF) | عنصر العرض الرسومي `TerminalViewportControl` |
| `HTerminal.App` | `net8.0-windows10.0.19041.0` (WinExe/WPF) | النوافذ `MainWindow`, `SettingsWindow`، شجرة التقسيم `PaneNode`, `SplitPaneHost`، ملف `app.manifest` |
| `tests/*` | `net8.0` / `net8.0-windows10.0.19041.0` | `HTerminal.UnitTests`, `HTerminal.ArabicTests`, `HTerminal.IntegrationTests`, `HTerminal.PerformanceTests` |

### 1.2 المكتبات والاعتماديات
- الاعتماد في الإنتاج بالكامل على `.NET 8.0 LTS` و `WPF (PresentationCore / PresentationFramework / WindowsBase)` و Win32 Native APIs (`kernel32.dll`, `ntdll.dll`, `dwmapi.dll`) بدون اعتماديات طرف ثالث في التطبيق الرئيسي.
- مشاريع الاختبارات تستخدم `Microsoft.NET.Test.Sdk 17.11.1` و `xunit 2.9.2` و `xunit.runner.visualstudio 2.8.2`.
- إعدادات `Directory.Build.props`: C# 12.0، `Nullable=enable`، `ImplicitUsings=enable`، `TreatWarningsAsErrors=false`.

---

## 2. نتائج التشغيل الفعلي المبدئي قبل التعديل (Baseline Verification)

على عكس ما ورد في تقارير `docs/BUILD_REPORT.md` و `docs/TEST_REPORT.md` (التي أُعدّت سابقاً على بيئة Linux دون تشغيل فعلي)، تم تشغيل البناء والاختبارات فعلياً على Windows:
- **نتيجة `dotnet build H-Terminal.sln -c Release --no-restore`**: نجح التجميع (`0 Error(s)`، `0 Warning(s)`).
- **نتيجة `dotnet test H-Terminal.sln -c Release --no-build`**: **فشل التشغيل العام (Exit Code = 1)** بسبب فشل اختبارين حرجين:
  1. `HTerminal.UnitTests` (نجح 9 / **فشل 1**): فشل اختبار `OscSequences_SetWindowTitleAndHyperlinks` في التحقق من `HyperlinkId > 0`.
  2. `HTerminal.IntegrationTests` (نجح 2 / **فشل 1**): فشل اختبار `ConPty_RunsRealCmdAndEchoesArabicText`؛ بل تسرّب إخراج `H-TERMINAL-OK ?????` مباشرة إلى `stdout` الخاص بمُشغّل الاختبارات بينما بقي مخزن `TerminalBuffer` فارغاً (`\r\n...`)!
  3. `HTerminal.ArabicTests`: نجح 14/14 (لكنه يغطي حالات محدودة فقط ولا يختبر التحديد الجزئي أو تزامن الخلايا أو DirectWrite).
  4. `HTerminal.PerformanceTests`: نجح 2/2 (اختبار 1M حرف في 597ms، و10k سطر عربي في 263ms).

---

## 3. المكونات التي تعمل مقابل المكونات المعطلة أو الناقصة

### المكونات العاملة جزئياً
- هيكل الحل وفصل الطبقات وإعدادات JSON الذرية (`SettingsService.Save` عبر ملف `.tmp`).
- اكتشاف Shells الأساسي في `ShellDiscovery` (PowerShell 7, Windows PowerShell 5.1, CMD, Git Bash, WSL) وفحص التوافق عبر `RtlGetVersion` و `NativeLibrary.TryGetExport`.
- تحويلات SGR الأساسية والألوان (16 / 256 / TrueColor) وفك ترميز UTF-8 التدريجي في `VtParser.HandleGround`.
- الحارس الأمني الأساسي `SecurityGuard` (تحذير اللصق متعدد الأسطر وفحص الروابط `http/https`).

### المكونات المعطلة أو التي تحتوي على أخطاء جسيمة
1. **محرك ConPTY (`ConPtyProcess.cs`)** — يعاني من خطأ تهيئة جذري يسبب تسرب I/O إلى العملية الأب.
2. **التبديل بين التبويبات وتقسيم الشاشات (`TerminalViewportControl.cs` + `PaneNode.cs`)** — يتوقف الرسم تماماً بعد أول تبديل تبويب، وتتحطم مراجع اللوحة النشطة عند التقسيم!
3. **عرض النصوص العربية وتزامن الشبكة (`TerminalViewportControl.cs` + `HTerminal.Arabic`)** — ازدواجية التشكيل (Presentation Forms-B قبل DirectWrite) وانفصال إحداثيات الأعمدة والمؤشر والتحديد والروابط عن العرض الفعلي.
4. **مفسر `VtParser` وحالة الطرفية `TerminalState`** — فشل في OSC 8، وتجاهل أوامر VT حيوية لتطبيقات ConPTY التفاعلية، وخطر Deadlock.
5. **واجهة الإعدادات واختصارات لوحة المفاتيح (`MainWindow`, `SettingsWindow`)** — عدة عناصر شكلية أو غير مكتملة أو تسبب فقدان الإعدادات.

---

## 4. الأخطاء البرمجية الحرجة المكتشفة (مصنفة حسب الجذر الهندسي)

### 4.1 أخطاء ConPTY و Native Windows APIs (`ConPtyProcess.cs`, `NativeMethods.cs`)
1. **غياب `STARTF_USESTDHANDLES` (`0x00000100`) في `STARTUPINFOEX.StartupInfo.dwFlags`**:
   - **الأثر الفعلي المثبت**: عند تشغيل `ConPtyProcess` من عملية تملك Console أو StdHandles (مثل `dotnet test` أو Shell أب)، يرث الطفل (`cmd.exe`/`pwsh.exe`) مقابض الإدخال والإخراج من العملية الأب بدلاً من تهيئة مقابض ConPTY، فيتسرب الإخراج مثل `DIAG_HELLO_CONPTY` إلى الأب ولا يصل إلى `OutputStream`!
   - **التشخيص**: عند إضافة `dwFlags = STARTF_USESTDHANDLES` مع بقاء `hStdInput/Output/Error = IntPtr.Zero` و `bInheritHandles = false`، تم عزل الطفل تماماً داخل ConPTY والتقطت `OutputStream` كامل مخرجات `pwsh.exe` و `cmd.exe` بالـ VT واللغة العربية.
2. **وجود بايتين صفريين خام (`0x00` Raw NUL Byte) داخل الكود المصدري لـ `ConPtyProcess.cs` (السطران 339 و 341)**:
   - في دالة `BuildUnicodeEnvironmentBlock`، يحتوي الملف على بايت `0x00` فعلي بين علامتي الاقتباس المفردتين بدلاً من تسلسل الهروب الصحيح `'\0'`، مما جعل أدوات التحليل تعتبر الملف ثنائياً (Binary) ويُعرّضه للفساد في المحررات وأدوات الدمج.
3. **ترتيب التخلص من المقابض وإغلاق ConPTY (`ConPtyProcess.Dispose`) + سباق تزامن `WaitForSingleObject`**:
   - يتم استدعاء `InputStream.Dispose()` و `OutputStream.Dispose()` **قبل** `ClosePseudoConsole(_hPC)`؛ وفق توثيق Microsoft الرسمي، يجب الحفاظ على قراءة `outPipeRead` مفتوحة وتفريغها حتى ينتهي `ClosePseudoConsole` وإلا قد يحدث Deadlock إذا امتلأ مخزن الأنبوب!
   - كذلك يتم استدعاء `CloseHandle(_hProcess)` بينما خيط `MonitorProcessExitAsync` لا يزال عالقاً في `WaitForSingleObject(_hProcess, INFINITE)` — وهو سباق خطير (Handle Recycling Race / Undefined Behavior).
   - استخدام `isAsync: false` في `FileStream` يجعل `OutputStream.ReadAsync` يحجز خيطاً من ThreadPool في `ReadFile` المتزامن دون قابلية للإلغاء عبر `CancellationToken`.
   - دالة `Terminate()` تستدعي `TerminateProcess(_hProcess, 1)` فقط دون إنهاء شجرة العمليات الأبناء عبر `TerminateJobObject(_hJob, 1)`.
   - تمرير `sa.bInheritHandle = true` في `CreatePipe` مع `bInheritHandles = false` غير ضروري ويسبب تسرب مقابض الأنابيب لأي عملية فرعية أخرى تُنشأ في نفس التطبيق.
4. **إرسال Ctrl+C و Ctrl+Break والإشارات التفاعلية**:
   - `InputEncoder` لا يدعم `Ctrl+Break` (`Key.Cancel` / `Key.Pause`) أو رموز التحكم المتقدمة ومفاتيح الأسهم مع Modifiers (`Alt+Arrow`, `Ctrl+Arrow`) وفق مواصفات xterm/ConPTY.

### 4.2 أخطاء VT Parser و TerminalState و TerminalBuffer
1. **خطأ C# Hex Escape في اختبار `VtParserAndStateTests.cs:59` وخلل OSC في `VtParser.cs`**:
   - في الاختبار: `"\x07Docs"` يترجمها المصرّف إلى الحرف `U+007D` (`}`) متبوعاً بـ `ocs` لأن `D` رقم ست عشري!
   - الأخطر في `VtParser.cs:326`: فحص `if (b == 0x07 || b == 0x9C)` داخل `HandleOscString` يقطع أي سلسلة OSC تحتوي على نص UTF-8 عربي أو رموز تحتوي بايت `0x9C` مثل `U+061C` (Arabic Letter Mark = `0xD8 0x9C`) أو `U+065C` (`0xD9 0x9C`)!
   - في `VtParser.cs:321`: عند ورود `ESC` داخل OSC متبوعاً بحرف غير `\`، يتم إسقاط الحرف والعودة لـ `Ground` بدلاً من معالجته كحالة `Escape`.
   - في `VtParser.cs:107`: حالة `SosPmApcString` (DCS/APC/PM/SOS) تنهي السلسلة بالخطأ عند `0x07` ولا تتعرف على `ESC \` (`ST`).
   - في `VtParser.cs:229,262`: معاملة `:` كـ `;` تكسر تسلسلات الألوان بصيغة ISO `38:2::R:G:Bm`.
2. **أوامر VT/ANSI مفقودة ومطلوبة للتشغيل الحقيقي عبر ConPTY**:
   - تغيب الأوامر الأساسية التي يصدرها ConPTY و PowerShell (PSReadLine) و CMD و Git Bash و Vim/Less:
     - `DCH` (`CSI P`), `ICH` (`CSI @`), `ECH` (`CSI X`), `IL` (`CSI L`), `DL` (`CSI M`), `REP` (`CSI b`), `CNL` (`CSI E`), `CPL` (`CSI F`), `CHT` (`CSI I`), `CBT` (`CSI Z`).
     - ردود الاستعلام `DSR` (`CSI 6 n` لإرجاع موضع المؤشر `\x1b[row;colR` و `CSI 5 n`) و `DA1`/`DA2` (`CSI c`, `CSI > c`) — بدونها تتوقف أو تخطئ تطبيقات مثل `PSReadLine`, `fzf`, `less`, `vim`.
     - أوضاع DEC الإضافية: `?47h/l`, `?1047h/l`, `?12h/l`, `?1000/1002/1003/1006h/l` (الماوس), `?1004h/l` (Focus), `?2026h/l` (Synchronized Output), و `DECSCUSR` (`CSI n SP q` لتغيير شكل المؤشر)، و `OSC 9;9` (تتبع مجلد العمل الحالي من Shell).
3. **خطر Deadlock بين `TerminalSession` و `MainWindow`**:
   - `TerminalSession.ReadLoopAsync` ينفّذ `_parser.Feed` داخل `lock (_stateLock)`، و `TerminalState` يطلق `TitleChanged` داخل هذا القفل، بينما `MainWindow.xaml.cs:128` يستدعي `Dispatcher.Invoke` (المتزامن!)؛ وإذا كان خيط الواجهة في `OnRender` أو `Resize` ينتظر `_stateLock` في نفس اللحظة يحدث **Deadlock** كامل!
4. **أداء الـ Scrollback (`TerminalBuffer.cs`)**:
   - استخدام `Queue<TerminalLine>` في `GetAbsoluteLine` و `GetViewportSnapshot` يفرض مسحاً خطياً `O(N)` في كل إطار رسم عند التمرير للخلف (حتى 10,000 سطر)، بدلاً من Ring Buffer بمؤشر مباشر `O(1)`.
   - لا يدعم العرض المزدوج (`Width = 2`) للمحارف العريضة والـ Emoji و Grapheme Clusters المركبة (ZWJ/Surrogate Pairs).

### 4.3 أخطاء محرك العربية والعرض (`HTerminal.Arabic`, `TerminalViewportControl.cs`)
1. **ازدواجية التشكيل (Double-Shaping) وإفساد مواضع الحركات (GPOS)**:
   - يقوم `ArabicTextLayoutEngine` بتحويل الحروف إلى `Arabic Presentation Forms-B` (`U+FE70..U+FEFF`) ثم يمررها إلى `FormattedText` (DirectWrite) في `TerminalViewportControl`؛ هذا يمنع DirectWrite من تطبيق جداول OpenType (`GSUB`/`GPOS`) الحقيقية فتظهر الحركات والتشكيل مبعثرة أو منفصلة عن الحروف، كما لا تغطي الجداول جميع الحروف العربية/الأردية/الكردية الممتدة.
2. **انعدام التطابق بين شبكة الخلايا، الألوان، المؤشر، التحديد، والروابط في المقاطع العربية**:
   - تلوين كل `VisualRenderSegment` يأخذ خصائص `line.Cells[seg.LogicalStart]` فقط؛ أي سطر عربي يحتوي كلمتين بألوان ANSI مختلفة (مثل `\x1b[32mمرحبا\x1b[0m \x1b[31mالعالم\x1b[0m`) يُرسم بلون الكلمة الأولى فقط!
   - الرسم يستخدم خط `Segoe UI` التناسبي للعربية، بينما المؤشر (`CursorCol`) والتحديد (`HitTestCell`) وخلفيات الخلايا والبحث (`_searchMatches`) والروابط (`TryOpenUrlAt`) تفترض عرضاً ثابتاً `_cellWidth` بالترتيب المنطقي! النتيجة: المؤشر يقف في مكان بعيد عن الحرف، والتحديد بالماوس والنقر على الروابط ونتائج البحث تظلل مواضع خاطئة في الأسطر العربية والمختلطة.
   - تخصيص مئات الكائنات (`SolidColorBrush`, `Typeface`, `FormattedText`) داخل `OnRender` في كل إطار `60fps` يرفع ضغط الذاكرة (GC).
3. **نواقص في خوارزمية `BidiEngine.cs` (UAX #9)**:
   - القاعدة `W2` (`EN` بعد `AL` يتحول إلى `AN`) مُعرّف لها متغير `lastStrong` ولكنه غير مستخدم فعلياً في المنطق!
   - القاعدة `N0` (Paired Brackets Algorithm) غير منفذة رغم ذكرها في التعليقات؛ مثلاً في `"Hello (مرحبا) العالم"` يتحول القوس الثاني `)` إلى `(` بالخطأ.
   - `Array.Reverse(visualToLogical, ...)` يعكس أزواج البدائل (UTF-16 Surrogate Pairs) للرموز والـ Emoji مما يُتلف المحارف، كما أن `MarkLtrTechnicalTokens` يفرض `BidiClass.L` على الكلمات العربية داخل مسار مثل `C:\Users\حيدر\Desktop` إذا لم يُعالج بذكاء، ولا يتعرف على المسارات المحاطة بعلامات تنصيص أو أقواس أو مسارات UNC/Unix.

### 4.4 أخطاء واجهة المستخدم وحلقات الحياة (`HTerminal.App`, `TerminalViewportControl.cs`)
1. **كارثة توقف الرسم (`_renderTimer`) عند تبديل التبويبات أو تقسيم الشاشة**:
   - في `TerminalViewportControl.cs:93`، الحدث `Unloaded` يوقف `_renderTimer.Stop()`، بينما الحدث `Loaded` (السطر 87) **لا يعيد تشغيل `_renderTimer.Start()`**! بمجرد تبديل التبويب أو النقر بين اللوحات (التي تعيد بناء شجرة `WorkspaceHost.Content`) تتجمد اللوحة عن تحديث أي مخرجات جديدة نهائياً!
2. **كارثة تحطم مرجع `PaneNode` عند التقسيم (`PaneNode.cs:37,42-65`)**:
   - عند إنشاء الورقة الأولى يُسجّل الحدث `viewport.PaneFocused += (_, _) => onFocus(node);`. عند استدعاء `node.Split(...)` يصبح `node` عقدة داخلية (`Viewport = null, Session = null, IsLeaf = false`) وتُنشأ عقدة جديدة `existingClone` تحمل `Viewport`. عند النقر مجدداً على اللوحة الأولى يضبط الحدث `ActivePane = node` (العقدة الفارغة!)، مما يعطل الإغلاق والتقسيم (يرمي `InvalidOperationException`) والتصدير والبحث!
3. **إعادة تدمير `GridSplitter` عند التركيز**:
   - `RebuildWorkspaceVisual()` يُستدعى مع كل تغيير تركيز (`onFocus`) ويعيد إنشاء الـ `Grid` بالكامل، مما يضيع نسب التقسيم التي سحبها المستخدم بالفأرة.
4. **محدد الملفات الشخصية (`ProfileSelector_SelectionChanged`)**:
   - استخدام `ComboBox` لا يسمح بفتح تبويب جديد لنفس الـ Shell المختار مرتين متتاليتين لأن الحدث `SelectionChanged` لا يتكرر لنفس العنصر.
5. **ثبات تغييرات الإعدادات وواجهة الإعدادات**:
   - تغيير حجم الخط بالاختصارات (`Ctrl++`/`Ctrl+-`/`Ctrl+0`) لا يحفظ الإعدادات في `settings.json`.
   - `SettingsWindow` يعدّل الكائن الأصلي `current` مباشرة عند إضافة Profile قبل الضغط على حفظ (حتى لو ضغط المستخدم إلغاء!)، ويسقط الملفات المكتشفة تلقائياً من القائمة، ولا يتيح تعديل/حذف الملفات أو تعديل الاختصارات أو إنشاء السمات المخصصة أو تحديد نوع المؤشر والخطوط المثبتة وارتفاع السطر وعدد أسطر Scrollback وأمر البداية `StartupCommand`.
   - `SessionRestoreService` يحفظ فقط `ActivePane` دون حفظ بنية التقسيم، ويتجاهل `WorkingDirectory` عند الاستعادة.

---

## 5. المشاكل الأمنية ومشاكل التوافق والأداء

### 5.1 المشاكل الأمنية
- **حقن CSS في التصدير (`ExportService.cs:22`)**: القيم `backgroundHex` و `foregroundHex` تُحقن مباشرة داخل `<style>` دون التحقق الصارم من أنها صيغة Hex صالحة (`#RRGGBB`).
- **فحص مسارات الملفات والروابط**: `SettingsWindow` لا يتحقق من `SecurityGuard.IsValidWorkingDirectory(NewProfDir.Text)` قبل الإضافة، و `DwmBackdropHelper` / `MainWindow` بحاجة للتحقق من أمان خلفية الصور والمسارات ومحتوى السمات المستوردة.
- **حساسية سجل الأوامر (`HistoryService.LooksSensitive`)**: يغفل أنماطاً شائعة مثل `bearer `, `Authorization:`, `connectionstring`, `--pwd`, `-p `, `AWS_SECRET`, `GH_TOKEN`.
- **روابط OSC 8 (`TerminalViewportControl.TryOpenUrlAt`)**: تتحقق من `IsSafeHttpUrl` (ممتاز)، لكن عند تفعيل النقر يجب تمييز الرابط بصرياً وعرض معاينته (Tooltip) منعاً لخداع الروابط (Phishing URL Spoofing).

### 5.2 التوافق مع Windows 11 و Windows 10
- يجب ضبط `ShellDiscovery` للبحث في مسارات إضافية لـ Git Bash (`%LocalAppData%\Programs\Git\bin\bash.exe` و Registry) و PowerShell 7 (`WindowsApps`, `ProgramW6432`) واكتشاف توزيعات WSL المثبتة عبر سجل `Lxss`.
- التوافق على Windows 11 21H2/22H2/23H2/24H2 و x64 / ARM64: التحقق الدقيق عبر `RtlGetVersion` و `NativeLibrary.TryGetExport` وفصل مسارات Mica/MicaAlt/Acrylic (`Build >= 22621`) عن Rounded Corners (`Build >= 22000`) عن Dark Mode (`Build >= 19041`)، وتغطيته باختبارات توافق واضحة تفرّق بين ما اختُبر فعلياً على `Build 20348` وما يُستدل على مساراته عبر Feature Detection.

### 5.3 الأداء واستهلاك الموارد
- تقليل تخصيصات GDI/WPF داخل `TerminalViewportControl.OnRender` بتخزين الفرش والخطوط و `TextLine` (DirectWrite) في كاش مضبوط بالحجم.
- استبدال `Queue<TerminalLine>` في `TerminalBuffer` بـ Ring Buffer حقيقي بمصفوفة دائرية `O(1)`.
- تغذية `VtParser` بدفعات نصية مجمّعة (ASCII runs) بدلاً من إنشاء `string` من حرف واحد (`((char)b).ToString()`) لكل بايت في الـ 1,000,000 حرف!

---

## 6. المميزات الناقصة وخطة التطوير

1. **DirectWrite الحقيقي + محرك العربية الاحترافي**:
   - بناء طبقة `DirectWriteTextEngine` / تكامل `dwrite.dll` (`IDWriteFactory`, `IDWriteTextAnalyzer`, `IDWriteTextLayout`) مع WPF `TextFormatter`/`GlyphRun` لإنتاج تشكيل عربي أصيل (بدون تشويه `Presentation Forms`) مع الحفاظ على خريطة التعيين `Visual <-> Logical` للنسخ والتحديد والمؤشر والألوان المتعددة والروابط والبحث.
2. **إكمال `VtParser` و `TerminalState` و `ConPtyProcess`**:
   - إصلاح `STARTF_USESTDHANDLES`، إصلاح إغلاق ConPTY وتنظيف المقابض، دعم `Ctrl+Break`، دعم `DCH`/`ICH`/`ECH`/`IL`/`DL`/`REP`/`DSR`/`DA`/`DECSCUSR`/`OSC 9;9`/Mouse modes، والقضاء التام على Deadlock القراءة والواجهة.
3. **الواجهة الاحترافية الكاملة (Fluent Design)**:
   - شريط تبويبات قابل للتمرير مع أزرار واضحة، قائمة منسدلة حقيقية للـ Profiles، شجرة Split Panes مستقرة تحفظ نسب السحب، لوحة أوامر موسعة، محرر إعدادات متكامل (إدارة Profiles CRUD + `StartupCommand`, إدارة السمات المخصصة Custom Themes, مدير اختصارات لوحة المفاتيح القابل للتعديل والملزم فعلياً، اختيار الخطوط المثبتة وشكل المؤشر والـ Scrollback).
4. **اختبارات شاملة وإنتاج حزم الإصدار (`x64` / `Setup EXE` / `Portable ZIP` / `Release ZIP`)**:
   - توسيع الاختبارات لتغطية ConPTY مع PowerShell 7 و PS 5.1 و CMD و Git Bash (عند توفرها) والعربية الشاملة والتحديد الجزئي واختبارات UI/Settings/Security/Performance، وإنتاج `H-Terminal-Setup-x64.exe` و `H-Terminal-Portable.zip` و `H-Terminal-Release.zip` واختبار المثبت فعلياً مع التوثيق العربي الكامل (`*_AR.md`) و `SHA256`.
