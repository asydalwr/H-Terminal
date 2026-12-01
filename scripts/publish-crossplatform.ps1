<#
.SYNOPSIS
    Builds and organizes the full cross-platform H-Terminal v2.0.0 release structure under release/.
    Publishes Windows (x64, arm64, Inno Setup) and cross-compiled Linux ELF binaries (linux-x64, linux-arm64).
#>
[CmdletBinding()]
param(
    [string]$Version = "2.0.0",
    [switch]$SkipSourceArchive
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path "$PSScriptRoot\.."
$ReleaseRoot = Join-Path $RepoRoot "release"

Write-Host "==> 1. Running Windows release publisher (scripts/publish.ps1)..." -ForegroundColor Cyan
& (Join-Path $PSScriptRoot "publish.ps1")
if ($LASTEXITCODE -ne 0) { throw "Windows publish failed." }

if (Test-Path $ReleaseRoot) { Remove-Item $ReleaseRoot -Recurse -Force }

$WinSetupDir   = New-Item -ItemType Directory -Force (Join-Path $ReleaseRoot "windows\installer")
$WinPortDir    = New-Item -ItemType Directory -Force (Join-Path $ReleaseRoot "windows\portable")
$LinuxPortDir  = New-Item -ItemType Directory -Force (Join-Path $ReleaseRoot "linux\portable")
$LinuxRecDir   = New-Item -ItemType Directory -Force (Join-Path $ReleaseRoot "linux\packaging-recipes")
$DocsRelDir    = New-Item -ItemType Directory -Force (Join-Path $ReleaseRoot "documentation")
$SourceRelDir  = New-Item -ItemType Directory -Force (Join-Path $ReleaseRoot "source")

# Copy Windows deliverables from dist/
$DistDir = Join-Path $RepoRoot "dist"
foreach ($f in @("H-Terminal-Setup-x64.exe", "H-Terminal-Portable.zip", "H-Terminal-win-x64-Portable.zip", "H-Terminal-win-arm64-Portable.zip")) {
    $srcFile = Join-Path $DistDir $f
    if (Test-Path $srcFile) {
        $dest = if ($f -like "*Setup*") { $WinSetupDir.FullName } else { $WinPortDir.FullName }
        Copy-Item $srcFile $dest -Force
    }
}

# Cross-compile genuine Linux self-contained ELF binaries (x64 & arm64)
$LinuxProj = Join-Path $RepoRoot "src\HTerminal.Linux.App\HTerminal.Linux.App.csproj"
foreach ($rid in @("linux-x64", "linux-arm64")) {
    Write-Host "==> 2. Publishing Linux ELF binary for $rid (self-contained)..." -ForegroundColor Cyan
    $stageDir = Join-Path $LinuxPortDir.FullName $rid
    dotnet publish $LinuxProj `
        -c Release `
        -r $rid `
        --self-contained true `
        -p:PublishSingleFile=false `
        -p:DebugType=None `
        -o $stageDir

    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }

    $elfPath = Join-Path $stageDir "h-terminal"
    if (-not (Test-Path $elfPath)) { throw "ELF binary missing at $elfPath" }

    # Verify ELF header (0x7F 'E' 'L' 'F') and e_machine (0x3E = x86_64, 0xB7 = AArch64)
    $bytes = [IO.File]::ReadAllBytes($elfPath)
    if ($bytes.Length -lt 20 -or $bytes[0] -ne 0x7F -or $bytes[1] -ne 0x45 -or $bytes[2] -ne 0x4C -or $bytes[3] -ne 0x46) {
        throw "Invalid ELF header for $elfPath"
    }
    $machine = [BitConverter]::ToUInt16($bytes, 18)
    $expectedMachine = if ($rid -eq "linux-x64") { 0x3E } else { 0xB7 }
    if ($machine -ne $expectedMachine) {
        throw "Unexpected ELF machine 0x$($machine.ToString('X')) for $rid (expected 0x$($expectedMachine.ToString('X')))"
    }
    Write-Host "    Verified ELF binary ($rid): $elfPath (e_machine=0x$($machine.ToString('X')), $([Math]::Round($bytes.Length/1024, 1)) KB)" -ForegroundColor Green

    foreach ($doc in @("README.md", "README_AR.md", "LICENSE", "COPYRIGHT.md", "THIRD_PARTY_NOTICES.md", "INSTALLATION_LINUX.md")) {
        $dp = Join-Path $RepoRoot $doc
        if (Test-Path $dp) { Copy-Item $dp $stageDir -Force }
    }
    foreach ($assetRel in @("assets\icons\h-terminal.png", "assets\icons\h-terminal.svg", "assets\linux\h-terminal.desktop")) {
        $ap = Join-Path $RepoRoot $assetRel
        if (Test-Path $ap) { Copy-Item $ap $stageDir -Force }
    }

    $tarFile = Join-Path $LinuxPortDir.FullName "h-terminal-$Version-$rid.tar.gz"
    if (Get-Command tar -ErrorAction SilentlyContinue) {
        tar -czf $tarFile -C $stageDir .
    }
    else {
        Compress-Archive -Path "$stageDir\*" -DestinationPath (Join-Path $LinuxPortDir.FullName "h-terminal-$Version-$rid.zip") -Force
    }
}

