# H-Terminal Arabic Rendering Engine

## Core Principle: Strict 5-Stage Separation
H-Terminal **never** reverses Arabic strings manually and **never** mutates commands sent to PowerShell/CMD.

1. **Logical Text**: Stored as canonical UTF-16/UTF-8 Unicode in logical typing order.
2. **Terminal Cell Storage (`TerminalBuffer`)**: Cells store logical characters and attach Arabic diacritics (`U+064B..U+065F`) to their base cell without breaking cursor columns.
3. **Bidirectional Layout (`BidiEngine`)**: Implements UAX #9 paragraph direction detection, weak/neutral resolution, paired bracket mirroring, and technical token preservation for Windows paths (`C:\Users\Hayder\Desktop`) and URLs. Produces `VisualToLogicalMap` and `LogicalToVisualMap`.
4. **Contextual Glyph Shaping (`ArabicShaper`)**: Resolves Isolated, Initial, Medial, and Final forms across Arabic + Persian letters (`پ چ ژ گ ک ی`), mandatory Lam-Alef ligatures (`لا لأ لإ لآ`), and transparent diacritics.
5. **Visual Rendering (`TerminalViewportControl`)**: Renders shaped visual runs with layout caching while mapping mouse selection back through `VisualToLogicalMap` so Copy/Paste always yields the exact original logical text.
