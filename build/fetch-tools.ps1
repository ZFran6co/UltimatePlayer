<#
.SYNOPSIS
  Récupère FFmpeg et ffprobe (build GPL figé) et libmpv (moteur de lecture, compilation LGPL), empreintes SHA-256
  vérifiées, dans le dossier tools\ du dépôt.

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

function Invoke-Download([string] $Uri, [string] $OutFile) {
    for ($attempt = 1; $attempt -le 4; $attempt++) {
        try {
            Invoke-WebRequest -Uri $Uri -OutFile $OutFile -UseBasicParsing
            return
        }
        catch {
            if ($attempt -eq 4) { throw }
            Start-Sleep -Seconds ([math]::Pow(2, $attempt))
        }
    }
}

function Install-Ffmpeg {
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
}

# ----- libmpv (moteur de lecture mpv) -----
# Compilation LGPL (libmpv sous LGPL v2.1+, FFmpeg sous LGPL v3 lié statiquement) publiée par
# https://github.com/zhongfly/mpv-winbuild, compilée publiquement par GitHub Actions d'après shinchiro/mpv-winbuild-cmake.
# Cette source ne garde ses fichiers que 30 jours : la compilation est épinglée ici (release, fichier, empreinte). Si elle
# a disparu, la compilation LGPL la plus récente est prise et son nom et son empreinte sont signalés en avertissement,
# pour mettre à jour l'épinglage après examen. Une empreinte épinglée qui ne correspond pas fait toujours échouer.
# mpv v0.42.0-289-gaf46702b0, FFmpeg N-130238-gbd505dec2 (compilation du 18/12/2026, examinée : libmpv-2.dll seule, 98,6 Mo).
$MpvRelease = '2026-12-18-af46702b05'
$MpvAsset = 'mpv-dev-lgpl-x86_64-20261218-git-af46702b05.7z'
$MpvSha256 = '250c39f30a5d6ac61b0a962936dfe34661c867790eb5263b6a0d039b3afdb504'

function Find-LatestLgplMpv {
    $headers = @{ 'User-Agent' = 'UltimatePlayer-build'; 'Accept' = 'application/vnd.github+json' }
    if ($env:GITHUB_TOKEN) { $headers['Authorization'] = "Bearer $env:GITHUB_TOKEN" }
    $releases = Invoke-RestMethod -Uri 'https://api.github.com/repos/zhongfly/mpv-winbuild/releases?per_page=40' -Headers $headers
    foreach ($release in $releases) {
        if ($release.draft -or $release.prerelease) { continue }
        $asset = $release.assets | Where-Object { $_.name -match '^mpv-dev-lgpl-x86_64-\d{8}-git-[0-9a-f]+\.7z$' } | Select-Object -First 1
        if ($asset) { return [pscustomobject]@{ Release = $release.tag_name; Asset = $asset.name; Url = $asset.browser_download_url } }
    }
    throw 'Aucune compilation LGPL x86_64 de libmpv dans les 40 dernières releases de zhongfly/mpv-winbuild.'
}

function Install-Libmpv {
    $dll = Join-Path $Destination 'libmpv-2.dll'
    $stamp = Join-Path $Destination 'libmpv.version'
    if ($MpvSha256 -and (Test-Path $dll) -and (Test-Path $stamp) -and ((Get-Content $stamp -Raw).Trim() -eq "$MpvAsset $MpvSha256")) {
        Write-Host "libmpv ($MpvAsset) déjà présente dans $Destination."
        return
    }

    $work = Join-Path ([System.IO.Path]::GetTempPath()) ("ultimateplayer-libmpv-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work | Out-Null
    try {
        $source = $null
        if ($MpvRelease -and $MpvAsset) {
            $source = [pscustomobject]@{ Release = $MpvRelease; Asset = $MpvAsset; Url = "https://github.com/zhongfly/mpv-winbuild/releases/download/$MpvRelease/$MpvAsset" }
        }

        $archive = Join-Path $work 'libmpv.7z'
        $pinned = $true
        try {
            if (-not $source) { throw 'aucune compilation épinglée' }
            Write-Host "Téléchargement de libmpv ($($source.Asset))…"
            Invoke-Download $source.Url $archive
        }
        catch {
            $pinned = $false
            Write-Host "::warning::libmpv épinglée indisponible ($($_.Exception.Message)) : recherche de la compilation LGPL la plus récente."
            $source = Find-LatestLgplMpv
            Write-Host "Téléchargement de libmpv ($($source.Asset), release $($source.Release))…"
            Invoke-Download $source.Url $archive
        }

        $actual = (Get-FileHash -Path $archive -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($pinned -and $actual -ne $MpvSha256) {
            throw "Empreinte SHA-256 inattendue pour $($source.Url) : $actual (attendue : $MpvSha256). Archive rejetée."
        }
        if (-not $pinned) {
            Write-Host "::warning::libmpv non épinglée : release $($source.Release), fichier $($source.Asset), SHA-256 $actual. Épingler ces valeurs dans build/fetch-tools.ps1 après examen."
        }

        Write-Host 'Empreinte vérifiée, extraction…'
        $extracted = Join-Path $work 'x'
        & 7z x $archive "-o$extracted" -y | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Extraction de libmpv impossible (7z : $LASTEXITCODE)." }
        $found = Get-ChildItem -Path $extracted -Recurse -File -Filter 'libmpv-2.dll' | Select-Object -First 1
        if (-not $found) { throw 'libmpv-2.dll absente de l''archive.' }
        Get-ChildItem -Path $extracted -Recurse -File | ForEach-Object { Write-Host ("  {0,12}  {1}" -f $_.Length, $_.Name) }

        New-Item -ItemType Directory -Path $Destination -Force | Out-Null
        Copy-Item $found.FullName $dll -Force
        @(
            'libmpv-2.dll — moteur de lecture mpv (compilation LGPL).',
            "Source : https://github.com/zhongfly/mpv-winbuild/releases/tag/$($source.Release)",
            "Fichier : $($source.Asset)",
            "SHA-256 de l'archive : $actual"
        ) | Set-Content -Path (Join-Path $Destination 'libmpv-SOURCE.txt') -Encoding utf8
        Set-Content -Path $stamp -Value "$($source.Asset) $actual" -NoNewline
        Write-Host "libmpv installée dans $Destination ($([math]::Round((Get-Item $dll).Length / 1MB, 1)) Mo)."
    }
    finally {
        Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
    }
}

Install-Ffmpeg
Install-Libmpv
