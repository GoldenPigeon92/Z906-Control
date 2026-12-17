param(
    [string]$PiHost = "kevinknickfisch@192.168.0.75",
    [string]$RemoteUiDir = "/home/kevinknickfisch/z906-control/ui",
    [string]$RemoteBackendDir = "/home/kevinknickfisch/z906-control",
    [string]$Configuration = "Release",
    [switch]$IncludeBackend,
    [switch]$RestartBackend,
    [switch]$UseWindowsSsh
)

$ErrorActionPreference = "Stop"

function Get-WslPath {
    param([string]$Path)
    $unixPath = $Path -replace '\\', '/'
    (& wsl.exe wslpath -u $unixPath).Trim()
}

function Invoke-Scp {
    param([string]$LocalPath, [string]$RemotePath)
    if ($UseWindowsSsh) {
        & scp -o BatchMode=yes -o ConnectTimeout=10 $LocalPath "$($PiHost):$RemotePath"
    } else {
        $wslLocal = Get-WslPath $LocalPath
        & wsl.exe scp -o BatchMode=yes -o ConnectTimeout=10 $wslLocal "$($PiHost):$RemotePath"
    }
}

function Invoke-Ssh {
    param([string]$Command)
    if ($UseWindowsSsh) {
        & ssh -o BatchMode=yes -o ConnectTimeout=10 $PiHost $Command
    } else {
        & wsl.exe ssh -o BatchMode=yes -o ConnectTimeout=10 $PiHost $Command
    }
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$project = Join-Path $repoRoot "desktop/Z906.Web/Z906.Web.csproj"
$publishDir = Join-Path $repoRoot "desktop/Z906.Web/bin/$Configuration/net10.0-browser/publish"
$wwwroot = Join-Path $publishDir "wwwroot"

Write-Host "Publishing Z906.Web ($Configuration) ..."
& dotnet publish $project -c $Configuration -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
if (-not (Test-Path $wwwroot)) { throw "Publish output missing: $wwwroot" }

Write-Host "Uploading to $PiHost ..."
$archives = @()
try {
    if ($IncludeBackend) {
        $backendArchive = Join-Path $env:TEMP ("z906-backend-" + [guid]::NewGuid().ToString("N") + ".tar.gz")
        $archives += $backendArchive
        & tar -czf $backendArchive -C $repoRoot server z906 requirements.txt VERSION
        if ($LASTEXITCODE -ne 0) { throw "backend tar failed with exit code $LASTEXITCODE" }

        Invoke-Scp $backendArchive "/tmp/z906-backend.tar.gz"
        if ($LASTEXITCODE -ne 0) { throw "backend scp failed with exit code $LASTEXITCODE" }
    }

    $archive = Join-Path $env:TEMP ("z906-ui-" + [guid]::NewGuid().ToString("N") + ".tar.gz")
    $archives += $archive
    & tar -czf $archive -C $wwwroot .
    if ($LASTEXITCODE -ne 0) { throw "ui tar failed with exit code $LASTEXITCODE" }

    Invoke-Scp $archive "/tmp/z906-ui.tar.gz"
    if ($LASTEXITCODE -ne 0) { throw "ui scp failed with exit code $LASTEXITCODE" }

    $remote = if ($IncludeBackend) {
        'set -e; tar -xzf /tmp/z906-backend.tar.gz -C ''{0}''; rm -f /tmp/z906-backend.tar.gz; ' -f $RemoteBackendDir
    } else {
        'set -e; '
    }
    $remote += 'mkdir -p ''{0}.next''; rm -rf ''{0}.next''/*; tar -xzf /tmp/z906-ui.tar.gz -C ''{0}.next''; rm -rf ''{0}.old''; if [ -d ''{0}'' ]; then mv ''{0}'' ''{0}.old''; fi; mv ''{0}.next'' ''{0}''; rm -rf ''{0}.old'' /tmp/z906-ui.tar.gz' -f $RemoteUiDir
    if ($IncludeBackend -or $RestartBackend) {
        $remote += "; sudo -n systemctl restart z906-backend"
    }
    Invoke-Ssh $remote
    if ($LASTEXITCODE -ne 0) { throw "remote update failed with exit code $LASTEXITCODE" }
}
finally {
    foreach ($item in $archives) {
        Remove-Item $item -Force -ErrorAction SilentlyContinue
    }
}

$piAddress = ($PiHost -split "@")[-1]
Write-Host "Done: http://$($piAddress):8086/ui/"
