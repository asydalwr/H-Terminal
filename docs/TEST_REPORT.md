# تقرير الاختبارات (Test Report) — H-Terminal

راجع التقرير العربي التفصيلي الكامل في [TEST_REPORT_AR.md](../TEST_REPORT_AR.md).

## ملخص النتائج الفعلية على Windows (x64, .NET 8.0.34 Runtime / SDK 8.0.428)
- **`HTerminal.UnitTests`**: 21 / 21 ناجح (شامل اختبارات VT, SGR, OSC, الأمان, DirectWrite COM, و WPF RenderTargetBitmap).
- **`HTerminal.ArabicTests`**: 20 / 20 ناجح (شامل UAX #9 W2/N0/L2, التشكيل, Ligatures, المسارات, الروابط, والنسخ الكلي والجزئي).
- **`HTerminal.IntegrationTests`**: 7 / 7 ناجح (ConPTY مع CMD و PowerShell 5.1 و PowerShell 7 و Git Bash, تغيير الحجم, الجلسات المتزامنة, Ctrl+C).
- **`HTerminal.PerformanceTests`**: 4 / 4 ناجح (1M حرف، 50k سطر Ring Buffer، 10k تخطيط عربي، 500 قياس DirectWrite).
- **تحقق المثبّت والواجهة الحية (`scripts/verify-release.ps1`)**: ناجح للنسخة المحمولة والمُثبّتة (`H-Terminal-Setup-x64.exe` تثبيتاً وتشغيلاً واختصارات وسجلاً وإزالةً).
