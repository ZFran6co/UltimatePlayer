<#
.SYNOPSIS
  Test d'interface de l'application publiée (niveau B) : vrais clics, UI Automation et journal, sous Windows.

.DESCRIPTION
  À lancer avec Windows PowerShell 5.1 (powershell.exe), qui fournit UI Automation.
  Scénarios (version 0.2) :
    1. Panneau Cut : fermé à l'ouverture, ouvert depuis les paramètres, fermé par la croix, rouvert ; la vidéo continue.
    2. Clic droit : tout le HUD disparaît, la vidéo continue ; un tremblement ne le fait pas revenir, un vrai mouvement oui.
    3. Flèches latérales : suivant, précédent ; elles disparaissent avec le HUD.
    4. Glissement : à droite → suivant, à gauche → précédent ; un simple clic ne change pas de clip ; un maintien → 2x puis 1x.
    5. Vitesses au clavier (2, 0, 1, 3, 0) : appliquées sans relancer le lecteur (journal du moteur), aucune erreur.
    6. Zoom : clic droit maintenu + molette, centré sur le curseur, 100 % minimum, déplacement (bouton central, glisser),
       touche Z, retour à 100 % au fichier suivant ; le clic droit simple masque toujours le HUD.
    7. Décodage réel d'un échantillon de chaque conteneur vidéo déclaré (première image affichée par LibVLC).
    8. Bouton « Définir Ultimate Player comme lecteur par défaut » : associations écrites dans HKCU, message affiché.
  Les captures et le journal sont copiés dans OutDir (artefact de la CI).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string] $AppDir,
    [Parameter(Mandatory = $true)] [string] $OutDir
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class UiTestInput
{
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    public const uint LeftDown = 0x02, LeftUp = 0x04, RightDown = 0x08, RightUp = 0x10, MiddleDown = 0x20, MiddleUp = 0x40;
    public static void Wheel(int delta) { mouse_event(0x0800, 0, 0, unchecked((uint)delta), UIntPtr.Zero); }
}
"@

$AppDir = (Resolve-Path $AppDir).Path
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
$exe = Join-Path $AppDir 'UltimatePlayer.exe'
$ffmpeg = Join-Path $AppDir 'tools\ffmpeg.exe'
$failures = New-Object System.Collections.Generic.List[string]
$passed = New-Object System.Collections.Generic.List[string]

function Pass([string] $text) { $passed.Add($text); Write-Host "OK   $text" }
function Fail([string] $text) { $failures.Add($text); Write-Host "ÉCHEC $text" }
function Check([bool] $condition, [string] $text) { if ($condition) { Pass $text } else { Fail $text } }

# ----- Médias -----
$root = Join-Path ([System.IO.Path]::GetTempPath()) 'UltimatePlayer ui été'
Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue
$clips = Join-Path $root 'clips'
$formats = Join-Path $root 'formats'
New-Item -ItemType Directory -Path $clips, $formats | Out-Null

function New-Media([string] $path, [string[]] $codecArgs, [int] $seconds = 4, [string] $size = '640x360', [int] $rate = 30) {
    $arguments = @('-hide_banner', '-loglevel', 'error', '-y',
        '-f', 'lavfi', '-i', "testsrc2=size=$($size):rate=$rate",
        '-f', 'lavfi', '-i', 'sine=frequency=440:sample_rate=48000',
        '-t', "$seconds") + $codecArgs + @('-shortest', $path)
    & $ffmpeg @arguments 2>&1 | Out-Null
    return (Test-Path $path) -and ((Get-Item $path).Length -gt 0)
}

foreach ($n in 1..3) {
    $seconds = 10
    if ($n -eq 2) { $seconds = 90 }
    if (-not (New-Media (Join-Path $clips ("0$n - clip.mp4")) @('-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac') $seconds '1280x720')) {
        throw "Génération du clip $n impossible."
    }
}

