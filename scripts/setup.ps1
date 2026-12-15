# Prepares a fresh checkout or git worktree: restores NuGet packages and installs Raycast's npm dependencies.
# Safe to re-run. bin/, obj/ and node_modules/ are gitignored, so a new worktree starts without them.

param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$raycast = Join-Path $root 'raycast'
$minNode = [version]'22.14'

function Assert-Native([string]$what) {
    if ($LASTEXITCODE -ne 0) { throw "$what failed with exit code $LASTEXITCODE" }
}

$sdk = (& dotnet --list-sdks 2>$null | ForEach-Object { [version]($_ -split ' ')[0].Split('-')[0] } | Sort-Object -Descending | Select-Object -First 1)
if (-not $sdk -or $sdk.Major -lt 10) {
    throw ".NET SDK 10 or newer is required (found: $sdk). Install it with: winget install Microsoft.DotNet.SDK.10"
}

$nodeVersion = try { [version]((& node --version) -replace '^v', '') } catch { $null }
if (-not $nodeVersion -or $nodeVersion -lt $minNode) {
    throw "Node $minNode or newer is required (found: $nodeVersion). Install it with: winget install OpenJS.NodeJS.LTS"
}

Write-Host '==> dotnet restore'
dotnet restore (Join-Path $root 'Ludex.sln') --nologo -v q
Assert-Native 'dotnet restore'

Write-Host '==> npm ci (raycast)'
Push-Location $raycast
try {
    npm ci --no-audit --no-fund
    Assert-Native 'npm ci'
}
finally { Pop-Location }

if (-not $SkipBuild) {
    Write-Host '==> dotnet build'
    dotnet build (Join-Path $root 'Ludex.sln') -c Release --no-restore --nologo -v q
    Assert-Native 'dotnet build'

    Write-Host '==> raycast build'
    Push-Location $raycast
    try {
        npm run build
        Assert-Native 'raycast build'
    }
    finally { Pop-Location }
}

$devMode = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' -Name AllowDevelopmentWithoutDevLicense -ErrorAction SilentlyContinue
if (-not $devMode -or $devMode.AllowDevelopmentWithoutDevLicense -ne 1) {
    Write-Warning 'Developer Mode is off: needed only to deploy the Command Palette extension.'
}

Write-Host 'Ready. Flow plugin: .\scripts\deploy.ps1. Command Palette: deploy from Visual Studio (docs/command-palette.md).'
