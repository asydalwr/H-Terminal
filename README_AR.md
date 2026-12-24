<p align="center">
  <img src="./assets/branding/logo/h-terminal-logo-horizontal-transparent.png" alt="H-Terminal Logo" width="560" />
</p>

# H-Terminal — محاكي طرفية احترافي متعدد الأنظمة

**A Modern Cross-Platform Terminal Emulator** · [دليل الهوية البصرية والشعار](./assets/branding/README.md)  
**المبرمج وصاحب المشروع:** Hayder Fuad | **رقم التواصل الرسمي:** `+967776797221`  
**حقوق الملكية:** Copyright © 2026 Hayder Fuad. All Rights Reserved.

---

## نظرة عامة

**H-Terminal** هو محاكي طرفية حقيقي وعالي الأداء مطور بلغة #C على منصة `.NET 8` ليجمع بين قوة الطرفيات الأصلية ودقة عرض النصوص العربية المختلطة (`RTL` + التشكيل `Harakat` + الربط السياقي `OpenType`) عبر نظامي **Windows** و**Linux** لمعماريتي `x86_64 (AMD64)` و`ARM64 (AArch64)`.

تم بناء المشروع بهندسة معمارية مفصولة الطبقات تحفظ **إصدار Windows الأصلي بالكامل** (`WPF + ConPTY + DirectWrite + Inno Setup 6`) وتقدم في الوقت نفسه **إصدار Linux أصلي متكامل** (`Avalonia UI 12.2.0 + POSIX PTY + SkiaSharp + HarfBuzzSharp`).

## أبرز المزايا

1. **تشغيل فعلي لأنظمة الـ Shell الحقيقية:**
   - على **Linux**: تشغيل مباشر عبر `POSIX PTY` (`openpty` / `posix_openpt` + `fork`/`execve` + `termios IUTF8` + `poll` + `TIOCSWINSZ`) لكل من `Bash`, `Zsh`, `Fish`, `Dash`, `sh`, `Nushell`, `PowerShell 7`.
   - على **Windows**: تشغيل مباشر عبر **Windows ConPTY** لـ `PowerShell`, `CMD`, `WSL`, و`Git Bash` مع `Job Object` لتنظيف العمليات تلقائياً.
2. **معالجة عربية احترافية متكاملة (5 مراحل مستقلة):**
   - فصل كامل بين التخزين المنطقي للأوامر وبين العرض المرئي (`UAX #9 Bidirectional Layout` + `DirectWrite` في Windows و`HarfBuzzSharp` + `SkiaSharp` في Linux).
   - نسخ ولصق سليم 100% دون عكس الكلمات أو تقطيع الحروف المشكّلة أو الرموز التعبيرية (`Grapheme Clusters`).
3. **بيئة عمل وإنتاجية منافسة:**
   - نوافذ متعددة مستقلة (`Ctrl+Shift+N`).
   - تبويبات قابلة للسحب والتثبيت وإعادة التسمية والتكرار.
   - تقسيم مرن للشاشات أفقي وعمودي مع سحب الفاصل (`Alt+Shift+D` / `Alt+Shift+E`).
   - لوحة أوامر سريعة (`Ctrl+Shift+P`) + دعم نظام الإضافات (`HTerminal.Plugins`).
   - بحث تفاعلي داخل سجل الإخراج (`Ctrl+Shift+F`) واقتراحات الأوامر التاريخية (`HistoryService`).
   - سمات جاهزة (داكن Fluent، OLED أسود، فاتح، ذهبي عربي) مع شفافية قابلة للتخصيص وخيارات إظهار/إخفاء أزرار الشريط العلوي.
   - نافذة **حول (About)** واضحة تعرض الإصدار الفعلي ومعلومات النظام والمطور وتراخيص الطرف الثالث.
4. **الأمان والخصوصية:**
   - لا يرفع الصلاحيات إلى `root` أو `Administrator` تلقائياً.
   - يحذر قبل لصق النصوص متعددة الأسطر أو كبيرة الحجم (`SecurityGuard`).
   - يتحقق من صحة الروابط الخارجية (`http`/`https` فقط) قبل تمريرها للمتصفح أو `xdg-open`.
   - لا يجمع أي بيانات قياس عن بُعد (`Telemetry` معطل بالكامل).

## فهرس الوثائق العربية والأدلة

- الدليل التفصيلي بالعربية والإنجليزية: [docs/ar/GUIDE_AR.md](./docs/ar/GUIDE_AR.md)
- تثبيت نسخة Linux (`.deb`, `.rpm`, `AppImage`, `Flatpak`, `PKGBUILD`, `.tar.gz`): [INSTALLATION_LINUX.md](./INSTALLATION_LINUX.md)
- تثبيت نسخة Windows (المثبت والنسخة المحمولة): [INSTALLATION_WINDOWS.md](./INSTALLATION_WINDOWS.md)
- دليل البناء من المصدر: [BUILD_GUIDE.md](./BUILD_GUIDE.md)
- مصفوفة التوافق والتحقق الفعلي: [SUPPORTED_PLATFORMS.md](./SUPPORTED_PLATFORMS.md)
- شرح المعمارية البرمجية: [ARCHITECTURE.md](./ARCHITECTURE.md)
- آلية العرض العربي وHarfBuzz/DirectWrite: [ARABIC_RENDERING.md](./ARABIC_RENDERING.md)
- محرك الطرفية والـ PTY: [TERMINAL_ENGINE.md](./TERMINAL_ENGINE.md)
- الأمان والخصوصية: [SECURITY.md](./SECURITY.md)
- سجل التغييرات: [CHANGELOG.md](./CHANGELOG.md)
