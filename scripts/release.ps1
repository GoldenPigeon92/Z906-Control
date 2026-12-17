#requires -Version 5.1
<#
.SYNOPSIS
    Baut versionierte GitHub-Release-Artefakte für Z906 Control.

.DESCRIPTION
    - Liest die Version aus der zentralen VERSION-Datei.
    - Publiziert die Desktop-App als win-x64 (standardmäßig self-contained).
    - Publiziert die Web-UI und packt beide Artefakte als ZIP.
    - Schreibt für jede ZIP eine SHA256-Prüfsumme.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\release.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -FrameworkDependent
#>
[CmdletBinding()]
param(
    [string]$Version,
    [string]$OutputDir,
    [switch]$FrameworkDependent
)

$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $scriptRoot
if (-not $OutputDir) { $OutputDir = Join-Path $repoRoot 'artifacts' }

if (-not $Version) {
    $Version = (Get-Content -Raw -Path (Join-Path $repoRoot 'VERSION')).Trim()
}
if (-not $Version) { throw 'Keine Version in VERSION gefunden.' }

$desktopProject = Join-Path $repoRoot 'desktop\Z906.Desktop\Z906.Desktop.csproj'
$webProject = Join-Path $repoRoot 'desktop\Z906.Web\Z906.Web.csproj'

function Write-Sha256 {
    param([string]$Path)
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath "$Path.sha256" -Value "$hash  $(Split-Path -Leaf $Path)" -Encoding ASCII
}

$selfContained = -not $FrameworkDependent
$selfContainedArg = if ($selfContained) { 'true' } else { 'false' }
$packageSuffix = if ($FrameworkDependent) { '-fdd' } else { '' }
$stageRoot = Join-Path $env:TEMP ('z906-release-' + [guid]::NewGuid().ToString('N'))
$desktopStage = Join-Path $stageRoot 'desktop'
$webStage = Join-Path $stageRoot 'web'

New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
New-Item -ItemType Directory -Path $desktopStage -Force | Out-Null
New-Item -ItemType Directory -Path $webStage -Force | Out-Null

try {
    Write-Host "Z906 Control $Version wird als Release vorbereitet ..." -ForegroundColor Cyan

    Write-Host 'Baue Desktop (win-x64) ...' -ForegroundColor Cyan
    & dotnet publish $desktopProject -c Release -r win-x64 --self-contained $selfContainedArg "-p:Version=$Version" -o $desktopStage | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish (Desktop) fehlgeschlagen: $LASTEXITCODE" }

    $exe = Join-Path $desktopStage 'Z906.Desktop.exe'
    if (-not (Test-Path -LiteralPath $exe)) { throw "EXE fehlt im Publish-Output: $exe" }

    $desktopZip = Join-Path $OutputDir "Z906.Control.${Version}.win-x64${packageSuffix}.zip"
    Compress-Archive -Path (Join-Path $desktopStage '*') -DestinationPath $desktopZip -Force
    Write-Sha256 $desktopZip

    Write-Host 'Baue Web-UI ...' -ForegroundColor Cyan
    & dotnet publish $webProject -c Release -o $webStage | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish (Web) fehlgeschlagen: $LASTEXITCODE" }

    $wwwroot = Join-Path $webStage 'wwwroot'
    if (-not (Test-Path -LiteralPath $wwwroot)) { throw "Publish-Output fehlt: $wwwroot" }

    $webZip = Join-Path $OutputDir "Z906.Control.Web.${Version}.zip"
    Compress-Archive -Path (Join-Path $wwwroot '*') -DestinationPath $webZip -Force
    Write-Sha256 $webZip

    Write-Host ''
    Write-Host 'Release-Artefakte:' -ForegroundColor Green
    Write-Host "  $desktopZip"
    Write-Host "  $desktopZip.sha256"
    Write-Host "  $webZip"
    Write-Host "  $webZip.sha256"
    Write-Host ''
    $tagHint = 'Tag-Vorschlag: git tag -a v{0} -m "Z906 Control {0}"' -f $Version
    Write-Host $tagHint -ForegroundColor DarkGray
}
finally {
    if (Test-Path -LiteralPath $stageRoot) {
        Remove-Item -LiteralPath $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
