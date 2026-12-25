<#
.SYNOPSIS
  Generates Boku/Content/Content.mgcb and Boku/ContentHiDef/ContentHiDef.mgcb from the original
  XNA content projects (BokuContent.contentproj / ContentHiDef.contentproj).

.DESCRIPTION
  Only <Compile> items are built (XNA builds nothing else; <None> items with an Importer are
  just metadata, and the reference build has no .xnb for them). Asset names are kept
  (<dir>/<Name>), so the game's "Content\Textures\Foo" paths keep working.
  The assets live in the repo (Boku/Content, imported by tools/Import-Assets.ps1, big files in Git LFS), so
  the .mgcb files use paths relative to their own folder. The original tree is only read for the
  .contentproj metadata (importer/processor/parameters).

  Re-run after changing the mapping rules below, then review the diff.
#>
param(
    [string]$OriginalRoot = (Join-Path $PSScriptRoot '..\..\KoduOriginal\main'),
    [string]$RepoRoot     = (Join-Path $PSScriptRoot '..'),
    [string]$ReferenceRoot = (Join-Path $PSScriptRoot '..\Boku\Content\Prebuilt')
)
$ErrorActionPreference = 'Stop'
$ReferenceRoot = (Resolve-Path $ReferenceRoot).Path
$OriginalRoot = (Resolve-Path $OriginalRoot).Path
$RepoRoot     = (Resolve-Path $RepoRoot).Path

