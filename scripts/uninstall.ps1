#requires -Version 5.1
<#
.SYNOPSIS
    Entfernt Z906 Control aus dem aktuellen Windows-Benutzerkonto.

.DESCRIPTION
    Beendet die App, löscht Startmenü-Verknüpfung, Autostart- und
    Deinstallations-Eintrag und entfernt anschließend den Installationsordner.
#>
[CmdletBinding()]
param(
    [string]$InstallDir
)

$ErrorActionPreference = 'SilentlyContinue'

if (-not $InstallDir) {
    if (Test-Path (Join-Path $PSScriptRoot 'Z906.Desktop.exe')) {
        $InstallDir = $PSScriptRoot
    } else {
        $InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\Z906 Control'
    }
}

Get-Process -Name 'Z906.Desktop' | Stop-Process -Force
Start-Sleep -Milliseconds 400

Remove-Item -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Z906Control' -Recurse -Force
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Z906 Control'

$lnk = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Z906 Control.lnk'
if (Test-Path $lnk) {
    Remove-Item -Path $lnk -Force
}

Write-Host 'Z906 Control wurde entfernt.'

$exe = Join-Path $InstallDir 'Z906.Desktop.exe'
if (-not (Test-Path $exe)) {
    Write-Warning "Kein Z906.Desktop.exe in '$InstallDir' – Ordner wird nicht gelöscht."
    return
}

# Ordner verzögert löschen, da dieses Skript evtl. daraus läuft
Start-Process -FilePath 'cmd.exe' `
    -ArgumentList '/c', ('timeout /t 2 >nul & rmdir /s /q "' + $InstallDir + '"') `
    -WindowStyle Hidden
