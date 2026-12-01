# تقرير اختبار محرك اللغة العربية و DirectWrite — H-Terminal

## التصميم الهندسي المعتمد
تم فصل معالجة اللغة العربية في **H-Terminal** إلى 5 طبقات مستقلة دون عكس النص يدوياً ودون تعديل الأوامر المرسلة إلى Shell:
1. **النص المنطقي (`Logical Text`)**: يُرسل إلى Shell ويُحفظ بترتيب الكتابة المنطقي.
2. **مخزن الخلايا (`TerminalBuffer`)**: تخزين خلايا منطقية مع إلحاق الحركات وعلامات التركيب بالخلية الأساسية ودعم العرض المزدوج (`Width = 2`).
3. **خوارزمية الاتجاه المزدوج (`BidiEngine` — UAX #9)**: مع تنفيذ `W2` وقاعدة الأقواس المزدوجة `N0` وعزل المسارات والروابط (`MarkLtrTechnicalTokens`) والعكس الآمن عبر **Extended Grapheme Clusters**.
4. **التشكيل السياقي (`ArabicShaper` & `ArabicJoiningTable`)**: دعم الأشكال الأربعة والـ Ligatures الإلزامية (`لا لأ لإ لآ`) والحروف الفارسية والأردية والكردية.
5. **العرض عبر DirectWrite (`DirectWriteInterop` + `TerminalViewportControl`)**: تمرير النصوص المنطقية القياسية إلى `TextFormatter` / `dwrite.dll` لتفعيل جداول OpenType `GSUB/GPOS` عبر حدود الألوان المتعددة ومحاذاة المؤشر والتحديد والنسخ بدقة البكسل.

## حالات الاختبار في `tests/HTerminal.ArabicTests/ArabicEngineTests.cs` و `WpfUiAndDirectWriteTests.cs`
- `"مرحبا بالعالم"`
- `"Hello مرحبا 123"`
- `"المستخدم: Hayder"`
- `"C:\Users\Hayder\Desktop"` و `"المسار: \"C:\\Users\\حيدر\\Desktop\""`
- `"اكتب الأمر التالي: Get-ChildItem"`
- `"السَّلَامُ عَلَيْكُمْ وَرَحْمَةُ اللَّهِ"`
- `"العدد ١٢٣٤٥ و 67890"`
- `"الموقع: https://learn.microsoft.com/windows"`
- `"Hello (مرحبا) العالم"` و `"النص (بين أقواس) [ومربعات]"`
- `"🚀 مرحبًا بالعالم"` (حماية أزواج البدائل والتشكيل عند النسخ الجزئي والكلي)
- اختبار DirectWrite الفعلي (`dwrite.dll` COM + `RenderTargetBitmap` لنص عربي متعدد الألوان).
