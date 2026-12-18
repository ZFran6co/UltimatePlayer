<#
.SYNOPSIS
  Test de fumée de l'application publiée (niveau B) : lancement réel sous Windows, captures d'écran, journal.

.DESCRIPTION
  1. Génère des médias de test avec le FFmpeg livré (deux vidéos, une photo) dans un dossier temporaire.
  2. Lance UltimatePlayer avec la première vidéo, comme un double-clic dans l'Explorateur.
  3. Vérifie que le processus tourne, capture l'écran.
  4. Lance une seconde instance avec la photo : elle doit transmettre le fichier et se fermer (instance unique).
  5. Capture l'écran (photo affichée), ferme proprement l'application.
  6. Contrôle le journal : ouverture journalisée, moteur mpv utilisé, première image affichée, aucune erreur.
  Les captures et le journal sont copiés dans OutDir (artefact de la CI).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $AppDir,
    [Parameter(Mandatory)] [string] $OutDir
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

function Save-Screenshot([string] $Path) {
    $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
        $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)

        # Résumé chiffré de la capture (lisible dans le journal de la CI) : une fenêtre restée noire
        # ou un écran uniforme donne très peu de couleurs distinctes.
        $colors = New-Object 'System.Collections.Generic.HashSet[int]'
        $bright = 0
        $samples = 0
        for ($y = 0; $y -lt 60; $y++) {
            for ($x = 0; $x -lt 80; $x++) {
                $c = $bitmap.GetPixel([int](($x + 0.5) * $bitmap.Width / 80), [int](($y + 0.5) * $bitmap.Height / 60))
                [void] $colors.Add((($c.R -shr 4) -shl 8) -bor (($c.G -shr 4) -shl 4) -bor ($c.B -shr 4))
                if ((0.299 * $c.R + 0.587 * $c.G + 0.114 * $c.B) -gt 40) { $bright++ }
                $samples++
            }
        }

        $summary = "Capture $([System.IO.Path]::GetFileName($Path)) : $($bitmap.Width)x$($bitmap.Height), $($colors.Count) couleurs distinctes (échantillon 80x60), $([math]::Round(100 * $bright / $samples)) % de pixels non sombres"
        Write-Host "::notice::$summary"
        return [pscustomobject]@{ Colors = $colors.Count; Summary = $summary }
    }
    finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

$AppDir = (Resolve-Path $AppDir).Path
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
$exe = Join-Path $AppDir 'UltimatePlayer.exe'
$ffmpeg = Join-Path $AppDir 'tools\ffmpeg.exe'
if (-not (Test-Path $exe)) { throw "Application introuvable : $exe" }
if (-not (Test-Path $ffmpeg)) { throw "FFmpeg introuvable dans l'application publiée : $ffmpeg" }

# Médias de test (noms avec espaces et accents, comme dans la vraie vie).
$media = Join-Path ([System.IO.Path]::GetTempPath()) 'UltimatePlayer smoke été'
Remove-Item -Recurse -Force $media -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $media | Out-Null
$clip1 = Join-Path $media '01 - vidéo de test.mp4'
$clip2 = Join-Path $media '02 - vidéo de test.mp4'
$photo = Join-Path $media '03 - photo.png'
& $ffmpeg -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=1280x720:rate=30' -f lavfi -i 'sine=frequency=440:sample_rate=48000' -t 20 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest $clip1
& $ffmpeg -hide_banner -loglevel error -y -f lavfi -i 'testsrc=size=1280x720:rate=30' -f lavfi -i 'sine=frequency=660:sample_rate=48000' -t 10 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest $clip2
& $ffmpeg -hide_banner -loglevel error -y -f lavfi -i 'smptehdbars=size=1920x1080' -frames:v 1 $photo
if (-not (Test-Path $clip1) -or -not (Test-Path $photo)) { throw 'Génération des médias de test impossible.' }

$logDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'UltimatePlayer\logs'
Remove-Item -Recurse -Force $logDir -ErrorAction SilentlyContinue
$env:ULTIMATEPLAYER_PERF_LOG = '1'

$failures = New-Object System.Collections.Generic.List[string]
$main = Start-Process -FilePath $exe -ArgumentList "`"$clip1`"" -PassThru
Start-Sleep -Seconds 10
if ($main.HasExited) {
    $failures.Add("L'application s'est arrêtée (code $($main.ExitCode)).")
}
else {
    $videoShot = Save-Screenshot (Join-Path $OutDir '01-video.png')
    if ($videoShot.Colors -lt 12) { $failures.Add("Capture vidéo presque uniforme ($($videoShot.Summary)) : l'image n'est probablement pas affichée.") }

    $second = Start-Process -FilePath $exe -ArgumentList "`"$photo`"" -PassThru
    if (-not $second.WaitForExit(15000)) {
        $failures.Add("La seconde instance ne s'est pas fermée : l'instance unique ne fonctionne pas.")
        Stop-Process -Id $second.Id -Force -ErrorAction SilentlyContinue
    }

    Start-Sleep -Seconds 4
    $photoShot = Save-Screenshot (Join-Path $OutDir '02-photo.png')
    if ($photoShot.Colors -lt 12) { $failures.Add("Capture photo presque uniforme ($($photoShot.Summary)) : la photo n'est probablement pas affichée.") }
    if ($main.HasExited) {
        $failures.Add("L'application s'est arrêtée après l'ouverture de la photo (code $($main.ExitCode)).")
    }
    else {
        [void] $main.CloseMainWindow()
        if (-not $main.WaitForExit(15000)) {
            $failures.Add("L'application ne s'est pas fermée dans les 15 s.")
            Stop-Process -Id $main.Id -Force -ErrorAction SilentlyContinue
        }
    }
}

if (Test-Path $logDir) {
    Copy-Item -Path (Join-Path $logDir '*') -Destination $OutDir -Force
    $log = Get-Content -Path (Join-Path $logDir 'UltimatePlayer.log') -Raw -Encoding UTF8
    Write-Host '----- Journal -----'
    Write-Host $log
    # Le moteur livré est mpv (libmpv-2.dll) : le moteur de secours LibVLC ne doit pas avoir pris le relais.
    foreach ($expected in @('Ouverture : ', 'Moteur de lecture : mpv.', 'Perf ouverture → première image')) {
        if ($log -notmatch [regex]::Escape($expected)) { $failures.Add("Journal : « $expected » absent.") }
    }
    if ($log -cmatch '\bERROR\b') { $failures.Add('Journal : au moins une erreur a été enregistrée.') }
}
else {
    $failures.Add("Aucun journal écrit dans $logDir.")
}

Remove-Item -Recurse -Force $media -ErrorAction SilentlyContinue
if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "::error::$_" }
    throw "Test de fumée en échec ($($failures.Count) problème(s))."
}

Write-Host 'Test de fumée réussi.'