# Un échantillon par conteneur vidéo déclaré (MediaFormats.VideoExtensions).
$h264 = @('-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac')
$samples = [ordered]@{
    '.mp4'  = @(, ($h264 + @('-f', 'mp4')))
    '.m4v'  = @(, ($h264 + @('-f', 'mp4')))
    '.mkv'  = @(, ($h264 + @('-f', 'matroska')))
    '.mov'  = @(, ($h264 + @('-f', 'mov')))
    '.avi'  = @(, @('-c:v', 'mpeg4', '-q:v', '4', '-c:a', 'libmp3lame', '-f', 'avi'))
    '.wmv'  = @(, @('-c:v', 'wmv2', '-b:v', '2M', '-c:a', 'wmav2', '-f', 'asf'))
    '.asf'  = @(, @('-c:v', 'wmv2', '-b:v', '2M', '-c:a', 'wmav2', '-f', 'asf'))
    '.webm' = @(, @('-c:v', 'libvpx-vp9', '-b:v', '1M', '-deadline', 'realtime', '-c:a', 'libopus', '-f', 'webm'))
    '.flv'  = @(, ($h264 + @('-f', 'flv')))
    '.mpg'  = @(, @('-c:v', 'mpeg1video', '-b:v', '2M', '-c:a', 'mp2', '-f', 'mpeg'))
    '.mpeg' = @(, @('-c:v', 'mpeg2video', '-b:v', '2M', '-c:a', 'mp2', '-f', 'mpeg'))
    '.vob'  = @(, @('-c:v', 'mpeg2video', '-b:v', '4M', '-c:a', 'mp2', '-f', 'vob'))
    '.ts'   = @(, ($h264 + @('-f', 'mpegts')))
    '.mts'  = @(, ($h264 + @('-f', 'mpegts')))
    '.m2ts' = @(, ($h264 + @('-mpegts_m2ts_mode', '1', '-f', 'mpegts')))
    '.3gp'  = @(, @('-c:v', 'libx264', '-profile:v', 'baseline', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-ar', '48000', '-f', '3gp'))
    '.ogv'  = @(@('-c:v', 'libtheora', '-q:v', '6', '-c:a', 'libvorbis', '-f', 'ogg'), @('-c:v', 'libvpx', '-b:v', '1M', '-c:a', 'libvorbis', '-f', 'ogg'))
}
$formatFiles = [ordered]@{}
foreach ($extension in $samples.Keys) {
    $path = Join-Path $formats ("échantillon$extension")
    $made = $false
    foreach ($variant in $samples[$extension]) {
        if (New-Media $path $variant) { $made = $true; break }
    }
    if ($made) { $formatFiles[$extension] = $path } else { Fail "Génération de l'échantillon $extension impossible avec ce FFmpeg." }
}

# ----- Journal -----
$logDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'UltimatePlayer\logs'
$logFile = Join-Path $logDir 'UltimatePlayer.log'
Remove-Item -Recurse -Force $logDir -ErrorAction SilentlyContinue
$env:ULTIMATEPLAYER_PERF_LOG = '1'
$env:ULTIMATEPLAYER_VLC_LOG = '1' # avertissements et erreurs de LibVLC dans le journal (diagnostic)

function Read-LogFrom([long] $offset) {
    if (-not (Test-Path $logFile)) { return '' }
    $stream = [System.IO.File]::Open($logFile, 'Open', 'Read', 'ReadWrite')
    try {
        if ($offset -gt $stream.Length) { $offset = 0 }
        [void] $stream.Seek($offset, 'Begin')
        $reader = New-Object System.IO.StreamReader($stream, [System.Text.Encoding]::UTF8)
        return $reader.ReadToEnd()
    }
    finally { $stream.Dispose() }
}

function Get-LogMark { if (Test-Path $logFile) { return (Get-Item $logFile).Length } else { return 0 } }

function Wait-Log([long] $mark, [string] $pattern, [double] $seconds = 10) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        if ((Read-LogFrom $mark) -match $pattern) { return $true }
        Start-Sleep -Milliseconds 200
    }
    return $false
}