# Copy Linux packaging recipes & assets so CI/Linux users can produce .deb/.rpm/AppImage/Flatpak/Arch cleanly
Copy-Item (Join-Path $RepoRoot "packaging\linux\*") $LinuxRecDir.FullName -Recurse -Force
Copy-Item (Join-Path $RepoRoot "assets") (Join-Path $ReleaseRoot "linux\assets") -Recurse -Force
Copy-Item (Join-Path $RepoRoot "assets\branding") (Join-Path $ReleaseRoot "branding") -Recurse -Force

# Documentation bundle
foreach ($doc in @(
    "README.md", "README_AR.md", "LICENSE", "COPYRIGHT.md", "THIRD_PARTY_NOTICES.md",
    "CONTRIBUTING.md", "CHANGELOG.md", "SECURITY.md", "ARCHITECTURE.md",
    "ARABIC_RENDERING.md", "TERMINAL_ENGINE.md", "INSTALLATION_LINUX.md",
    "INSTALLATION_WINDOWS.md", "BUILD_GUIDE.md", "SUPPORTED_PLATFORMS.md"
)) {
    $dp = Join-Path $RepoRoot $doc
    if (Test-Path $dp) { Copy-Item $dp $DocsRelDir.FullName -Force }
}
Copy-Item (Join-Path $RepoRoot "docs") (Join-Path $DocsRelDir.FullName "docs") -Recurse -Force

# Clean source archive via git archive
if (-not $SkipSourceArchive -and (Get-Command git -ErrorAction SilentlyContinue)) {
    Push-Location $RepoRoot
    try {
        git archive --format=zip --output (Join-Path $SourceRelDir.FullName "H-Terminal-$Version-src.zip") HEAD
    }
    finally {
        Pop-Location
    }
}

# Master SHA256SUMS.txt across release/ archives and binaries
$sumLines = @()
$releasePrefixLen = $ReleaseRoot.TrimEnd('\', '/').Length + 1
Get-ChildItem $ReleaseRoot -Recurse -File | Where-Object {
    $_.Extension -in @(".exe", ".zip", ".gz") -or $_.Name -eq "h-terminal"
} | Sort-Object FullName | ForEach-Object {
    $rel = $_.FullName.Substring($releasePrefixLen).Replace('\', '/')
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $sumLines += "$hash  $rel"
}
$sumLines | Set-Content -Path (Join-Path $ReleaseRoot "SHA256SUMS.txt") -Encoding UTF8

Write-Host "==> Cross-platform release prepared successfully under release/ with $($sumLines.Count) verified SHA256 entries." -ForegroundColor Green
