#requires -Version 5.1
<#
.SYNOPSIS
    Baut Z906 Control im Release-Modus und registriert die App im aktuellen
    Windows-Benutzerkonto (Startmenü + Deinstallations-Eintrag).

.DESCRIPTION
    - Publiziert desktop/Z906.Desktop als win-x64.
    - Beendet eine laufende Instanz, ersetzt die alte Version im Installationsordner.
    - Legt eine Startmenü-Verknüpfung und einen HKCU-Deinstallations-Eintrag an.
    - Mit -Autostart startet die App bei der Anmeldung minimiert im Tray.

    Erneutes Ausführen aktualisiert die Installation (alte Version -> neue).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\install.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\install.ps1 -Autostart
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\Z906 Control'),
    [switch]$Autostart,
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent $scriptRoot
$project = Join-Path $repoRoot 'desktop\Z906.Desktop\Z906.Desktop.csproj'

if (-not (Test-Path $project)) {
    throw "Projekt nicht gefunden: $project"
}

# Version aus der csproj lesen
[xml]$csproj = Get-Content -Path $project
$version = @($csproj.Project.PropertyGroup.Version) | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { $version = '0.0.0' }

Write-Host "Z906 Control $version wird installiert nach:" -ForegroundColor Cyan
Write-Host "  $InstallDir"

# Laufende Instanz beenden, damit die Dateien ersetzt werden können
Get-Process -Name 'Z906.Desktop' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400

$staging = Join-Path $env:TEMP ('z906-publish-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $staging -Force | Out-Null

try {
    $selfContainedArg = if ($SelfContained) { 'true' } else { 'false' }
    Write-Host 'Baue Release ...' -ForegroundColor Cyan
    & dotnet publish $project -c Release -r win-x64 --self-contained $selfContainedArg "-p:Version=$version" -o $staging | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish fehlgeschlagen (Exitcode $LASTEXITCODE)"
    }

    # Alte Version vollständig ersetzen
    if (Test-Path $InstallDir) {
        Get-ChildItem -Path $InstallDir -Force | Remove-Item -Recurse -Force
    } else {
        New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
    }

    Copy-Item -Path (Join-Path $staging '*') -Destination $InstallDir -Recurse -Force
    Copy-Item -Path (Join-Path $scriptRoot 'uninstall.ps1') -Destination $InstallDir -Force

    $exe = Join-Path $InstallDir 'Z906.Desktop.exe'
    if (-not (Test-Path $exe)) {
        throw "EXE nicht gefunden: $exe"
    }

    # Startmenü-Verknüpfung
    $startMenu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
    $lnk = Join-Path $startMenu 'Z906 Control.lnk'
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($lnk)
    $shortcut.TargetPath = $exe
    $shortcut.WorkingDirectory = $InstallDir
    $shortcut.IconLocation = $exe
    $shortcut.Description = 'Z906 Control'
    $shortcut.Save()

    # Deinstallations-Eintrag (HKCU, kein Admin nötig)
    $uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Z906Control'
    New-Item -Path $uninstallKey -Force | Out-Null
    Set-ItemProperty -Path $uninstallKey -Name DisplayName -Value 'Z906 Control'
    Set-ItemProperty -Path $uninstallKey -Name DisplayVersion -Value $version
    Set-ItemProperty -Path $uninstallKey -Name Publisher -Value 'Z906 Control'
    Set-ItemProperty -Path $uninstallKey -Name InstallLocation -Value $InstallDir
    Set-ItemProperty -Path $uninstallKey -Name DisplayIcon -Value $exe
    Set-ItemProperty -Path $uninstallKey -Name NoModify -Value 1 -Type DWord
    Set-ItemProperty -Path $uninstallKey -Name NoRepair -Value 1 -Type DWord
    $uninstallCmd = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' +
        (Join-Path $InstallDir 'uninstall.ps1') + '"'
    Set-ItemProperty -Path $uninstallKey -Name UninstallString -Value $uninstallCmd

    # Optionaler Autostart (startet minimiert im Tray).
    # Ohne -Autostart bleibt eine in der App gesetzte Auswahl unverändert.
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if ($Autostart) {
        Set-ItemProperty -Path $runKey -Name 'Z906 Control' -Value ('"' + $exe + '" --tray')
    }

    Write-Host ''
    Write-Host "Z906 Control $version installiert." -ForegroundColor Green
    Write-Host "  EXE:       $exe"
    Write-Host "  Startmenü: $lnk"
    if ($Autostart) {
        Write-Host '  Autostart: aktiviert (startet minimiert im Tray)'
    }
    Write-Host ''
    Write-Host 'Erneut ausführen ersetzt die alte Version durch die neue.' -ForegroundColor DarkGray
}
finally {
    if (Test-Path $staging) {
        Remove-Item -Path $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
}
