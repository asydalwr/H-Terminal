# تقرير البناء (Build Report) — H-Terminal

- **تاريخ البناء والتحقق**: 2026-12-01
- **نظام التشغيل**: Windows Server 2022 Datacenter (`Microsoft Windows NT 10.0.20348.0`, Build `20348`, x64)
- **حزمة التطوير**: `.NET 8.0 SDK (8.0.428)` + `Inno Setup 6.7.1 (ISCC.exe)`
- **نتيجة بناء الحل الكامل (`dotnet build H-Terminal.sln -c Release`)**: نجاح تام (**0 Errors, 0 Warnings**) عبر جميع المشاريع الـ 12.
- **نتيجة النشر (`pwsh -ExecutionPolicy Bypass -File .\scripts\publish.ps1`)**:
  - `dist\H-Terminal-Setup-x64.exe` (72,692,221 بايت) — مثبّت Inno Setup 6
  - `dist\H-Terminal-Portable.zip` (72,455,320 بايت) — نسخة محمولة `win-x64` ذاتية الاكتفاء
  - `dist\H-Terminal-win-x64-Portable.zip` (72,453,303 بايت)
  - `dist\H-Terminal-win-arm64-Portable.zip` (68,210,182 بايت)
  - `dist\H-Terminal-Release.zip` — الحزمة الشاملة للإصدار مع الوثائق والتقارير وبصمات SHA256
  - `dist\SHA256SUMS.txt` — بصمات التحقق لجميع المخرجات