# ----- UI Automation -----
$ae = [System.Windows.Automation.AutomationElement]
function Get-AppWindows([int] $processId) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($ae::ProcessIdProperty, $processId)
    return $ae::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $condition)
}

function Find-Element([string] $automationId) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($ae::AutomationIdProperty, $automationId)
    foreach ($window in (Get-AppWindows $script:app.Id)) {
        $element = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element) { return $element }
    }
    return $null
}

function Test-Shown([string] $automationId) {
    $element = Find-Element $automationId
    return ($null -ne $element) -and (-not $element.Current.IsOffscreen)
}

function Invoke-Element([string] $automationId) {
    $element = Find-Element $automationId
    if ($null -eq $element) { throw "Élément introuvable : $automationId" }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Get-MainWindow {
    foreach ($window in (Get-AppWindows $script:app.Id)) {
        if ($window.Current.Name -notlike '*contrôles*') { return $window }
    }
    return $null
}

# ----- Souris et écran -----
function Move-Mouse([int] $x, [int] $y) { [void] [UiTestInput]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 30 }
function Wake-Hud { Move-Mouse ($script:cx + 60) ($script:cy + 40); Move-Mouse ($script:cx + 20) ($script:cy + 10); Start-Sleep -Milliseconds 400 }
function Click-Left([int] $x, [int] $y) {
    Move-Mouse $x $y
    [UiTestInput]::mouse_event([UiTestInput]::LeftDown, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60
    [UiTestInput]::mouse_event([UiTestInput]::LeftUp, 0, 0, 0, [UIntPtr]::Zero)
}
function Click-Right([int] $x, [int] $y) {
    Move-Mouse $x $y
    [UiTestInput]::mouse_event([UiTestInput]::RightDown, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60
    [UiTestInput]::mouse_event([UiTestInput]::RightUp, 0, 0, 0, [UIntPtr]::Zero)
}
function Drag([int] $dx) {
    Move-Mouse $script:cx $script:cy
    [UiTestInput]::mouse_event([UiTestInput]::LeftDown, 0, 0, 0, [UIntPtr]::Zero)
    for ($i = 1; $i -le 10; $i++) { Move-Mouse ($script:cx + [int]($dx * $i / 10)) ($script:cy + $i) }
    [UiTestInput]::mouse_event([UiTestInput]::LeftUp, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 200
}

function Get-RegionHash {
    # Large zone centrale (sans les barres du haut et du bas ni les flèches) : même zoomée, l'image animée y change.
    $width = 720; $height = 240
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen(($script:cx - 360), ($script:cy - 120), 0, 0, $bitmap.Size)
        $sum = 0
        for ($y = 0; $y -lt $height; $y += 6) { for ($x = 0; $x -lt $width; $x += 6) { $c = $bitmap.GetPixel($x, $y); $sum = ($sum * 31 + $c.R + 3 * $c.G + 7 * $c.B) % 2147483647 } }
        return $sum
    }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
}
function Get-ElapsedText {
    $element = Find-Element 'ElapsedTime'
    if ($null -eq $element) { return $null }
    return $element.Current.Name
}
function Test-Playing {
    # Lecture qui continue : l'image change ET le temps écoulé avance (lu dans la barre de lecture, même masquée),
    # sur 3 s au plus. Aucun mouvement de souris ici : l'état du HUD n'est pas modifié.
    $startTime = Get-ElapsedText
    $previous = Get-RegionHash
    $imageChanged = $false
    for ($i = 0; $i -lt 4 -and -not $imageChanged; $i++) {
        Start-Sleep -Milliseconds 700
        $current = Get-RegionHash
        if ($current -ne $previous) { $imageChanged = $true }
        $previous = $current
    }
    Start-Sleep -Milliseconds 300
    $endTime = Get-ElapsedText
    # HUD masqué : la barre de lecture n'est plus exposée à UI Automation (texte vide) ; seule l'image fait foi.
    $timeReadable = (-not [string]::IsNullOrWhiteSpace($startTime)) -and (-not [string]::IsNullOrWhiteSpace($endTime))
    $timeAdvanced = (-not $timeReadable) -or ($startTime -ne $endTime)
    if (-not ($imageChanged -and $timeAdvanced)) { Write-Host "     (image modifiée : $imageChanged ; temps : « $startTime » → « $endTime »)" }
    return $imageChanged -and $timeAdvanced
}

function Save-Shot([string] $name) {
    $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try { $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size); $bitmap.Save((Join-Path $OutDir $name), [System.Drawing.Imaging.ImageFormat]::Png) }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
}

function Get-LastCrop([long] $mark) {
    $found = [regex]::Matches((Read-LogFrom $mark), 'recadrage (\d+)x(\d+)\+(\d+)\+(\d+)')
    if ($found.Count -eq 0) { return $null }
    $m = $found[$found.Count - 1]
    return [pscustomobject]@{ W = [int]$m.Groups[1].Value; H = [int]$m.Groups[2].Value; X = [int]$m.Groups[3].Value; Y = [int]$m.Groups[4].Value }
}
function Zoom-At([int] $x, [int] $y, [int] $notches) {
    Move-Mouse $x $y
    [UiTestInput]::mouse_event([UiTestInput]::RightDown, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80
    for ($i = 0; $i -lt [math]::Abs($notches); $i++) {
        if ($notches -gt 0) { [UiTestInput]::Wheel(120) } else { [UiTestInput]::Wheel(-120) }
        Start-Sleep -Milliseconds 60
    }
    Start-Sleep -Milliseconds 300 # animation (120 ms) et application par le moteur
}
function Release-Right { [UiTestInput]::mouse_event([UiTestInput]::RightUp, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 200 }

function Send-Key([string] $keys) {
    $main = Get-MainWindow
    if ($null -ne $main) { [void] [UiTestInput]::SetForegroundWindow([IntPtr] $main.Current.NativeWindowHandle) }
    Start-Sleep -Milliseconds 150
    [System.Windows.Forms.SendKeys]::SendWait($keys)
}

# ===== Lancement =====
$start = Join-Path $clips '02 - clip.mp4'
$script:app = Start-Process -FilePath $exe -ArgumentList "`"$start`"" -PassThru
try {
    if (-not (Wait-Log 0 'première image : \d+ ms \(Explorateur : 02 - clip\.mp4\)' 30)) { throw 'La première vidéo ne s''est pas affichée.' }
    Start-Sleep -Seconds 4 # vérification de FFmpeg (3 s) et analyse du dossier

    $main = Get-MainWindow
    if ($null -eq $main) { throw 'Fenêtre principale introuvable par UI Automation.' }
    $rect = $main.Current.BoundingRectangle
    $script:cx = [int]($rect.X + $rect.Width / 2)
    $script:cy = [int]($rect.Y + $rect.Height / 2)
    Write-Host "Fenêtre : $($main.Current.Name) ($([int]$rect.Width)x$([int]$rect.Height))"

    # ----- 1. Panneau Cut -----
    Wake-Hud
    # Le panneau (un Border) n'a pas d'équivalent UI Automation : sa croix sert de témoin.
    Check (-not (Test-Shown 'CutCloseButton')) 'Cut : panneau fermé à l''ouverture de la vidéo'
    Invoke-Element 'QuickMenuButton'; Start-Sleep -Milliseconds 400
    $cutItem = Find-Element 'OpenCutMenuItem'
    Check (($null -ne $cutItem) -and $cutItem.Current.IsEnabled) 'Cut : option « Découper (Cut) » disponible dans les paramètres'
    Invoke-Element 'OpenCutMenuItem'; Start-Sleep -Milliseconds 500
    Check (Test-Shown 'CutCloseButton') 'Cut : panneau ouvert depuis les paramètres'
    Save-Shot '10-cut-ouvert.png'
    Invoke-Element 'CutCloseButton'; Start-Sleep -Milliseconds 600
    Check (-not (Test-Shown 'CutCloseButton')) 'Cut : la croix ferme le panneau'
    Check (Test-Playing) 'Cut : la vidéo continue après la fermeture'
    Wake-Hud
    Invoke-Element 'QuickMenuButton'; Start-Sleep -Milliseconds 400
    Invoke-Element 'OpenCutMenuItem'; Start-Sleep -Milliseconds 500
    Check (Test-Shown 'CutCloseButton') 'Cut : panneau rouvert'
    Invoke-Element 'CutCloseButton'; Start-Sleep -Milliseconds 600
    Check (-not (Test-Shown 'CutCloseButton')) 'Cut : refermé'

    # ----- 2. Clic droit -----
    Wake-Hud
    Check (Test-Shown 'NextArrow') 'HUD : contrôles et flèches affichés au mouvement de la souris'
    Click-Right ($script:cx - 100) $script:cy; Start-Sleep -Milliseconds 600
    Check ((-not (Test-Shown 'NextArrow')) -and (-not (Test-Shown 'QuickMenuButton'))) 'Clic droit : tout le HUD disparaît'
    Save-Shot '11-clic-droit.png'
    Check (Test-Playing) 'Clic droit : la lecture continue'
    Move-Mouse ($script:cx - 98) ($script:cy + 1); Start-Sleep -Milliseconds 400
    Check (-not (Test-Shown 'QuickMenuButton')) 'Clic droit : un tremblement de souris ne fait pas revenir le HUD'
    Move-Mouse ($script:cx - 40) ($script:cy + 30); Start-Sleep -Milliseconds 400
    Check (Test-Shown 'QuickMenuButton') 'Clic droit : un vrai mouvement fait revenir le HUD'

    # ----- 3. Flèches latérales -----
    Wake-Hud; $mark = Get-LogMark
    Invoke-Element 'NextArrow'
    Check (Wait-Log $mark 'Ouverture : .*03 - clip\.mp4' 10) 'Flèche droite : clip suivant'
    Wake-Hud; $mark = Get-LogMark
    Invoke-Element 'PreviousArrow'
    Check (Wait-Log $mark 'Ouverture : .*02 - clip\.mp4' 10) 'Flèche gauche : clip précédent'
    Move-Mouse $script:cx $script:cy; Start-Sleep -Seconds 5
    Check (-not (Test-Shown 'NextArrow')) 'Flèches : elles disparaissent avec le HUD'

    # ----- 4. Glissement -----
    Start-Sleep -Seconds 1
    $mark = Get-LogMark; Drag 260
    Check (Wait-Log $mark 'Ouverture : .*03 - clip\.mp4' 10) 'Glissement vers la droite : clip suivant'
    Start-Sleep -Seconds 2
    $mark = Get-LogMark; Drag (-260)
    Check (Wait-Log $mark 'Ouverture : .*02 - clip\.mp4' 10) 'Glissement vers la gauche : clip précédent'
    Start-Sleep -Seconds 2
    $mark = Get-LogMark
    Click-Left $script:cx $script:cy; Start-Sleep -Milliseconds 1500
    Check (-not ((Read-LogFrom $mark) -match 'Ouverture : ')) 'Simple clic : pas de changement de clip'
    Click-Left $script:cx $script:cy; Start-Sleep -Milliseconds 500 # reprise de la lecture
    $mark = Get-LogMark
    Move-Mouse $script:cx $script:cy
    [UiTestInput]::mouse_event([UiTestInput]::LeftDown, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 1200
    $boost = Wait-Log $mark 'vitesse 2x appliquée' 2
    [UiTestInput]::mouse_event([UiTestInput]::LeftUp, 0, 0, 0, [UIntPtr]::Zero)
    $back = Wait-Log $mark 'vitesse 1x appliquée' 3
    Check ($boost -and $back) 'Maintien sans déplacement : 2x, puis retour à 1x au relâchement'
    Check (-not ((Read-LogFrom $mark) -match 'Ouverture : ')) 'Maintien : pas de changement de clip'

    # ----- 5. Vitesses au clavier -----
    $speedStart = Get-LogMark
    $mark = $speedStart
    foreach ($step in @(@('2', '2x'), @('0', '1x'), @('1', '1[,.]5x'), @('3', '3x'), @('0', '1x'))) {
        Send-Key $step[0]
        Check (Wait-Log $mark "vitesse $($step[1]) appliquée avec recalage" 3) "Vitesse : touche $($step[0]) → $($step[1] -replace '\[,\.\]', ',') appliquée et recalée"
        $mark = Get-LogMark
        Start-Sleep -Milliseconds 700
    }
    Check (-not ((Read-LogFrom $speedStart) -match 'Ouverture : ')) 'Vitesse : aucun rechargement du clip (vitesse changée dynamiquement)'
    Check (Test-Playing) 'Vitesse : la lecture continue'

    # ----- 6. Zoom (clic droit maintenu + molette) -----
    Start-Sleep -Seconds 1
    Wake-Hud
    $mark = Get-LogMark
    Zoom-At ($script:cx - 250) $script:cy 2
    $crop = Get-LastCrop $mark
    $indicator = Find-Element 'ZoomIndicator'
    Check ($null -ne $crop) 'Zoom : clic droit maintenu + molette vers le haut agrandit l''image (recadrage appliqué par LibVLC)'
    Check (($null -ne $indicator) -and ($indicator.Current.Name -eq 'Zoom 150 %')) "Zoom : indicateur « Zoom 150 % » ($(if ($indicator) { $indicator.Current.Name }))"
    if ($null -ne $crop) {
        Write-Host "::notice::Zoom 150 % à gauche du centre : recadrage $($crop.W)x$($crop.H)+$($crop.X)+$($crop.Y)"
        $centered = [int](($crop.W * 1.5 - $crop.W) / 2)
        Check ($crop.X -lt $centered - 20) "Zoom : centré sur le curseur et non sur le centre (X = $($crop.X), centre = $centered)"
    }
    Check (Test-Shown 'QuickMenuButton') 'Zoom : le HUD n''est pas masqué pendant le geste'
    Save-Shot '13-zoom-150.png'
    Release-Right
    Check (Test-Shown 'QuickMenuButton') 'Zoom : relâcher le clic droit après la molette ne masque pas le HUD'
    Check (Test-Playing) 'Zoom : la lecture continue'
    Check (-not ((Read-LogFrom $mark) -match 'Ouverture : ')) 'Zoom : aucun changement de fichier'

    # Retour progressif à 100 %, puis impossible de descendre plus bas.
    $mark = Get-LogMark
    Zoom-At ($script:cx - 250) $script:cy (-2)
    Check (Wait-Log $mark 'recadrage supprimé \(zoom 100 %\)' 3) 'Zoom : molette vers le bas → retour à 100 % (image entière)'
    $mark = Get-LogMark
    [UiTestInput]::Wheel(-120); Start-Sleep -Milliseconds 400
    $indicator = Find-Element 'ZoomIndicator'
    Check ((-not ((Read-LogFrom $mark) -match 'recadrage')) -and ($null -ne $indicator) -and ($indicator.Current.Name -eq 'Zoom 100 %')) 'Zoom : impossible de descendre sous 100 %'
    Release-Right

    # Déplacement dans l'image zoomée : bouton central, puis glisser au clic gauche (sans changer de fichier).
    Zoom-At $script:cx $script:cy 4
    Release-Right
    $mark = Get-LogMark
    $before = Get-LastCrop 0
    Move-Mouse $script:cx $script:cy
    [UiTestInput]::mouse_event([UiTestInput]::MiddleDown, 0, 0, 0, [UIntPtr]::Zero)
    for ($i = 1; $i -le 8; $i++) { Move-Mouse ($script:cx + 15 * $i) ($script:cy + 8 * $i) }
    [UiTestInput]::mouse_event([UiTestInput]::MiddleUp, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 300
    $after = Get-LastCrop $mark
    Check (($null -ne $before) -and ($null -ne $after) -and ($after.X -lt $before.X) -and ($after.Y -lt $before.Y)) "Zoom : bouton central → l'image suit la souris ($($before.X),$($before.Y) → $($after.X),$($after.Y))"
    $mark = Get-LogMark
    Drag 600
    Start-Sleep -Milliseconds 300
    $edge = Get-LastCrop $mark
    Check (-not ((Read-LogFrom $mark) -match 'Ouverture : ')) 'Zoom : glisser au clic gauche déplace l''image sans changer de clip'
    Check (($null -ne $edge) -and ($edge.X -eq 0)) "Zoom : le déplacement s'arrête au bord de l'image (X = $(if ($edge) { $edge.X }))"
    $mark = Get-LogMark
    Send-Key 'z'
    Check (Wait-Log $mark 'recadrage supprimé \(zoom 100 %\)' 3) 'Zoom : la touche Z revient à 100 %'

    # Changement de fichier : retour à 100 %.
    Zoom-At $script:cx $script:cy 2
    Release-Right
    Wake-Hud; $mark = Get-LogMark
    Invoke-Element 'NextArrow'
    Check (Wait-Log $mark 'recadrage annulé \(nouveau fichier' 10) 'Zoom : le clip suivant s''ouvre à 100 %'
    Start-Sleep -Seconds 1
    Wake-Hud; $mark = Get-LogMark
    Invoke-Element 'PreviousArrow'
    [void] (Wait-Log $mark 'Ouverture : .*02 - clip\.mp4' 10)
    Start-Sleep -Seconds 1

    # ----- 7. Décodage réel des conteneurs vidéo -----
    foreach ($extension in $formatFiles.Keys) {
        $file = $formatFiles[$extension]
        $mark = Get-LogMark
        $second = Start-Process -FilePath $exe -ArgumentList "`"$file`"" -PassThru
        if (-not $second.WaitForExit(15000)) {
            Fail "Décodage $($extension) : l'instance principale n'a pas répondu à la seconde instance (fenêtre supplémentaire ouverte)"
            Stop-Process -Id $second.Id -Force -ErrorAction SilentlyContinue
        }
        $name = [regex]::Escape([System.IO.Path]::GetFileName($file))
        $shown = Wait-Log $mark "première image : \d+ ms \(autre instance : $name\)" 15
        Check $shown "Décodage $extension : première image affichée"
        if ($script:app.HasExited) { Fail "L'application s'est arrêtée après l'ouverture de l'échantillon $extension (code $($script:app.ExitCode))."; break }
        Start-Sleep -Milliseconds 500
    }
    if (-not $script:app.HasExited) { Pass 'Décodage : l''application tourne toujours après tous les formats' }


    # ----- 8. Lecteur par défaut (en dernier : seule étape qui appelle WIC et le registre) -----
    if ($script:app.HasExited) { throw 'Application arrêtée : étape « lecteur par défaut » non exécutée.' }
    Wake-Hud
    Invoke-Element 'QuickMenuButton'; Start-Sleep -Milliseconds 400
    Invoke-Element 'OpenSettingsMenuItem'; Start-Sleep -Milliseconds 800
    Check (Test-Shown 'SetDefaultPlayerButton') 'Réglages : bouton « Définir Ultimate Player comme lecteur par défaut » visible'
    $settingsBefore = @(Get-Process -Name 'SystemSettings' -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    Invoke-Element 'SetDefaultPlayerButton'; Start-Sleep -Seconds 3
    $registered = (Get-ItemProperty -Path 'HKCU:\Software\RegisteredApplications' -ErrorAction SilentlyContinue).UltimatePlayer
    $mkv = Get-ItemProperty -Path 'HKCU:\Software\Classes\.mkv\OpenWithProgids' -ErrorAction SilentlyContinue
    $command = (Get-ItemProperty -Path 'HKCU:\Software\Classes\UltimatePlayer.Video\shell\open\command' -ErrorAction SilentlyContinue).'(default)'
    Check ($registered -eq 'Software\UltimatePlayer\Capabilities') 'Associations : application enregistrée (RegisteredApplications)'
    Check (($null -ne $mkv) -and ($mkv.PSObject.Properties.Name -contains 'UltimatePlayer.Video')) 'Associations : .mkv proposé avec Ultimate Player'
    Check ($command -eq "`"$exe`" `"%1`"") "Associations : commande d'ouverture correcte ($command)"
    $message = Find-Element 'DefaultAppMessage'
    $summary = Find-Element 'DefaultAppSummary'
    if ($null -ne $message) { Write-Host "::notice::Message affiché : $($message.Current.Name)" }
    if ($null -ne $summary) { Write-Host "::notice::État lu dans Windows : $($summary.Current.Name)" }
    Check (($null -ne $message) -and ($message.Current.Name -like 'Associations préparées*')) 'Associations : message clair après le clic'
    Check (($null -ne $summary) -and ($summary.Current.Name -notlike '*tous ses types*')) 'Associations : pas de fausse réussite (Windows n''a rien confirmé sur le runner)'
    Save-Shot '12-lecteur-par-defaut.png'
    Get-Process -Name 'SystemSettings' -ErrorAction SilentlyContinue | Where-Object { $settingsBefore -notcontains $_.Id } | Stop-Process -Force -ErrorAction SilentlyContinue
    Send-Key '{ESC}'; Start-Sleep -Milliseconds 400

}
catch {
    Fail "Scénario interrompu : $($_.Exception.Message)"
}
finally {
    if (-not $script:app.HasExited) {
        [void] $script:app.CloseMainWindow()
        if (-not $script:app.WaitForExit(15000)) { Fail 'Fermeture : l''application ne s''est pas fermée dans les 15 s.'; Stop-Process -Id $script:app.Id -Force -ErrorAction SilentlyContinue }
    }
    else {
        Fail "L'application s'est arrêtée pendant le test (code $($script:app.ExitCode))."
    }
}

$log = Read-LogFrom 0
Set-Content -Path (Join-Path $OutDir 'ui-test.log') -Value $log -Encoding UTF8
if ($log -cmatch '\bERROR\b') { Fail 'Journal : au moins une erreur enregistrée.' }
Remove-Item -Recurse -Force $root -ErrorAction SilentlyContinue

if ($failures.Count -gt 0) {
    Write-Host '----- Fin du journal de l''application -----'
    ($log -split "`r?`n" | Select-Object -Last 150) | ForEach-Object { Write-Host $_ }
    Write-Host '----- Rapports d''erreur de Windows (Application Error) -----'
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Application Error'; StartTime = (Get-Date).AddMinutes(-30) } -ErrorAction SilentlyContinue |
        Select-Object -First 5 | ForEach-Object { Write-Host $_.Message }
}
Get-Process -Name 'UltimatePlayer' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Write-Host "::notice::Test d'interface : $($passed.Count) vérifications réussies, $($failures.Count) en échec."
if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "::error::$_" }
    throw "Test d'interface en échec ($($failures.Count) problème(s))."
}
Write-Host "Test d'interface réussi."
