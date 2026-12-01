# محرك اللغة العربية و DirectWrite في H-Terminal (`ARABIC_ENGINE_AR.md`)

## 1. المبدأ الهندسي الأساسي: الفصل الصارم بين الطبقات الخمس

تنشأ مشكلات انعكاس الحروف وتقطعها في الطرفيات التقليدية عندما تُخلط النصوص المنطقية مع ترتيب العرض المرئي. يعالج **H-Terminal** هذه المشكلة عبر فصل صارم إلى 5 طبقات مستقلة:

1. **النص المنطقي (`Logical Text`)**: يُحفظ ويُرسل إلى Shell (`PowerShell`, `CMD`, `Bash`) بترتيب الكتابة المنطقي UTF-8/UTF-16 دون أي عكس أو تعديل.
2. **تخزين الخلايا (`TerminalBuffer` / `TerminalCell`)**: تُخزَّن المحارف بالترتيب المنطقي مع إلحاق التشكيل العربي (`U+064B..U+065F` وغيرها) وعلامات التركيب بالخلية الأساسية دون كسر أعمدة المؤشر.
3. **التخطيط ثنائي الاتجاه (`BidiEngine` — UAX #9)**:
   - تحديد اتجاه الفقرة (`DetectParagraphDirection`).
   - تطبيق قواعد النوع الضعيف `W1..W5` (بما فيها قاعدة `W2`: تحويل `EN` بعد `AL` إلى `AN`).
   - تطبيق قاعدة الأقواس المزدوجة **`N0` (Paired Bracket Algorithm)** لمنع تشوه الأقواس مثل `Hello (مرحبا) العالم`.
   - حماية المسارات والروابط (`MarkLtrTechnicalTokens`) مثل `C:\Users\Hayder\Desktop` و `"C:\Users\حيدر\Desktop"` و `https://...` دون عكس المجلدات العربية داخل المسار.
   - عكس المستوى `L2` على مستوى **Extended Grapheme Clusters** (`ArabicUnicode.GetGraphemeClusterSpans`) لمنع انشطار أزواج البدائل (Emoji/Surrogate Pairs) أو انفصال التشكيل عن الحرف.
   - إنتاج خريطتي `VisualToLogicalMap` و `LogicalToVisualMap`.
4. **التشكيل السياقي (`ArabicShaper` & `ArabicJoiningTable`)**:
   - تغطية أشكال الحروف العربية (`Isolated`, `Initial`, `Medial`, `Final`) + الحروف الممتدة الفارسية والأردية والكردية (`پ چ ژ گ ک ی ڤ ڨ ڭ ھ ہ ے`) + Ligatures الإلزامية (`لا لأ لإ لآ`) + التشكيل الشفاف.
5. **العرض الفعلي بـ DirectWrite (`DirectWriteInterop` & `TerminalViewportControl`)**:
   - يمرر `TerminalViewportControl` النص المنطقي القياسي (`U+06xx`) إلى محرك **DirectWrite (`TextFormatter` / `dwrite.dll`)** عبر مقاطع `TextCharacters` مجمّعة حسب خصائص SGR (الألوان، الخط العريض، المائل، التسطير، الروابط)، مما يفعّل جداول **OpenType `GSUB` و `GPOS`** لضبط مواضع التشكيل والربط بدقة عالية حتى عبر حدود الألوان المتعددة.
   - يستخدم `DirectWriteInterop` (`dwrite.dll` COM) للتحقق من دعم الخطوط للغة العربية واختيار الخط الاحتياطي المناسب وقياس النصوص.
   - يعتمد رسم المؤشر وتظليل التحديد والبحث والنقر على الروابط على `TextLine.GetTextBounds` و `TextLine.GetCharacterHitFromDistance` مباشرة، ثم يستخرج النسخ النص المنطقي الدقيق عبر `ExtractLogicalRangeClusterAligned` ليعود النص المنسوخ مطابقاً للأصل 100%.

---

## 2. حالات التحقق المغطاة

- `"مرحبا بالعالم"`
- `"Hello مرحبا 123"`
- `"المستخدم: Hayder"`
- `"C:\Users\Hayder\Desktop"`
- `"اكتب الأمر التالي: Get-ChildItem"`
- `"السَّلَامُ عَلَيْكُمْ وَرَحْمَةُ اللَّهِ"` (تشكيل كامل)
- `"العدد ١٢٣٤٥ و 67890"` (أرقام عربية وهندية)
- `"الموقع: https://learn.microsoft.com/windows"` (روابط مختلطة)
- `"Hello (مرحبا) العالم"` و `"النص (بين أقواس) [ومربعات]"` (أقواس متطابقة)
- `"🚀 مرحبا بالعالم"` و `"المسار: \"C:\\Users\\حيدر\\Desktop\""` (أزواج بدائل ومسارات عربية)
- النسخ الجزئي والكلي (Partial & Full Selection Copy/Paste).
