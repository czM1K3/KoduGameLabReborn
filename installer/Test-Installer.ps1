# Smoke test: installs the built setup silently for the current user into a temporary folder, checks the files,
# then uninstalls it. It does not start the game (CI runners have no usable OpenGL).
# Don't run it on a machine where Kodu Game Lab Reborn is installed: it would take over that installation.
param(
    [Parameter(Mandatory = $true)][string]$Setup
)

$ErrorActionPreference = 'Stop'
$dir = Join-Path ([IO.Path]::GetTempPath()) ("kodu-setup-test-" + [Guid]::NewGuid().ToString('N'))
$log = "$dir.log"

$appId = '{6F1D3B52-0C7E-4E4B-9A61-2E5C8B7D4A19}_is1'
foreach ($hive in 'HKCU:', 'HKLM:') {
    if (Test-Path "$hive\Software\Microsoft\Windows\CurrentVersion\Uninstall\$appId") {
        throw 'Kodu Game Lab Reborn is already installed here; not running the test.'
    }
}

$p = Start-Process $Setup -Wait -PassThru -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART',
    '/CURRENTUSER', '/TASKS=""', "/DIR=`"$dir`"", "/LOG=`"$log`""
if ($p.ExitCode -ne 0) {
    Get-Content $log -Tail 50
    throw "Setup exited with $($p.ExitCode)"
}

$missing = 'Boku.exe', 'BokuSettings.exe', 'coreclr.dll', 'SDL2.dll', 'Content\Audio\Sound Bank.xsb',
    'ContentHiDef', 'Content\Xml\Boku Settings.xml', 'LICENSE.TXT', 'unins000.exe' |
    Where-Object { -not (Test-Path (Join-Path $dir $_)) }
if ($missing) { throw "Installed files missing: $($missing -join ', ')" }

$group = Join-Path ([Environment]::GetFolderPath('Programs')) 'Kodu Game Lab Reborn'
$shortcuts = 'Kodu Game Lab Reborn.lnk', 'Configure Kodu Game Lab Reborn.lnk' | ForEach-Object { Join-Path $group $_ }
$missing = $shortcuts | Where-Object { -not (Test-Path $_) }
if ($missing) { throw "Start menu shortcuts missing: $($missing -join ', ')" }

$p = Start-Process (Join-Path $dir 'unins000.exe') -Wait -PassThru -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
if ($p.ExitCode -ne 0) { throw "Uninstall exited with $($p.ExitCode)" }
# The uninstaller finishes in a copy of itself, so give the folder a moment to disappear.
for ($i = 0; $i -lt 60 -and (Test-Path (Join-Path $dir 'Boku.exe')); $i++) { Start-Sleep -Seconds 1 }
if (Test-Path (Join-Path $dir 'Boku.exe')) { throw 'Uninstall left the game behind' }
if ($shortcuts | Where-Object { Test-Path $_ }) { throw 'Uninstall left Start menu shortcuts behind' }

Remove-Item $log -ErrorAction SilentlyContinue
Write-Host 'Installer test passed.'
