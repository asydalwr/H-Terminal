# Building & Publishing H-Terminal

## Prerequisites (Windows 10/11)
- Windows 10 (Build 19041+) or Windows 11 (21H2, 22H2, 23H2, or 24H2)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and .NET 8 Desktop Runtime for tests
- Inno Setup 6 (`ISCC.exe`) for building `H-Terminal-Setup-x64.exe`

## Build & Run Tests
```powershell
pwsh -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release
```

## Publish Self-Contained EXE, Installer, Portable ZIP, & Release ZIP
```powershell
pwsh -ExecutionPolicy Bypass -File .\scripts\publish.ps1
```
Outputs in `dist/`:
- `H-Terminal-Setup-x64.exe`
- `H-Terminal-Portable.zip`
- `H-Terminal-win-x64-Portable.zip`
- `H-Terminal-win-arm64-Portable.zip`
- `H-Terminal-Release.zip`
- `SHA256SUMS.txt`

## Post-Publish Verification (Portable + Installer + Uninstaller)
```powershell
pwsh -ExecutionPolicy Bypass -File .\scripts\verify-release.ps1
```
