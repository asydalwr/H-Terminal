# Arabic RTL & Bidirectional Rendering Pipeline — معالجة اللغة العربية

**Author:** Hayder Fuad | **Copyright © 2026 Hayder Fuad**

---

## Core Design Rule: Never Corrupt Logical Text

Many naive terminal emulators pre-shape Unicode Presentation Forms (`U+FE70..U+FEFF`) or reverse Arabic text inside buffer storage. That corrupts piped commands, `git` output, filenames, search queries, and copy/paste.

**H-Terminal enforces a 5-stage separation pipeline:**

1. **Logical Input & Storage (`HTerminal.Engine`):** Keystrokes, pasted Arabic strings, and shell UTF-8 output are stored unmodified in logical order inside `TerminalLine.Cells` (`TerminalCell.Content` holds extended grapheme clusters including base character + Harakat/diacritics).
2. **Unicode & Cluster Analysis (`ArabicUnicode`):** Correctly identifies Arabic blocks (`U+0600..06FF`, `U+0750..077F`, `U+08A0..08FF`), diacritics/Harakat (`Fatha`, `Damma`, `Kasra`, `Sukun`, `Shadda`, `Tanwin`), and extended grapheme cluster spans (`GetGraphemeClusterSpans`) so diacritics and emoji surrogate pairs are never split or counted incorrectly.
3. **UAX #9 Bidirectional Resolution (`BidiEngine`):** Computes embedding levels and visual left-to-right runs (`VisualRuns`) alongside bidirectional index maps (`VisualToLogicalMap` / `LogicalToVisualMap`) while preserving clean logical slices.
4. **OpenType Contextual Shaping:**
   - **Windows (`TerminalViewportControl`):** Uses Windows **DirectWrite** `TextFormatter` with per-run `ar-SA` culture metadata, automatic Arabic fallback typeface (`Courier New` / `Segoe UI` / `Tahoma`), and pixel-accurate `GetTextBounds`.
   - **Linux (`HarfBuzzArabicRenderer`):** Shapes each run through **HarfBuzzSharp** (`Script.Arabic`, `Language("ar")`, `Direction.RightToLeft`, OpenType `GSUB`/`GPOS` tables, proper `ttcIndex` collection lookup, and `SKFontManager` per-codepoint fallback to `Noto Sans Arabic`, `DejaVu Sans`, and `Noto Color Emoji`), emitting positioned GPU `SKTextBlob` batches onto **SkiaSharp** `SKCanvas`. Note HarfBuzz upward `YOffset` is negated onto downward Skia Y coordinates so Harakat sit cleanly above/below letters.
5. **Logical Selection, Search, & Copy/Paste (`VisualLineLayout`):**
   - Pointer hit-testing maps pixel X -> logical character index using shaped glyph bounds (`CharVisualBounds` on Linux, DirectWrite hit-testing on Windows).
   - Copying (`Ctrl+Shift+C`) calls `VisualLineLayout.ExtractLogicalRangeClusterAligned`, returning exact unmodified logical UTF-8 Arabic text aligned to grapheme boundaries.
