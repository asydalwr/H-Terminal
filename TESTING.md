# Testing H-Terminal

## Test Projects
- `tests/HTerminal.UnitTests`: VT parser fragmentation, ISO `:` SGR, OSC 0/2/7/8/9;9, DCS, ICH/DCH/ECH/IL/DL/REP/DSR/DA, DEC line drawing, Wide Emoji, Alternate Screen, O(1) Scrollback, InputEncoder (`Ctrl+Break`, modifiers, SGR mouse), SecurityGuard, Export CSS sanitization, DirectWrite COM (`dwrite.dll`), WPF `RenderTargetBitmap` Arabic rendering, `PaneNode.Split`, and KeyGesture parsing.
- `tests/HTerminal.ArabicTests`: Contextual shaping, Lam-Alef ligatures, transparent diacritics, Persian/Kurdish/Urdu letters, UAX #9 W2 & N0 paired brackets, surrogate/cluster safety, Windows paths/URLs, and full + partial logical selection copy.
- `tests/HTerminal.IntegrationTests`: Live ConPTY CMD, PowerShell 5.1 (interactive + resize + env), PowerShell 7, Git Bash, concurrent sessions, `Ctrl+C`, Job Object termination, Shell Discovery, and OS compatibility fallback.
- `tests/HTerminal.PerformanceTests`: 1,000,000-character VT throughput, 50,000-line O(1) scrollback lookup, 10,000-line mixed Arabic layout, and DirectWrite measurement benchmarks.

Run all tests on Windows:
```powershell
pwsh -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release
```
