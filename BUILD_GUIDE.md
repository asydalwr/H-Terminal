# Build & Release Guide — دليل البناء والتجميع

**Requirements:** .NET 10 SDK plus the .NET 8 runtime for tests (Desktop Runtime on Windows), optional Inno Setup 6 (`ISCC.exe` on Windows), optional `dpkg-deb` / `rpmbuild` / `appimagetool` (on Linux).

---

## 1. Full Solution Build & Test

```bash
dotnet build H-Terminal.sln -c Release
dotnet test H-Terminal.sln -c Release --no-build
```

## 2. Publish Windows Edition (`win-x64`, `win-arm64` + Inno Setup)

```powershell
.\scripts\publish.ps1
.\scripts\verify-release.ps1
```

## 3. Publish Linux Portable Self-Contained ELF Binaries

Works natively on Linux OR cross-compiled directly from Windows:

```bash
dotnet publish src/HTerminal.Linux.App/HTerminal.Linux.App.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false -o release/linux/portable/linux-x64
dotnet publish src/HTerminal.Linux.App/HTerminal.Linux.App.csproj -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=false -o release/linux/portable/linux-arm64
```

## 4. Build All Organized Cross-Platform Releases (`release/` directory)

```powershell
.\scripts\publish-crossplatform.ps1
```

This populates `release/windows/`, `release/linux/`, `release/source/`, `release/documentation/`, and generates `release/SHA256SUMS.txt`.
