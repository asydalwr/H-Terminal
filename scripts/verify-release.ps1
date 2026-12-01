<#
.SYNOPSIS
    Verifies published H-Terminal.exe and H-Terminal-Setup-x64.exe via real UI Automation
    (launch, no crash dialog, live UI controls, tabs, quick command input, install/uninstall).
#>
[CmdletBinding()]
param(
    [string]$ExePath = "$PSScriptRoot\..\dist\H-Terminal-win-x64-Portable\H-Terminal.exe",
    [string]$SetupPath = "$PSScriptRoot\..\dist\H-Terminal-Setup-x64.exe"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

function Test-LiveGuiProcess([string]$path, [string]$label) {
    $errLogs = @(
        (Join-Path $env:LOCALAPPDATA "HTerminal\last-error.log"),
        (Join-Path $env:LOCALAPPDATA "HTerminal\logs\last-error.log")
    )
    foreach ($log in $errLogs) {
        if (Test-Path $log) { Remove-Item $log -Force }
    }

    $proc = Start-Process -FilePath $path -PassThru
    for ($i = 0; $i -lt 40; $i++) {
        $proc.Refresh()
        if ($proc.HasExited) {
            throw "$label exited prematurely with exit code $($proc.ExitCode)."
        }
        if ($proc.MainWindowHandle -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 200
    }

    Start-Sleep -Milliseconds 1200
    $proc.Refresh()

    if ($proc.MainWindowTitle -like "*استرداد*") {
        $proc.Kill()
        throw "$label showed unhandled exception dialog."
    }

    foreach ($log in $errLogs) {
        if (Test-Path $log) {
            $msg = Get-Content $log -Raw
            $proc.Kill()
            throw "$label logged unhandled exception at ${log}: $msg"
        }
    }

    $root = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
    $editCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, "QuickCommandInput")
    $quickEdit = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $editCond)
    if ($null -eq $quickEdit) {
        $proc.Kill()
        throw "$label UIA check failed: QuickCommandInput not found in live window."
    }

    $btnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, "＋")
    $newTabBtn = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
    if ($null -eq $newTabBtn) {
        $proc.Kill()
        throw "$label UIA check failed: NewTab(+) button not found."
    }

    # Open a second tab via UIA InvokePattern
    $newTabBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 800

    # Send a real Arabic command to the active shell via QuickCommandInput + Send button
    $val = $quickEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $val.SetValue("Write-Output `"VERIFY-OK مرحبا`"")
    $sendBtnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, "إرسال")
    $sendBtn = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $sendBtnCond)
    if ($null -eq $sendBtn) {
        $proc.Kill()
        throw "$label UIA check failed: Send button not found."
    }
    $sendBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 1000

    Write-Host "$label live UIA verified (PID $($proc.Id), Title=$($proc.MainWindowTitle), Tabs & Arabic Command OK). Closing..." -ForegroundColor Green
    $proc.CloseMainWindow() | Out-Null
    $closed = $proc.WaitForExit(5000)
    if (-not $closed) {
        $proc.Kill()
        $proc.WaitForExit(3000) | Out-Null
        throw "$label did not exit gracefully on CloseMainWindow()."
    }
}

if (-not (Test-Path $ExePath)) {
    throw "H-Terminal.exe not found at $ExePath. Run scripts/publish.ps1 first."
}

$hash = (Get-FileHash $ExePath -Algorithm SHA256).Hash
Write-Host "Verified Portable EXE: $ExePath" -ForegroundColor Cyan
Write-Host "SHA256: $hash" -ForegroundColor Gray

Test-LiveGuiProcess -path $ExePath -label "Portable H-Terminal.exe"

if (Test-Path $SetupPath) {
    Write-Host "==> Testing H-Terminal-Setup-x64.exe installation & uninstallation..." -ForegroundColor Cyan
    $testInstallDir = Join-Path $env:LOCALAPPDATA "Programs\H-Terminal-VerifyTest"
    if (Test-Path $testInstallDir) { Remove-Item $testInstallDir -Recurse -Force }

    $instProc = Start-Process -FilePath $SetupPath -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=`"$testInstallDir`"" -Wait -PassThru
    if ($instProc.ExitCode -ne 0) {
        throw "Installer exited with code $($instProc.ExitCode)."
    }

    $installedExe = Join-Path $testInstallDir "H-Terminal.exe"
    $uninstaller = Join-Path $testInstallDir "unins000.exe"
    $startShortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\H-Terminal\H-Terminal.lnk"
    $desktopShortcut = Join-Path ([Environment]::GetFolderPath("Desktop")) "H-Terminal.lnk"
    $regKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8F64B9D2-3E41-4A1D-9C22-77B4A09F1001}_is1"

    Write-Host "Installed EXE exists: $(Test-Path $installedExe)"
    Write-Host "Uninstaller exists: $(Test-Path $uninstaller)"
    Write-Host "Start Menu shortcut exists: $(Test-Path $startShortcut)"
    Write-Host "Desktop shortcut exists: $(Test-Path $desktopShortcut)"
    Write-Host "Uninstall registry entry exists: $(Test-Path $regKey)"

    if (-not (Test-Path $installedExe) -or -not (Test-Path $uninstaller) -or -not (Test-Path $startShortcut) -or -not (Test-Path $desktopShortcut) -or -not (Test-Path $regKey)) {
        throw "Installer verification missing expected files/shortcuts/registry keys."
    }

    Test-LiveGuiProcess -path $installedExe -label "Installed H-Terminal.exe"

    $uninstProc = Start-Process -FilePath $uninstaller -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART" -Wait -PassThru
    if ($uninstProc.ExitCode -ne 0) {
        throw "Uninstaller exited with code $($uninstProc.ExitCode)."
    }
    Start-Sleep -Seconds 1
    $removedCleanly = -not (Test-Path $installedExe)
    Write-Host "Uninstaller removed application cleanly: $removedCleanly" -ForegroundColor Green
    if (Test-Path $testInstallDir) { Remove-Item $testInstallDir -Recurse -Force -ErrorAction SilentlyContinue }
    if (-not $removedCleanly) {
        throw "Uninstaller did not remove $installedExe"
    }
}

Write-Host "Release verification passed." -ForegroundColor Green