function Get-RelativePath([string]$from, [string]$to) {
    $f = (New-Object Uri(($from.TrimEnd('\') + '\')))
    $t = (New-Object Uri($to))
    [Uri]::UnescapeDataString($f.MakeRelativeUri($t).ToString())
}

# Items we deliberately skip. PORT: XACT project, MonoGame has no importer (R2).
$skip = @('Audio\Kodu.xap')

# PORT (R4/D4): FBX files MonoGame's Assimp importer cannot read (FBX 6.0/6.1, only 2011+ is supported).
# They are NOT built; the XNA-built .xnb from the reference build is shipped instead (see FallbackModels.props).
$fbxFallback = @{}
Get-Content (Join-Path $PSScriptRoot 'fbx-xnb-fallback.txt') | Where-Object { $_.Trim() } |
    ForEach-Object { $fbxFallback[$_.Trim().Replace('\', '/').ToLower()] = $_.Trim().Replace('\', '/') }
$fallbackAssets = New-Object System.Collections.Generic.List[string]

# PORT (R8): fonts that are not installed on a stock Windows. The spritefont is copied with FontName
# changed to the TTF file name (MonoGame looks for "<FontName>.ttf" next to the .spritefont first);
# the TTF is committed in Boku/Content/Fonts (lower-case .ttf: MonoGame only probes lower-case extensions on Linux).
$fontOverrides = @{
    'Fonts/LineNumbers.spritefont' = @{ FontName = 'BRLNSDB'; Ttf = 'BRLNSDB.ttf' }
}

# PORT: textures the port added to Boku/Content (paths relative to it). PlayStation button pictures are
# drawn by tools/Draw-PlayStationIcons.ps1.
$portTextures = @(
    'Textures/Ui2d/PSCrossButton.png',
    'Textures/Ui2d/PSCircleButton.png',
    'Textures/Ui2d/PSSquareButton.png',
    'Textures/Ui2d/PSTriangleButton.png',
    'Textures/Ui2d/PSOptionsButton.png',
    'Textures/Ui2d/PSCreateButton.png'
)

# Importer / processor names that exist in MonoGame under the same name.
$passthroughParams = @{
    'TextureProcessor' = @('ColorKeyEnabled','PremultiplyAlpha','GenerateMipmaps','TextureFormat')
    'AnimatedModelProcessor' = @('Scale','RotationX','PremultiplyVertexColors','PremultiplyTextureAlpha')
    'UIModelProcessor'       = @('Scale','RotationX','PremultiplyVertexColors','PremultiplyTextureAlpha')
    'ModelProcessor'         = @('Scale','RotationX','PremultiplyVertexColors','PremultiplyTextureAlpha')
}

function New-Mgcb {
    param([string]$ProjFile, [string]$OutFile, [string]$SourceRoot, [string]$Header)

    $x  = [xml](Get-Content $ProjFile -Encoding UTF8)
    $ns = New-Object Xml.XmlNamespaceManager($x.NameTable)
    $ns.AddNamespace('m', 'http://schemas.microsoft.com/developer/msbuild/2003')

    $outDir  = Split-Path $OutFile
    $relSrc  = (Get-RelativePath $outDir ($SourceRoot.TrimEnd('\') + '\')).TrimEnd('/')
    $pipeRel = (Get-RelativePath $outDir (Join-Path $RepoRoot 'Boku.ContentPipeline\bin\pipeline\Boku.ContentPipeline.dll'))

    $sb = New-Object Text.StringBuilder
    [void]$sb.AppendLine($Header)
    [void]$sb.AppendLine(@"

#----------------------------- Global Properties ----------------------------#

/outputDir:bin/`$(Platform)
/intermediateDir:obj/`$(Platform)
/platform:DesktopGL
/config:
/profile:HiDef
/compress:False

#-------------------------------- References --------------------------------#

/reference:$pipeRel

#---------------------------------- Content ---------------------------------#

"@)

    $count = 0
    $seen  = @{}
    foreach ($i in $x.SelectNodes('//m:Compile', $ns)) {
        if ($skip -contains $i.Include) { continue }
        if ($i.Include -match '[;]') { throw "';' in asset path: $($i.Include)" }

        $dir  = (Split-Path $i.Include).Replace('\', '/')
        $dest = if ($dir) { "$dir/$($i.Name)" } else { $i.Name }
        $src  = $i.Include.Replace('\', '/')
        if ($seen.ContainsKey($dest.ToLower())) { throw "Duplicate asset: $dest" }
        $seen[$dest.ToLower()] = 1

        if ($SourceRoot -like '*\Boku\Content' -and $fbxFallback.ContainsKey($src.ToLower())) {
            $fallbackAssets.Add($dest)
            continue
        }
        $buildSrc = if ($relSrc) { "$relSrc/$src" } else { $src }
        if ($i.Importer -eq 'EffectImporter') {
            # PORT (R1): shaders are copied into the repo (small text files that get // PORT: edits).
            if (-not (Test-Path (Join-Path $outDir $i.Include))) { throw "Shader missing in repo: $($i.Include)" }
            $buildSrc = $src
        }
        if ($fontOverrides.ContainsKey($src)) {
            # Tweaked copy lives in the repo (Boku/Content/Fonts), generated, small.
            $ov = $fontOverrides[$src]
            $fontDir = Join-Path $outDir 'Fonts'
            New-Item -ItemType Directory -Force $fontDir | Out-Null
            $xml = Get-Content (Join-Path $SourceRoot $i.Include) -Raw -Encoding UTF8
            $xml = [regex]::Replace($xml, '<FontName>[^<]*</FontName>', "<FontName>$($ov.FontName)</FontName>")
            [IO.File]::WriteAllText((Join-Path $fontDir ([IO.Path]::GetFileName($src))), $xml, (New-Object Text.UTF8Encoding($false)))
            $buildSrc = $src
        }

        [void]$sb.AppendLine("#begin $src")
        [void]$sb.AppendLine("/importer:$($i.Importer)")
        # PORT (R10): effects go through KoduEffectProcessor, which keeps the uniforms MonoGame's compiler drops.
        $proc = if ($i.Processor -eq 'EffectProcessor') { 'KoduEffectProcessor' } else { $i.Processor }
        [void]$sb.AppendLine("/processor:$proc")
        $allowed = $passthroughParams[$i.Processor]
        foreach ($c in $i.ChildNodes) {
            if ($c.LocalName -like 'ProcessorParameters_*') {
                $p = $c.LocalName.Substring('ProcessorParameters_'.Length)
                if ($allowed -and ($allowed -contains $p)) {
                    [void]$sb.AppendLine("/processorParam:$p=$($c.InnerText)")
                } elseif ($i.Processor -notlike '*ModelProcessor') {
                    # (Model items carry stale texture params in the original project; XNA ignored them.)
                    Write-Warning "Dropped $p on $src ($($i.Processor))"
                }
            }
        }
        [void]$sb.AppendLine("/build:$buildSrc;$dest")
        [void]$sb.AppendLine()
        $count++
    }

    if ($SourceRoot -like '*\Boku\Content') {
        # PORT: textures added by the port (not in BokuContent.contentproj), same settings as the UI2D button pictures.
        foreach ($src in $portTextures) {
            $dest = $src.Substring(0, $src.LastIndexOf('.'))
            if ($seen.ContainsKey($dest.ToLower())) { throw "Duplicate asset: $dest" }
            $seen[$dest.ToLower()] = 1
            if (-not (Test-Path (Join-Path $outDir $src))) { throw "Port texture missing: $src" }
            [void]$sb.AppendLine("#begin $src")
            [void]$sb.AppendLine("/importer:TextureImporter")
            [void]$sb.AppendLine("/processor:TextureProcessor")
            [void]$sb.AppendLine("/processorParam:ColorKeyEnabled=False")
            [void]$sb.AppendLine("/processorParam:PremultiplyAlpha=False")
            [void]$sb.AppendLine("/build:$src;$dest")
            [void]$sb.AppendLine()
            $count++
        }
    }
    [IO.File]::WriteAllText($OutFile, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))
    Write-Host "$OutFile : $count assets"

    if ($SourceRoot -like '*\Boku\Content') {
        # Raw files the original project copied to the output (levels, xml, maps, dds, texts) + the prebuilt XACT banks.
        $r = New-Object Text.StringBuilder
        [void]$r.AppendLine('<!-- GENERATED by tools/Generate-Mgcb.ps1. Files the original BokuContent.contentproj copied as-is')
        [void]$r.AppendLine('     (CopyToOutputDirectory), plus the prebuilt XACT banks (Phase 4). The files are in Boku/Content (Git LFS). -->')
        [void]$r.AppendLine('<Project>')
        [void]$r.AppendLine('  <ItemGroup>')
        $nraw = 0
        foreach ($n in $x.SelectNodes('//m:*[m:CopyToOutputDirectory]', $ns)) {
            if ($n.Include -like 'Xml\Localizable\*\*') { continue }   # PORT: taken from the repo, below
            [void]$r.AppendLine("    <Content Include=`"`$(KoduSourceContent)\$($n.Include)`" Link=`"Content\$($n.Include)`" CopyToOutputDirectory=`"PreserveNewest`" />")
            $nraw++
        }
        # PORT: the port adds languages and drops unused files, so the translations are listed from the repo.
        foreach ($f in (Get-ChildItem (Join-Path $SourceRoot 'Xml\Localizable\*\*.xml') -File | Sort-Object FullName)) {
            $rel = "Xml\Localizable\$($f.Directory.Name)\$($f.Name)"
            [void]$r.AppendLine("    <Content Include=`"`$(KoduSourceContent)\$rel`" Link=`"Content\$rel`" CopyToOutputDirectory=`"PreserveNewest`" />")
            $nraw++
        }
        foreach ($f in (Get-ChildItem (Join-Path $SourceRoot 'Audio\Win') -File | Sort-Object Name)) {
            # A patched copy in Boku\Content\Audio (made by tools\XsbPatch, PORTING_NOTES Phase 4) wins over the original.
            $src = "`$(KoduSourceContent)\Audio\Win\$($f.Name)"
            if (Test-Path (Join-Path $outDir "Audio\$($f.Name)")) { $src = "`$(MSBuildThisFileDirectory)Audio\$($f.Name)" }
            [void]$r.AppendLine("    <Content Include=`"$src`" Link=`"Content\Audio\$($f.Name)`" CopyToOutputDirectory=`"PreserveNewest`" />")
            $nraw++
        }
        [void]$r.AppendLine('  </ItemGroup>')
        [void]$r.AppendLine('</Project>')
        [IO.File]::WriteAllText((Join-Path $outDir 'RawContent.props'), $r.ToString(), (New-Object Text.UTF8Encoding($false)))
        Write-Host "RawContent.props : $nraw files"
    }

    if ($SourceRoot -like '*\Boku\Content' -and $fallbackAssets.Count -gt 0) {
        # MSBuild items that ship the reference .xnb for models we cannot import.
        $p = New-Object Text.StringBuilder
        [void]$p.AppendLine('<!-- GENERATED by tools/Generate-Mgcb.ps1. PORT (R4/D4): XNA-built model .xnb from the reference build,')
        [void]$p.AppendLine('     for FBX 6.x models that MonoGame''s FBX importer (Assimp, FBX 2011+ only) cannot read. -->')
        [void]$p.AppendLine('<Project>')
        [void]$p.AppendLine('  <ItemGroup>')
        foreach ($a in ($fallbackAssets | Sort-Object)) {
            $w = $a.Replace('/', '\')
            [void]$p.AppendLine("    <Content Include=`"`$(KoduReferenceContent)\$w.xnb`" Link=`"Content\$w.xnb`" CopyToOutputDirectory=`"PreserveNewest`" />")
            # Textures that XNA's ModelProcessor split out of the model (e.g. Models\RockIgneous\RockIgneous_0.xnb)
            $sub = Join-Path $ReferenceRoot $w
            if (Test-Path $sub -PathType Container) {
                foreach ($s in (Get-ChildItem $sub -Filter *.xnb)) {
                    [void]$p.AppendLine("    <Content Include=`"`$(KoduReferenceContent)\$w\$($s.Name)`" Link=`"Content\$w\$($s.Name)`" CopyToOutputDirectory=`"PreserveNewest`" />")
                }
            }
        }
        [void]$p.AppendLine('  </ItemGroup>')
        [void]$p.AppendLine('</Project>')
        [IO.File]::WriteAllText((Join-Path $outDir 'FallbackModels.props'), $p.ToString(), (New-Object Text.UTF8Encoding($false)))
        Write-Host "FallbackModels.props : $($fallbackAssets.Count) models"
    }
}

New-Mgcb -ProjFile (Join-Path $OriginalRoot 'Boku\Content\BokuContent.contentproj') `
         -OutFile  (Join-Path $RepoRoot 'Boku\Content\Content.mgcb') `
         -SourceRoot (Join-Path $RepoRoot 'Boku\Content') `
         -Header '# GENERATED by tools/Generate-Mgcb.ps1 from BokuContent.contentproj. Do not edit by hand.'

New-Item -ItemType Directory -Force (Join-Path $RepoRoot 'Boku\ContentHiDef') | Out-Null
New-Mgcb -ProjFile (Join-Path $OriginalRoot 'ContentHiDef\ContentHiDef.contentproj') `
         -OutFile  (Join-Path $RepoRoot 'Boku\ContentHiDef\ContentHiDef.mgcb') `
         -SourceRoot (Join-Path $OriginalRoot 'ContentHiDef') `
         -Header '# GENERATED by tools/Generate-Mgcb.ps1 from ContentHiDef.contentproj. Do not edit by hand.'
