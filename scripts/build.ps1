<#
.SYNOPSIS
    Builds the entire H-Terminal solution and executes all xUnit test suites.
#>
[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path "$PSScriptRoot\.."

Write-Host "==> Restoring NuGet packages..." -ForegroundColor Cyan
dotnet restore "$RepoRoot\H-Terminal.sln"

Write-Host "==> Building H-Terminal ($Configuration)..." -ForegroundColor Cyan
dotnet build "$RepoRoot\H-Terminal.sln" -c $Configuration --no-restore

Write-Host "==> Running all test suites (Unit, Arabic, Integration, Performance)..." -ForegroundColor Cyan
dotnet test "$RepoRoot\H-Terminal.sln" -c $Configuration --no-build --verbosity normal

Write-Host "==> Build and tests completed successfully." -ForegroundColor Green
