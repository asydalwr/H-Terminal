# سجل التغييرات والتطوير (`CHANGELOG_AR.md`)

## [1.1.0] - 2026-12-01 (الإصدار الهندسي المُصلَح والمُطوَّر)

### الإصلاحات الجذرية للأخطاء الحرجة
- **إصلاح ConPTY (`ConPtyProcess.cs`, `NativeMethods.cs`)**:
  - إضافة `STARTF_USESTDHANDLES` إلى `STARTUPINFOEX.StartupInfo.dwFlags` لمنع تسرب مخرجات العمليات الأبناء إلى وحدة تحكم العملية الأب.
  - إزالة بايتات `0x00` الخام من الكود المصدري واستبدالها بتسلسل `'\0'` النظامي.
  - إصلاح ترتيب إغلاق `ClosePseudoConsole` و `CancelIoEx` وإنهاء شجرة العمليات عبر `TerminateJobObject` مع استخدام `SafeProcessHandle` و `WaitHandle.WaitAny` لمنع سباقات المقابض (Handle Recycling Race).
  - ضبط `bInheritHandle = false` في `CreatePipe` واستخدام `char[]` قابل للتعديل في `CreateProcessW`.
- **إصلاح مفسر VT وحالة الطرفية (`VtParser.cs`, `TerminalState.cs`, `TerminalBuffer.cs`, `TerminalSession.cs`)**:
  - منع تقطع تسلسلات `OSC` عند احتواء النصوص العربية UTF-8 على البايت `0x9C` (مثل `U+061C`).
  - إصلاح معالجة `ESC` داخل `OSC` وحالة `DCS/PM/APC/SOS` (`ESC \`).
  - دعم معلمات `:` الفرعية للألوان `38:2::R:G:B` و `4:2` والتسطير المزدوج.
  - إضافة أوامر ConPTY والتطبيقات التفاعلية الناقصة: `ICH (@)`, `DCH (P)`, `ECH (X)`, `IL (L)`, `DL (M)`, `CNL (E)`, `CPL (F)`, `CHT (I)`, `CBT (Z)`, `REP (b)`, `DSR (5n/6n)`, `DA1/DA2`, `DECSCUSR (q)`, `DEC Line Drawing`, `OSC 7`, `OSC 9;9`, ومراقبة الماوس SGR (`?1006`).
  - إزالة خطر Deadlock عبر إطلاق أحداث `TitleChanged` و `WorkingDirectoryChanged` خارج `_stateLock` واستخدام `Dispatcher.BeginInvoke`.
  - تحويل مخزن `TerminalBuffer` إلى Ring Buffer بمصفوفة دائرية `O(1)` مع دعم المحارف العريضة (`Width = 2`).
- **إصلاح محرك العربية والعرض (`HTerminal.Arabic`, `DirectWriteInterop.cs`, `TerminalViewportControl.cs`)**:
  - تكامل حقيقي مع **DirectWrite (`dwrite.dll` و `TextFormatter`)** لعرض العربية والتشكيل (GPOS) والربط دون تشويهها بتحويل مسبق إلى `Presentation Forms-B`.
  - دعم تلوين الكلمات العربية المتعددة الألوان في نفس السطر مع استمرارية الربط بين الحروف.
  - مزامنة المؤشر وتظليل التحديد ونتائج البحث والروابط مع `GetTextBounds` و `GetCharacterHitFromDistance` مباشرة.
  - تنفيذ قاعدة `W2` وقاعدة الأقواس المزدوجة `N0` وعكس `L2` على مستوى **Extended Grapheme Clusters** في `BidiEngine`.
- **إصلاح واجهة المستخدم (`TerminalViewportControl.cs`, `PaneNode.cs`, `SplitPaneHost.cs`, `MainWindow`, `SettingsWindow`)**:
  - إصلاح توقف مؤقت الرسم `_renderTimer` عند تبديل التبويبات أو إعادة إرفاق اللوحة (`Loaded` يعيد تشغيل المؤقت).
  - إصلاح مرجع `PaneNode.Split` بحيث يحدد التركيز اللوحة الورقية الصحيحة عبر `FindLeafByViewport`.
  - الحفاظ على نسب `GridSplitter` وعدم إعادة بناء شجرة العرض عند مجرد نقل التركيز.
  - استبدال `ProfileSelector` بقائمة منسدلة عملية تسمح بفتح أي Shell عدة مرات، وربط الاختصارات ديناميكياً من الإعدادات، واستخدام `DynamicResource` لتناسق جميع السمات بما فيها السمة الفاتحة.

### المميزات الجديدة
- منشئ وتعديل وحذف **السمات المخصصة (Custom Themes)** داخل الإعدادات.
- **مدير ملفات Shell (Profile Manager)** الكامل (إضافة، تعديل، حذف، تعيين الافتراضي، أمر بدء التشغيل `StartupCommand`، استعراض الملف والمجلد).
- **مدير اختصارات لوحة المفاتيح (Keyboard Shortcuts Manager)** الفعلي مع التقاط الأزرار وتطبيقه مباشرة.
- **استعادة شجرة التقسيم ومجلد العمل الحالي (`SessionRestoreService`)**.
- **تطبيق التثبيت الكامل `H-Terminal-Setup-x64.exe`** عبر Inno Setup 6 مع اختصارات سطح المكتب وقائمة Start وتسجيل المسار والحفاظ على إعدادات المستخدم عند الترقية.
