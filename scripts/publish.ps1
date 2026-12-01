<#
.SYNOPSIS
    Publishes Self-Contained Single-File H-Terminal.exe + Portable ZIP + Setup EXE + Release ZIP + SHA256SUMS.txt
#>
[CmdletBinding()]
param(
    [string[]]$Runtimes = @("win-x64", "win-arm64")
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path "$PSScriptRoot\.."
$DistDir = Join-Path $RepoRoot "dist"
$AppProj = Join-Path $RepoRoot "src\HTerminal.App\HTerminal.App.csproj"
$IssFile = Join-Path $RepoRoot "installer\H-Terminal.iss"

if (Test-Path $DistDir) { Remove-Item $DistDir -Recurse -Force }
New-Item -ItemType Directory -Path $DistDir | Out-Null

$hashLines = @()

foreach ($rid in $Runtimes) {
    Write-Host "==> Publishing H-Terminal for $rid (Self-Contained Single-File)..." -ForegroundColor Cyan
    $outDir = Join-Path $DistDir "H-Terminal-$rid-Portable"

    dotnet publish $AppProj `
        -c Release `
        -r $rid `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None `
        -o $outDir

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed for $rid with exit code $LASTEXITCODE"
    }

    $exePath = Join-Path $outDir "H-Terminal.exe"
    if (-not (Test-Path $exePath)) {
        throw "Publish succeeded but H-Terminal.exe was not found at $exePath"
    }

    $exeHash = (Get-FileHash $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
    $hashLines += "$exeHash  H-Terminal-$rid-Portable/H-Terminal.exe"

    $ridZipPath = Join-Path $DistDir "H-Terminal-$rid-Portable.zip"
    Compress-Archive -Path "$outDir\*" -DestinationPath $ridZipPath -Force
    $ridZipHash = (Get-FileHash $ridZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $hashLines += "$ridZipHash  H-Terminal-$rid-Portable.zip"
}

# Canonical H-Terminal-Portable.zip (win-x64 self-contained + README + LICENSE)
$x64Dir = Join-Path $DistDir "H-Terminal-win-x64-Portable"
$portableZip = Join-Path $DistDir "H-Terminal-Portable.zip"
if (Test-Path $x64Dir) {
    $portableStage = Join-Path $DistDir "_stage_portable"
    New-Item -ItemType Directory -Path $portableStage -Force | Out-Null
    Copy-Item "$x64Dir\*" $portableStage -Recurse -Force
    foreach ($f in @("README.md", "README_AR.md", "LICENSE", "COPYRIGHT.md", "THIRD_PARTY_NOTICES.md")) {
        $fp = Join-Path $RepoRoot $f
        if (Test-Path $fp) { Copy-Item $fp $portableStage -Force }
    }
    Compress-Archive -Path "$portableStage\*" -DestinationPath $portableZip -Force
    Remove-Item $portableStage -Recurse -Force
    $pHash = (Get-FileHash $portableZip -Algorithm SHA256).Hash.ToLowerInvariant()
    $hashLines += "$pHash  H-Terminal-Portable.zip"
}

# Build Inno Setup x64 Installer (H-Terminal-Setup-x64.exe)
$iscc = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
if (-not $iscc) {
    $candidate = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    if (Test-Path $candidate) { $iscc = $candidate }
}

if ($iscc -and (Test-Path $IssFile)) {
    Write-Host "==> Building Windows Installer with Inno Setup ($iscc)..." -ForegroundColor Cyan
    & $iscc $IssFile
    if ($LASTEXITCODE -ne 0) {
        throw "ISCC.exe failed with exit code $LASTEXITCODE"
    }
    $setupExe = Join-Path $DistDir "H-Terminal-Setup-x64.exe"
    if (Test-Path $setupExe) {
        $sHash = (Get-FileHash $setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
        $hashLines += "$sHash  H-Terminal-Setup-x64.exe"
    }
}
else {
    Write-Warning "ISCC.exe not found. Skipping H-Terminal-Setup-x64.exe compilation."
}

# Write preliminary SHA256SUMS.txt
$shaFile = Join-Path $DistDir "SHA256SUMS.txt"
$hashLines | Set-Content -Path $shaFile -Encoding UTF8

# Build H-Terminal-Release.zip containing installer, portable, arm64, docs, and checksums
$releaseZip = Join-Path $DistDir "H-Terminal-Release.zip"
$releaseStage = Join-Path $DistDir "_stage_release"
New-Item -ItemType Directory -Path $releaseStage -Force | Out-Null

foreach ($item in @("H-Terminal-Setup-x64.exe", "H-Terminal-Portable.zip", "H-Terminal-win-arm64-Portable.zip", "SHA256SUMS.txt")) {
    $src = Join-Path $DistDir $item
    if (Test-Path $src) { Copy-Item $src $releaseStage -Force }
}

$docsOut = Join-Path $releaseStage "docs"
New-Item -ItemType Directory -Path $docsOut -Force | Out-Null
Get-ChildItem $RepoRoot -Filter "*.md" | ForEach-Object { Copy-Item $_.FullName $docsOut -Force }
if (Test-Path (Join-Path $RepoRoot "docs")) {
    Copy-Item (Join-Path $RepoRoot "docs\*") $docsOut -Recurse -Force
}

Compress-Archive -Path "$releaseStage\*" -DestinationPath $releaseZip -Force
Remove-Item $releaseStage -Recurse -Force

$relHash = (Get-FileHash $releaseZip -Algorithm SHA256).Hash.ToLowerInvariant()
$hashLines += "$relHash  H-Terminal-Release.zip"
$hashLines | Set-Content -Path $shaFile -Encoding UTF8

Write-Host "==> Release artifacts and SHA256SUMS.txt generated in $DistDir" -ForegroundColor Green
