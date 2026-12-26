# Publishes the game (self-contained, win-x64) and packs it into a Windows installer with Inno Setup.
#
#   powershell -File installer/Build-Installer.ps1                  # -> installer/output/...-setup.exe
#   powershell -File installer/Build-Installer.ps1 -Version 1.7.0
#
# Needs what the build needs (CLAUDE.md), Git LFS files checked out, and Inno Setup 6.3 or newer
# (ISCC.exe on PATH, in Program Files, or given with -Iscc).
param(
    # Version shown by the installer, x.y.z[.w]. Default: AssemblyVersion of the game.
    [string]$Version,
    [string]$Iscc
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $Version) {
    $info = Get-Content -Raw (Join-Path $root 'Boku/Properties/AssemblyInfo.cs')
    if ($info -notmatch '(?m)^\[assembly: AssemblyVersion\("([0-9.]+)"\)\]') {
        throw 'AssemblyVersion not found in AssemblyInfo.cs'
    }
    $Version = $Matches[1]
}
if ($Version -notmatch '^\d+(\.\d+){1,3}$') {
    throw "Version '$Version' is not of the form x.y[.z[.w]]"
}

if (-not $Iscc) {
    $onPath = Get-Command iscc.exe -ErrorAction SilentlyContinue
    $candidates = @(
        $(if ($onPath) { $onPath.Source }),
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )
    $Iscc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $Iscc -or -not (Test-Path $Iscc)) {
    throw 'ISCC.exe (Inno Setup) not found. Install it or pass -Iscc <path>.'
}

# A Git LFS pointer instead of an asset would build a broken game or fail deep in the content build.
$sample = Join-Path $root 'Boku/Content/Audio/Win/Streaming Wave Bank.xwb'
if ((Get-Item $sample).Length -lt 1MB) {
    throw 'Game assets are Git LFS pointers. Run "git lfs pull" first.'
}

# Publish from scratch, so files left by an earlier publish don't end up in the installer.
$publish = Join-Path $root 'Boku/bin/Release/net9.0/win-x64/publish'
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }

Push-Location (Join-Path $root 'Boku')
try {
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw 'dotnet tool restore failed' }
}
finally { Pop-Location }

dotnet publish (Join-Path $root 'Boku/Boku.csproj') -c Release -r win-x64 --self-contained
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

foreach ($file in 'Boku.exe', 'BokuSettings.exe', 'Content', 'ContentHiDef') {
    if (-not (Test-Path (Join-Path $publish $file))) { throw "Publish output lacks $file" }
}

$output = Join-Path $PSScriptRoot 'output'
& $Iscc "/DAppVersion=$Version" "/DSourceDir=$publish" "/DOutputDir=$output" (Join-Path $PSScriptRoot 'Kodu.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed' }

Write-Host "Installer: $(Join-Path $output "KoduGameLabReborn-$Version-win-x64-setup.exe")"
