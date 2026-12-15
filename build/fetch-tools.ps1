<#
.SYNOPSIS
  Récupère FFmpeg et ffprobe (build GPL figé, empreinte SHA-256 vérifiée) dans le dossier tools\ du dépôt.

.DESCRIPTION
  Les binaires ne sont jamais commités. Ce script télécharge une version précise, vérifie son empreinte
  avant toute extraction, puis copie ffmpeg.exe, ffprobe.exe et la licence dans tools\.
  Le projet UltimatePlayer.App copie ensuite tools\ffmpeg.exe et tools\ffprobe.exe à côté de l'application.

.EXAMPLE
  pwsh build/fetch-tools.ps1
#>
[CmdletBinding()]
param(
    [string] $Destination = (Join-Path $PSScriptRoot '..\tools')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# Build « essentials » de gyan.dev (GPL v3 : libx264, h264_nvenc, libvpx…), miroir GitHub officiel.
$Version = '7.1.1'
$Url = "https://github.com/GyanD/codexffmpeg/releases/download/$Version/ffmpeg-$Version-essentials_build.zip"
$Sha256 = '04861d3339c5ebe38b56c19a15cf2c0cc97f5de4fa8910e4d47e5e6404e4a2d4'

$Destination = [System.IO.Path]::GetFullPath($Destination)
$versionFile = Join-Path $Destination 'ffmpeg.version'
if ((Test-Path (Join-Path $Destination 'ffmpeg.exe')) -and (Test-Path (Join-Path $Destination 'ffprobe.exe')) -and
    (Test-Path $versionFile) -and ((Get-Content $versionFile -Raw).Trim() -eq "$Version $Sha256")) {
    Write-Host "FFmpeg $Version déjà présent dans $Destination."
    return
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("ultimateplayer-ffmpeg-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $archive = Join-Path $work 'ffmpeg.zip'
    Write-Host "Téléchargement de FFmpeg $Version…"
    for ($attempt = 1; $attempt -le 4; $attempt++) {
        try {
            Invoke-WebRequest -Uri $Url -OutFile $archive -UseBasicParsing
            break
        }
        catch {
            if ($attempt -eq 4) { throw }
            Start-Sleep -Seconds ([math]::Pow(2, $attempt))
        }
    }

    $actual = (Get-FileHash -Path $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $Sha256) {
        throw "Empreinte SHA-256 inattendue pour $Url : $actual (attendue : $Sha256). Archive rejetée."
    }

    Write-Host 'Empreinte vérifiée, extraction…'
    $extracted = Join-Path $work 'x'
    Expand-Archive -Path $archive -DestinationPath $extracted
    $root = Get-ChildItem -Path $extracted -Directory | Select-Object -First 1
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    Copy-Item (Join-Path $root.FullName 'bin\ffmpeg.exe') $Destination -Force
    Copy-Item (Join-Path $root.FullName 'bin\ffprobe.exe') $Destination -Force
    Copy-Item (Join-Path $root.FullName 'LICENSE') (Join-Path $Destination 'FFmpeg-LICENSE.txt') -Force
    Copy-Item (Join-Path $root.FullName 'README.txt') (Join-Path $Destination 'FFmpeg-README.txt') -Force
    Set-Content -Path $versionFile -Value "$Version $Sha256" -NoNewline
    Write-Host "FFmpeg $Version installé dans $Destination."
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
