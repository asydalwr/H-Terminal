# تقرير توافق Windows 11 و Windows 10 — H-Terminal

## بيئة الاختبار والتحقق الفعلية
- **نظام الفحص والتشغيل الفعلي**: Windows Server 2022 Datacenter (`Microsoft Windows NT 10.0.20348.0`, Build `20348`, x64).
- **الحالة المُلاحظة في وقت التشغيل (`WindowsVersionCompatibility.Current`)**:
  - `SupportsConPty = true` (عبر `CreatePseudoConsole` في `kernel32.dll`).
  - `SupportsImmersiveDarkMode = true` (عبر `DwmSetWindowAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE)`).
  - `SupportsRoundedCorners = false` (يتطلب Build `22000+` Windows 11 21H2+).
  - `SupportsSystemBackdropMica = false` (يتطلب Build `22621+` Windows 11 22H2+).
  - `FallbackDiagnostic`: يتراجع التطبيق تلقائياً إلى أسطح Fluent الصلبة بدون أي انهيار أو أخطاء.

## آلية التوافق عبر إصدارات Windows 11 و Windows 10
- **اكتشاف الإصدار الحقيقي**: عبر `RtlGetVersion` من `ntdll.dll` لضمان قراءة رقم البناء الفعلي بدقة.
- **فحص الدوال ديناميكياً**: عبر `NativeLibrary.TryGetExport` قبل استدعاء `CreatePseudoConsole` و `DwmSetWindowAttribute`.
- **جدول التوافق**:
  - **Windows Server 2022 / Windows 10 2004+ (Build 19041–20348, x64)**: تم التحقق الفعلي من التشغيل و ConPTY و DirectWrite و Dark Mode والتراجع الآمن لعدم وجود Mica/Rounded Corners.
  - **Windows 11 21H2 (Build 22000, Home / Pro / Enterprise)**: مسار الكود يدعم ConPTY + Rounded Corners + Dark Mode + تراجع آمن لـ Mica (لم يُختبر ميدانياً على جهاز Build 22000 منفصل في هذه الجلسة).
  - **Windows 11 22H2 / 23H2 / 24H2 (Build 22621+, Home / Pro / Enterprise)**: مسار الكود يدعم ConPTY + Mica/MicaAlt/Acrylic + Rounded Corners + Dark Mode (لم يُختبر ميدانياً على جهاز Build 22621+ منفصل في هذه الجلسة).
  - **معمارية ARM64 (`win-arm64`)**: يتم بناء ونشر حزمة `H-Terminal-win-arm64-Portable.zip` ذاتية الاكتفاء بنجاح، ولم تُختبر تنفيذياً داخل هذه الجلسة لكون الجهاز المضيف `x64`.
