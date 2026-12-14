# دليل البناء والتجميع والنشر (`BUILD_GUIDE_AR.md`)

## 1. المتطلبات الأساسية
- نظام التشغيل: Windows 10 (Build 19041+) أو Windows 11 (21H2 / 22H2 / 23H2 / 24H2) على معمارية `x64` أو `ARM64`.
- حزمة التطوير: **.NET 10 SDK** للبناء مع بيئة تشغيل .NET 8 للاختبارات، ونسخة Desktop Runtime على Windows.
- لتجميع ملف التثبيت: **Inno Setup 6 (`ISCC.exe`)**.

---

## 2. أوامر البناء والاختبار
لبناء جميع المشاريع وتشغيل كامل مجموعات الاختبارات (`Unit`, `Arabic`, `Integration`, `Performance`):
```powershell
pwsh -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release
```
أو يدوياً:
```powershell
dotnet restore H-Terminal.sln
dotnet build H-Terminal.sln -c Release --no-restore
dotnet test H-Terminal.sln -c Release --no-build --verbosity normal
```

---

## 3. أوامر النشر وإنتاج حزم التوزيع (`dist/`)
لتوليد النسخة المستقلة (`Self-Contained Single-File`) ومثبّت النظام والأرشيفات وبصمات `SHA256`:
```powershell
pwsh -ExecutionPolicy Bypass -File .\scripts\publish.ps1
```
ينتج هذا السكريبت المخرجات التالية داخل مجلد `dist/`:
1. `H-Terminal-Setup-x64.exe` — برنامج التثبيت الاحترافي عبر Inno Setup 6.
2. `H-Terminal-Portable.zip` — النسخة المحمولة x64 ذاتية الاكتفاء.
3. `H-Terminal-win-arm64-Portable.zip` — النسخة المحمولة ARM64 ذاتية الاكتفاء.
4. `H-Terminal-Release.zip` — الحزمة الشاملة للإصدار مع الوثائق والتقارير وبصمات التحقق.
5. `SHA256SUMS.txt` — بصمات SHA256 لجميع ملفات التوزيع.

وللتحقق السريع من تشغيل الملف التنفيذي والمثبت بعد النشر:
```powershell
pwsh -ExecutionPolicy Bypass -File .\scripts\verify-release.ps1
```
