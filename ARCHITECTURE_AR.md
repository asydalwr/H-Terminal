# البنية المعمارية لمشروع H-Terminal (`ARCHITECTURE_AR.md`)

## 1. اختيار إطار الواجهة الرسومية: WPF (.NET 8.0 LTS) + DirectWrite + ConPTY

يعتمد **H-Terminal** على **WPF فوق .NET 8.0 LTS (`net8.0-windows10.0.19041.0`)** مع تكامل مباشر مع **DirectWrite (`dwrite.dll` و `TextFormatter`)** وواجهة **Windows Pseudo Console (ConPTY)** و **DWM (`dwmapi.dll`)**:
1. **ملف تشغيل أحادي مستقل (Self-Contained Single-File EXE)**: يتيح التجميع الفردي عبر `dotnet publish --self-contained true` إنتاج `H-Terminal.exe` قابل للتشغيل على أجهزة Windows 11/10 دون الحاجة لتثبيت حزم خارجية مسبقاً.
2. **توافق واسع مع إصدارات Windows 11 و Windows 10**: يكتشف النظام الفعلي في وقت التشغيل عبر `RtlGetVersion` و `NativeLibrary.TryGetExport` لتفعيل مؤثرات Mica/Acrylic و Rounded Corners عند توفرها مع تراجع آمن عند غيابها.
3. **دعم IME الأصلي لنظام Windows**: تفعيل الإدخال العربي المباشر (Windows Arabic IME) ومراقبة التحديث بمعدل 60 إطاراً في الثانية مع كاش محدود لـ `TextLine` وفرش متجمدة (`Freeze()`).

---

## 2. طبقات الحل (`H-Terminal.sln`)

| المشروع | المسؤولية المعمارية |
|---|---|
| `HTerminal.Core` | نماذج المجال المستقلة: `TerminalCell`, `TerminalColor`, `ColorPalette`, `TerminalProfile`, `TerminalTheme`, `AppSettings`, `KeyBindingConfig`. |
| `HTerminal.Platform.Windows` | تكامل Win32 الأصلي: `NativeMethods`, `ConPtyProcess` (إنشاء ConPTY، `STARTF_USESTDHANDLES`، Job Object `KILL_ON_JOB_CLOSE`، `CancelIoEx`)، `DirectWriteInterop` (`dwrite.dll` COM)، `ShellDiscovery`، `DwmBackdropHelper`، `WindowsVersionCompatibility`. |
| `HTerminal.Arabic` | محرك العربية ذو الخمس طبقات: `ArabicUnicode` (Extended Grapheme Clusters)، `ArabicJoiningTable`، `ArabicShaper`، `BidiEngine` (UAX #9 + N0 + W2 + حماية المسارات والروابط)، `ArabicTextLayoutEngine`. |
| `HTerminal.Engine` | قلب محاكاة الطرفية: `VtParser` (آلة حالة VT500)، `TerminalBuffer` (ذاكرة حلقية `O(1)` للشاشة والتمرير الخلفي)، `TerminalState` (Primary/Alternate screen، SGR، DEC modes، DSR/DA/ICH/DCH/ECH/IL/DL/OSC)، `InputEncoder`، `TerminalSession` (بروتوكول قفل مانع للـ Deadlock). |
| `HTerminal.Configuration` | استمرارية البيانات الذرية: `SettingsService`، `ThemeCatalog`، `HistoryService` (محلي مع استبعاد البيانات الحساسة)، `SessionRestoreService` (حفظ واستعادة شجرة التقسيم ومجلدات العمل). |
| `HTerminal.Services` | خدمات الأمان والمساعدة: `SecurityGuard`، `UrlDetector`، `ExportService` (مع تعقيم CSS في HTML)، `ProfileService`. |
| `HTerminal.Rendering` | مكون العرض الرسومي `TerminalViewportControl` المدعوم بـ DirectWrite `TextFormatter` للتلوين متعدد الألوان، الموضع الدقيق للمؤشر والتحديد، والبحث، والروابط القابلة للنقر. |
| `HTerminal.App` | واجهة Fluent الكاملة: `MainWindow`، `SettingsWindow` (إدارة السمات المخصصة، مدير Profiles، مدير الاختصارات، معاينة الخطوط)، `PaneNode`، `SplitPaneHost`. |

---

## 3. تدفق البيانات وقواعد التزامن (Data Flow & Concurrency)

```text
[Shell Process (pwsh / powershell / cmd / bash / wsl)]
        │  (ConPTY UTF-8 Pipe: outPipeRead)
        ▼
[TerminalSession.ReadLoopAsync] ──► lock (_stateLock) { VtParser.Feed -> TerminalState / TerminalBuffer }
        │ (خارج القفل تماماً)
        ├──► ResponseGenerated (DSR/DA) ──► InputStream.WriteAsync
        ├──► TitleChanged / WorkingDirectoryChanged ──► Dispatcher.BeginInvoke (غير متزامن)
        └──► OutputUpdated ──► TerminalViewportControl (_dirty = true -> 60fps DispatcherTimer -> TextFormatter/DirectWrite)
```

- **منع Deadlock**: لا يُطلق أي حدث واجهة (`TitleChanged`, `WorkingDirectoryChanged`) ولا يُستدعى `Dispatcher.Invoke` المتزامن أثناء امتلاك `_stateLock`.
- **سلامة إغلاق العمليات**: تُربط كل جلسة بـ Win32 Job Object مع `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`، وعند الإغلاق تُنهى الشجرة بـ `TerminateJobObject` مع `CancelIoEx` وإغلاق `ClosePseudoConsole` بترتيب آمن يمنع بقاء عمليات يتيمة.
