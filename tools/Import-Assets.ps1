<#
.SYNOPSIS
  Copies the game assets from the read-only original trees into this repo (Git LFS tracks the big ones).

.DESCRIPTION
  Copies exactly what the content build and the output folder use, nothing else:
    - every <Compile> item of BokuContent.contentproj except effects (shaders live in the repo already, with // PORT: edits)
      and the FBX files that are not built (the 102 fallback models, R4, and the XACT project)
    - every item with <CopyToOutputDirectory> (levels, xml, maps, dds, texts)
    - Audio\Win\* (prebuilt XACT banks)
    - the XNA-built .xnb for the fallback models, from KoduOriginalCompiled, into Boku\Content\Prebuilt
  Not copied: the 600 XACT source .wav files, .psd/.max/.pdn art sources, the unused FBX sources of the fallback models.
  Existing files in the repo are never overwritten (patched Sound Bank.xsb, generated LineNumbers.spritefont).
  After running it, run tools\Generate-Mgcb.ps1 so the .mgcb/.props files point at the repo copies.
#>
param(
    [string]$OriginalRoot  = (Join-Path $PSScriptRoot '..\..\KoduOriginal\main'),
    [string]$ReferenceRoot = (Join-Path $PSScriptRoot '..\..\KoduOriginalCompiled\Content'),
    [string]$RepoRoot      = (Join-Path $PSScriptRoot '..')
)
$ErrorActionPreference = 'Stop'
$OriginalRoot  = (Resolve-Path $OriginalRoot).Path
$ReferenceRoot = (Resolve-Path $ReferenceRoot).Path
$RepoRoot      = (Resolve-Path $RepoRoot).Path
$src  = Join-Path $OriginalRoot 'Boku\Content'
$dst  = Join-Path $RepoRoot 'Boku\Content'
$pre  = Join-Path $dst 'Prebuilt'

$fallback = @{}
Get-Content (Join-Path $PSScriptRoot 'fbx-xnb-fallback.txt') | Where-Object { $_.Trim() } |
    ForEach-Object { $fallback[$_.Trim().Replace('/', '\').ToLower()] = $_.Trim().Replace('/', '\') }

$x  = [xml](Get-Content (Join-Path $src 'BokuContent.contentproj') -Encoding UTF8)
$ns = New-Object Xml.XmlNamespaceManager($x.NameTable)
$ns.AddNamespace('m', 'http://schemas.microsoft.com/developer/msbuild/2003')

$files = New-Object System.Collections.Generic.List[object]   # @{From; To}
function Add-File([string]$from, [string]$to) { $files.Add(@{ From = $from; To = $to }) }

foreach ($i in $x.SelectNodes('//m:Compile', $ns)) {
    $rel = $i.Include
    if ($rel -eq 'Audio\Kodu.xap') { continue }
    if ($i.Importer -eq 'EffectImporter') { continue }
    if ($fallback.ContainsKey($rel.ToLower())) { continue }
    Add-File (Join-Path $src $rel) (Join-Path $dst $rel)
}
foreach ($n in $x.SelectNodes('//m:*[m:CopyToOutputDirectory]', $ns)) {
    Add-File (Join-Path $src $n.Include) (Join-Path $dst $n.Include)
}
foreach ($f in Get-ChildItem (Join-Path $src 'Audio\Win') -File) {
    Add-File $f.FullName (Join-Path $dst "Audio\Win\$($f.Name)")
}
foreach ($w in ($fallback.Values | ForEach-Object { [IO.Path]::ChangeExtension($_, $null).TrimEnd('.') } | Sort-Object)) {
    Add-File (Join-Path $ReferenceRoot "$w.xnb") (Join-Path $pre "$w.xnb")
    $sub = Join-Path $ReferenceRoot $w
    if (Test-Path $sub -PathType Container) {
        foreach ($s in Get-ChildItem $sub -Filter *.xnb) { Add-File $s.FullName (Join-Path $pre "$w\$($s.Name)") }
    }
}

$copied = 0; $skipped = 0; $bytes = 0
foreach ($f in $files) {
    if (-not (Test-Path -LiteralPath $f.From)) { throw "Missing source: $($f.From)" }
    if (Test-Path -LiteralPath $f.To) { $skipped++; continue }
    New-Item -ItemType Directory -Force (Split-Path $f.To) | Out-Null
    Copy-Item -LiteralPath $f.From -Destination $f.To
    $copied++; $bytes += (Get-Item -LiteralPath $f.From).Length
}
Write-Host ("{0} files copied ({1:N0} MB), {2} already in the repo" -f $copied, ($bytes / 1MB), $skipped)
