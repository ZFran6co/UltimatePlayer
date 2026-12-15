<#
.SYNOPSIS
  Test d'interface de l'application publiée (niveau B) : vrais clics, UI Automation et journal, sous Windows.

.DESCRIPTION
  À lancer avec Windows PowerShell 5.1 (powershell.exe), qui fournit UI Automation.
  Scénarios (version 0.3) :
    1. Panneau Cut : fermé à l'ouverture, ouvert depuis les paramètres, fermé par la croix, rouvert ; la vidéo continue.
    2. Clic droit : tout le HUD disparaît, la vidéo continue ; un tremblement ne le fait pas revenir, un vrai mouvement oui.
    3. Flèches latérales : suivant, précédent ; elles disparaissent avec le HUD.
    4. Glissement : à droite → suivant, à gauche → précédent ; un simple clic ne change pas de clip ; maintiens répétés
       (2x puis 1x) sans rechargement ni repositionnement, le temps écoulé avance toujours.
    5. Vitesses : clavier (2, 0, 1, 3, 0) et bouton « x1 » de la barre (menu, choix, fermeture par un clic à côté) ;
       appliquées sans relancer le lecteur ni repositionner la lecture (journal du moteur).
    6. Zoom : clic droit maintenu + molette, centré sur le curseur, image qui remplit la zone (plus de bandes noires),
       100 % minimum, déplacement jusqu'aux quatre bords, mini-carte (clic, glisser, bouton 100 %), touche Z,
       retour à 100 % au fichier suivant ; le clic droit simple masque toujours le HUD.
    7. Plein écran : barre de fenêtre en haut de l'écran (nom du clip, Réduire, Quitter le plein écran), zoom sans bandes.
    8. Vidéo verticale : zoom sans déformation.
    9. Décodage réel d'un échantillon de chaque conteneur vidéo déclaré (première image affichée par LibVLC).
   10. Bouton « Définir Ultimate Player comme lecteur par défaut » : associations écrites dans HKCU, message affiché.
   11. Fermeture par la croix de la barre de fenêtre en plein écran.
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
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int command);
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
$script:closedByTest = $false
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
    if ($n -eq 2) { $seconds = 300 } # clip principal : assez long pour tous les scénarios (2x, 3x compris)
    if (-not (New-Media (Join-Path $clips ("0$n - clip.mp4")) @('-c:v', 'libx264', '-preset', 'veryfast', '-pix_fmt', 'yuv420p', '-c:a', 'aac') $seconds '1280x720')) {
        throw "Génération du clip $n impossible."
    }
}
$verticalDir = Join-Path $root 'verticale'
New-Item -ItemType Directory -Path $verticalDir | Out-Null
$verticalClip = Join-Path $verticalDir 'verticale.mp4'
if (-not (New-Media $verticalClip @('-c:v', 'libx264', '-preset', 'veryfast', '-pix_fmt', 'yuv420p', '-c:a', 'aac') 20 '360x640')) {
    throw 'Génération de la vidéo verticale impossible.'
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

function Find-Button([string] $name) {
    $condition = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($ae::NameProperty, $name)),
        (New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
    foreach ($window in (Get-AppWindows $script:app.Id)) {
        $element = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element) { return $element }
    }
    return $null
}

function Find-Named([string] $name) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($ae::NameProperty, $name)
    foreach ($window in (Get-AppWindows $script:app.Id)) {
        $element = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element) { return $element }
    }
    return $null
}

# Ligne du menu des vitesses : par son nom (bouton ou élément de liste), sinon par sa place dans la liste (11 lignes égales).
$script:speedLabels = @('0,25x', '0,5x', '0,75x', 'Normale (1x)', '1,25x', '1,5x', '1,75x', '2x', '2,5x', '3x', '4x')
function Find-SpeedRow([string] $label) {
    $element = Find-Named $label
    if (($null -ne $element) -and (-not $element.Current.IsOffscreen)) { $script:speedRowFound = 'nom'; return $element.Current.BoundingRectangle }
    $list = Find-Element 'SpeedOptions'
    if (($null -eq $list) -or $list.Current.IsOffscreen) { $script:speedRowFound = 'aucun'; return $null }
    $index = [array]::IndexOf($script:speedLabels, $label)
    $r = $list.Current.BoundingRectangle
    $script:speedRowFound = 'position'
    return [pscustomobject]@{ X = $r.X; Y = ($r.Y + $r.Height * $index / 11); Width = $r.Width; Height = ($r.Height / 11) }
}
function Click-Rect($r) { Click-Left ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)) }

function Get-Name([string] $automationId) {
    $element = Find-Element $automationId
    if ($null -eq $element) { return $null }
    return $element.Current.Name
}

function Get-MainWindow {
    # Fenêtre principale : son titre finit par « Ultimate Player » (les info-bulles sont aussi des fenêtres du processus).
    foreach ($window in (Get-AppWindows $script:app.Id)) {
        $name = $window.Current.Name
        if (($name -like '*Ultimate Player') -and ($name -notlike '*contrôles*')) { return $window }
    }
    return $null
}

function Get-Overlay {
    # Fenêtre possédée : UI Automation la place sous la fenêtre principale, pas à la racine du bureau.
    $condition = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)),
        (New-Object System.Windows.Automation.PropertyCondition($ae::NameProperty, 'Ultimate Player — contrôles')))
    foreach ($window in (Get-AppWindows $script:app.Id)) {
        $overlay = $window.FindFirst([System.Windows.Automation.TreeScope]::Subtree, $condition)
        if ($null -ne $overlay) { return $overlay }
    }
    return $null
}

function Get-WindowState {
    $main = Get-MainWindow
    if ($null -eq $main) { return $null }
    return [string] $main.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState
}

# ----- Souris et écran -----
function Move-Mouse([int] $x, [int] $y) { [void] [UiTestInput]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 30 }
function Wake-Hud { Move-Mouse ($script:cx + 60) ($script:cy + 40); Move-Mouse ($script:cx + 20) ($script:cy + 10); Start-Sleep -Milliseconds 400 }
function Click-Left([int] $x, [int] $y) {
    Move-Mouse $x $y
    [UiTestInput]::mouse_event([UiTestInput]::LeftDown, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60
    [UiTestInput]::mouse_event([UiTestInput]::LeftUp, 0, 0, 0, [UIntPtr]::Zero)
}
function Click-Element($element) {
    $r = $element.Current.BoundingRectangle
    Click-Left ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2))
}
function Click-At($element, [double] $u, [double] $v) {
    $r = $element.Current.BoundingRectangle
    Click-Left ([int]($r.X + $r.Width * $u)) ([int]($r.Y + $r.Height * $v))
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

function Drag-Middle([int] $x, [int] $y, [int] $dx, [int] $dy) {
    Move-Mouse $x $y
    [UiTestInput]::mouse_event([UiTestInput]::MiddleDown, 0, 0, 0, [UIntPtr]::Zero)
    for ($i = 1; $i -le 10; $i++) { Move-Mouse ($x + [int]($dx * $i / 10)) ($y + [int]($dy * $i / 10)) }
    [UiTestInput]::mouse_event([UiTestInput]::MiddleUp, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 300
}

# Répète un geste de déplacement jusqu'au bord voulu (6 fois au plus) ; rend le dernier recadrage.
function Pan-Until([scriptblock] $gesture, [scriptblock] $reached, [long] $mark) {
    for ($i = 0; $i -lt 6; $i++) {
        & $gesture
        $crop = Get-LastCrop $mark
        if (($null -ne $crop) -and (& $reached $crop)) { return $crop }
    }
    return (Get-LastCrop $mark)
}

# Zone vidéo = fenêtre des contrôles (exactement la zone cliente), en pixels de l'écran.
function Update-View {
    $overlay = Get-Overlay
    if ($null -eq $overlay) { throw 'Fenêtre des contrôles introuvable par UI Automation.' }
    $r = $overlay.Current.BoundingRectangle
    $script:vx = [int]$r.X; $script:vy = [int]$r.Y; $script:vw = [int]$r.Width; $script:vh = [int]$r.Height
    $script:cx = [int]($r.X + $r.Width / 2)
    $script:cy = [int]($r.Y + $r.Height / 2)
}

function Test-Fullscreen {
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    Update-View
    return ($script:vx -le $screen.X) -and ($script:vy -le $screen.Y) -and (($script:vx + $script:vw) -ge $screen.Right) -and (($script:vy + $script:vh) -ge $screen.Bottom)
}

# Taille attendue du recadrage (pixels de la vidéo) : la partie visible remplit la zone dans chaque sens où l'image
# agrandie déborde, sinon toute l'image dans ce sens (jamais de bandes ajoutées, jamais de déformation).
function Test-CropSize($crop, [double] $zoom, [int] $videoW, [int] $videoH) {
    $fit = [math]::Min($script:vw / $videoW, $script:vh / $videoH)
    $w = [math]::Min($videoW, $script:vw / ($fit * $zoom))
    $h = [math]::Min($videoH, $script:vh / ($fit * $zoom))
    $script:expectedCrop = '{0:0}x{1:0}' -f $w, $h
    if ($null -eq $crop) { return $false }
    return ([math]::Abs($crop.W - $w) -le 3) -and ([math]::Abs($crop.H - $h) -le 3)
}
function Format-Crop($crop) { if ($null -eq $crop) { return 'aucun' }; return "$($crop.W)x$($crop.H)+$($crop.X)+$($crop.Y)" }

# Ligne de pixels au milieu de la bande noire attendue à 100 % (en haut si la zone est plus haute que 16:9, sinon à gauche).
function Get-BandProbe {
    $fitW = [math]::Min($script:vw, $script:vh * 16 / 9); $fitH = $fitW * 9 / 16
    if (($script:vh - $fitH) -ge 24) {
        return @{ X = $script:vx + 140; Y = [int]($script:vy + ($script:vh - $fitH) / 4); Length = $script:vw - 280; Horizontal = $true }
    }
    if (($script:vw - $fitW) -ge 24) {
        return @{ X = [int]($script:vx + ($script:vw - $fitW) / 4); Y = $script:vy + 100; Length = $script:vh - 200; Horizontal = $false }
    }
    return $null
}
function Get-BrightFraction($probe) {
    $w = 1; $h = 1
    if ($probe.Horizontal) { $w = $probe.Length } else { $h = $probe.Length }
    $bitmap = New-Object System.Drawing.Bitmap $w, $h
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($probe.X, $probe.Y, 0, 0, $bitmap.Size)
        $bright = 0; $count = 0
        for ($i = 0; $i -lt $probe.Length; $i += 4) {
            if ($probe.Horizontal) { $c = $bitmap.GetPixel($i, 0) } else { $c = $bitmap.GetPixel(0, $i) }
            if ([math]::Max($c.R, [math]::Max($c.G, $c.B)) -gt 50) { $bright++ }
            $count++
        }
        return [math]::Round($bright / $count, 2)
    }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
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
function Get-ElapsedSeconds {
    $text = Get-ElapsedText
    if ([string]::IsNullOrWhiteSpace($text)) { return $null }
    $total = 0
    foreach ($part in (($text -split '/')[0].Trim()).Split(':')) { $total = $total * 60 + [int]$part }
    return $total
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
    if ($rect.X -lt 0) {
        # Écran du runner (1024 px) plus étroit que la fenêtre par défaut (1280 px, centrée) : elle déborde à gauche,
        # hors de portée de la souris. On la ramène dans l'écran, comme le ferait l'utilisateur.
        $main.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern).Move(0, [math]::Max(0, $rect.Y))
        Start-Sleep -Milliseconds 800
        $rect = $main.Current.BoundingRectangle
    }
    Update-View
    Write-Host "Fenêtre : $($main.Current.Name) ($([int]$rect.Width)x$([int]$rect.Height), zone vidéo $($script:vw)x$($script:vh))"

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
    Click-Left $script:cx $script:cy; Start-Sleep -Milliseconds 800 # reprise de la lecture

    # Maintiens répétés : 2x pendant le maintien, 1x au relâchement, sans rechargement ni repositionnement.
    $holdStart = Get-LogMark
    Wake-Hud
    $firstTime = Get-ElapsedSeconds
    $previousTime = $firstTime
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $boosts = 0; $backs = 0; $forward = $true; $buttonDuringHold = $null; $times = @()
    for ($n = 1; $n -le 5; $n++) {
        $cycle = Get-LogMark
        Move-Mouse $script:cx $script:cy
        [UiTestInput]::mouse_event([UiTestInput]::LeftDown, 0, 0, 0, [UIntPtr]::Zero)
        Start-Sleep -Milliseconds 1200
        if (Wait-Log $cycle 'vitesse 2x appliquée' 2) { $boosts++ }
        if ($n -eq 1) { $buttonDuringHold = Get-Name 'SpeedButton' }
        [UiTestInput]::mouse_event([UiTestInput]::LeftUp, 0, 0, 0, [UIntPtr]::Zero)
        if (Wait-Log $cycle 'vitesse 1x appliquée' 3) { $backs++ }
        Start-Sleep -Milliseconds 500
        Wake-Hud
        $time = Get-ElapsedSeconds
        $times += "$time"
        if (($null -ne $time) -and ($null -ne $previousTime) -and ($time -lt $previousTime + 1)) { $forward = $false }
        $previousTime = $time
    }
    $wall = $clock.Elapsed.TotalSeconds
    $holdLog = Read-LogFrom $holdStart
    Write-Host "::notice::Maintiens répétés : temps écoulé lu après chaque relâchement = $($times -join ', ') s (départ $firstTime s, durée réelle $([math]::Round($wall, 1)) s)"
    Check (($boosts -eq 5) -and ($backs -eq 5)) "Maintien répété (5 fois) : 2x puis retour à 1x à chaque fois ($boosts / $backs)"
    Check (-not ($holdLog -match 'Ouverture : ')) 'Maintien répété : pas de changement ni de rechargement du clip'
    Check (-not ($holdLog -match 'déplacement à \d+ ms')) 'Maintien répété : aucun repositionnement de la lecture (pas de retour en arrière)'
    Check ($forward -and ($null -ne $firstTime)) "Maintien répété : le temps écoulé avance à chaque fois ($($times -join ', '))"
    if (($null -ne $firstTime) -and ($null -ne $previousTime)) {
        Check (($previousTime - $firstTime) -ge ($wall - 2)) "Maintien répété : la lecture n'a jamais reculé ($($previousTime - $firstTime) s de vidéo en $([math]::Round($wall, 1)) s)"
    }
    if ($null -ne $buttonDuringHold) { Check ($buttonDuringHold -eq 'x2') "Bouton de vitesse : « x2 » affiché pendant le maintien ($buttonDuringHold)" }
    Check ((Get-Name 'SpeedButton') -eq 'x1') "Bouton de vitesse : « x1 » après le relâchement ($(Get-Name 'SpeedButton'))"
    Check (Test-Playing) 'Maintien répété : la lecture continue'

    # ----- 5. Vitesses : clavier, puis bouton « x1 » de la barre -----
    $speedStart = Get-LogMark
    $mark = $speedStart
    foreach ($step in @(@('2', '2x', 'x2'), @('0', '1x', 'x1'), @('1', '1[,.]5x', 'x1,5'), @('3', '3x', 'x3'), @('0', '1x', 'x1'))) {
        Send-Key $step[0]
        $label = $step[1] -replace '\[,\.\]', ','
        Check (Wait-Log $mark "vitesse $($step[1]) appliquée, son relancé \(position inchangée\)" 3) "Vitesse : touche $($step[0]) → $label appliquée, son relancé sans repositionnement"
        Wake-Hud
        Check ((Get-Name 'SpeedButton') -eq $step[2]) "Vitesse : le bouton affiche « $($step[2]) » ($(Get-Name 'SpeedButton'))"
        $mark = Get-LogMark
        Start-Sleep -Milliseconds 500
    }
    $speedLog = Read-LogFrom $speedStart
    Check (-not ($speedLog -match 'Ouverture : ')) 'Vitesse : aucun rechargement du clip (vitesse changée dynamiquement)'
    Check (-not ($speedLog -match 'déplacement à \d+ ms')) 'Vitesse : aucun repositionnement de la lecture'
    Check (Test-Playing) 'Vitesse : la lecture continue'

    Wake-Hud
    $speedButton = Find-Element 'SpeedButton'
    $gear = Find-Element 'QuickMenuButton'
    $fullscreenButton = Find-Element 'FullscreenButton'
    if (($null -ne $speedButton) -and ($null -ne $gear) -and ($null -ne $fullscreenButton)) {
        $s = $speedButton.Current.BoundingRectangle; $g = $gear.Current.BoundingRectangle; $f = $fullscreenButton.Current.BoundingRectangle
        Check (($s.X -lt $script:cx) -and ($g.X -gt $s.X) -and (($g.X - ($s.X + $s.Width)) -lt 16)) 'Barre du bas : vitesse à gauche, roue dentée juste à côté'
        Check ($f.X -gt $script:cx) 'Barre du bas : plein écran à droite'
    }
    else { Fail 'Barre du bas : bouton de vitesse, roue dentée ou plein écran introuvable' }

    $mark = Get-LogMark
    $button = Find-Element 'SpeedButton'
    $r = $button.Current.BoundingRectangle
    $px = [int]($r.X + $r.Width / 2); $py = [int]($r.Y + $r.Height / 2)
    Move-Mouse $px $py; Start-Sleep -Milliseconds 200
    $under = $ae::FromPoint((New-Object System.Windows.Point($px, $py)))
    Write-Host "::notice::Sous le curseur ($px,$py) : « $($under.Current.Name) » [$($under.Current.AutomationId)] $($under.Current.ControlType.ProgrammaticName) ; bouton $([int]$r.X),$([int]$r.Y) $([int]$r.Width)x$([int]$r.Height), actif : $($button.Current.IsEnabled)"
    Click-Left $px $py; Start-Sleep -Milliseconds 500
    $opened = Test-Shown 'SpeedMenuTitle'
    Check $opened 'Bouton « x1 » : le menu des vitesses s''ouvre au clic'
    if (-not $opened) {
        # Diagnostic : le bouton répond-il quand UI Automation l'actionne, et la roue dentée au vrai clic ?
        Invoke-Element 'SpeedButton'; Start-Sleep -Milliseconds 400
        $invoked = Test-Shown 'SpeedMenuTitle'
        Write-Host "::notice::Bouton de vitesse actionné par UI Automation : menu ouvert = $invoked"
        if (-not $invoked) { Invoke-Element 'SpeedButton'; Start-Sleep -Milliseconds 300 }
        if ($invoked) { Invoke-Element 'SpeedButton'; Start-Sleep -Milliseconds 300 } # referme
        Click-Element (Find-Element 'QuickMenuButton'); Start-Sleep -Milliseconds 400
        $quick = Test-Shown 'OpenCutMenuItem'
        Write-Host "::notice::Roue dentée au vrai clic : menu rapide ouvert = $quick"
        if ($quick) { Click-Element (Find-Element 'QuickMenuButton'); Start-Sleep -Milliseconds 300 }
        Invoke-Element 'SpeedButton'; Start-Sleep -Milliseconds 400 # la suite du scénario porte sur le menu lui-même
    }
    $named = @($script:speedLabels | Where-Object { $null -ne (Find-Named $_) })
    Write-Host "::notice::Menu des vitesses : lignes lues par UI Automation = $($named -join ' ; ')"
    Save-Shot '15-menu-vitesses.png'
    $row = Find-SpeedRow '2x'
    if ($null -ne $row) { Click-Rect $row }
    Check (Wait-Log $mark 'vitesse 2x appliquée' 3) "Menu des vitesses : 2x appliquée immédiatement (ligne trouvée par $($script:speedRowFound))"
    Start-Sleep -Milliseconds 400
    Check (-not (Test-Shown 'SpeedMenuTitle')) 'Menu des vitesses : fermé après le choix'
    Check ((Get-Name 'SpeedButton') -eq 'x2') "Menu des vitesses : le bouton affiche « x2 » ($(Get-Name 'SpeedButton'))"
    Check (Test-Playing) 'Menu des vitesses : la lecture continue'
    $mark = Get-LogMark
    Click-Element (Find-Element 'SpeedButton'); Start-Sleep -Milliseconds 500
    if ((-not $opened) -and (-not (Test-Shown 'SpeedMenuTitle'))) { Invoke-Element 'SpeedButton'; Start-Sleep -Milliseconds 400 }
    $reopened = Test-Shown 'SpeedMenuTitle'
    Check $reopened 'Menu des vitesses : rouvert'
    if ($reopened) {
        # Clic sur la vidéo, à côté du menu : il se ferme, sans pause ni changement de vitesse.
        Click-Left ($script:cx + 150) ($script:cy - 60); Start-Sleep -Milliseconds 500
        Check (-not (Test-Shown 'SpeedMenuTitle')) 'Menu des vitesses : un clic à côté le ferme'
        Check (-not ((Read-LogFrom $mark) -match 'vitesse ')) 'Menu des vitesses : le clic à côté ne change pas la vitesse'
        Check (Test-Playing) 'Menu des vitesses : le clic à côté ne met pas en pause'
    }
    $mark = Get-LogMark
    Wake-Hud
    Click-Element (Find-Element 'SpeedButton'); Start-Sleep -Milliseconds 500
    if ((-not $opened) -and (-not (Test-Shown 'SpeedMenuTitle'))) { Invoke-Element 'SpeedButton'; Start-Sleep -Milliseconds 400 }
    $row = Find-SpeedRow 'Normale (1x)'
    if ($null -ne $row) { Click-Rect $row }
    Check (Wait-Log $mark 'vitesse 1x appliquée' 3) 'Menu des vitesses : retour à 1x'
    Start-Sleep -Milliseconds 300
    Check ((Get-Name 'SpeedButton') -eq 'x1') "Menu des vitesses : le bouton affiche de nouveau « x1 » ($(Get-Name 'SpeedButton'))"
    if (Test-Shown 'SpeedMenuTitle') { Send-Key '{ESC}'; Start-Sleep -Milliseconds 300 }

    # ----- 6. Zoom (clic droit maintenu + molette) -----
    Start-Sleep -Seconds 1
    Update-View
    Write-Host "Zone vidéo : $($script:vw)x$($script:vh)"
    $probe = Get-BandProbe
    $dark = $null
    if ($null -ne $probe) {
        # Référence à 100 % : bandes noires (HUD masqué par un clic droit pour ne mesurer que la vidéo).
        Click-Right ($script:cx - 100) $script:cy; Start-Sleep -Milliseconds 600
        $dark = Get-BrightFraction $probe
        Move-Mouse ($script:cx - 40) ($script:cy + 30); Start-Sleep -Milliseconds 400
    }
    Wake-Hud
    $mark = Get-LogMark
    Zoom-At ($script:cx - 250) $script:cy 2
    $crop = Get-LastCrop $mark
    $indicator = Find-Element 'ZoomIndicator'
    Check ($null -ne $crop) 'Zoom : clic droit maintenu + molette vers le haut agrandit l''image (recadrage appliqué par LibVLC)'
    Check (($null -ne $indicator) -and ($indicator.Current.Name -eq 'Zoom 150 %')) "Zoom : indicateur « Zoom 150 % » ($(if ($indicator) { $indicator.Current.Name }))"
    Check (Test-CropSize $crop 1.5 1280 720) "Zoom 150 % : la partie visible remplit toute la zone (recadrage $(Format-Crop $crop), attendu $($script:expectedCrop))"
    if ($null -ne $crop) {
        $centered = [int]((1280 - $crop.W) / 2)
        Check ($crop.X -lt $centered - 20) "Zoom : centré sur le curseur et non sur le centre (X = $($crop.X), centre = $centered)"
    }
    Check (Test-Shown 'QuickMenuButton') 'Zoom : le HUD n''est pas masqué pendant le geste'
    Save-Shot '13-zoom-150.png'
    Release-Right
    Check (Test-Shown 'QuickMenuButton') 'Zoom : relâcher le clic droit après la molette ne masque pas le HUD'
    Check (Test-Shown 'MiniMapResetButton') 'Mini-carte : affichée dès que le zoom dépasse 100 %'
    Check (Wait-Log $mark 'Perf miniature du zoom \d+x\d+' 5) 'Mini-carte : miniature de l''image entière prise'
    Check (Test-Playing) 'Zoom : la lecture continue'
    Check (-not ((Read-LogFrom $mark) -match 'Ouverture : ')) 'Zoom : aucun changement de fichier'

    # Clic droit simple pendant le zoom : le HUD disparaît, le zoom reste ; la vidéo remplit la zone des bandes.
    $mark = Get-LogMark
    Click-Right ($script:cx + 100) $script:cy; Start-Sleep -Milliseconds 600
    Check ((-not (Test-Shown 'QuickMenuButton')) -and (-not ((Read-LogFrom $mark) -match 'recadrage'))) 'Zoom : un clic droit simple masque le HUD sans changer le zoom'
    if ($null -ne $probe) {
        $bright = Get-BrightFraction $probe
        Write-Host "::notice::Bandes noires : part d'image dans la bande de 100 % = $dark ; à 150 % = $bright"
        Check (($dark -lt 0.1) -and ($bright -gt 0.6)) "Zoom : plus de bandes noires à 150 % (image dans la bande : $dark → $bright)"
        Save-Shot '16-zoom-sans-bandes.png'
    }
    else { Write-Host '::notice::Zone vidéo au format 16:9 : pas de bandes noires à 100 %, contrôle visuel non applicable.' }
    Move-Mouse ($script:cx - 40) ($script:cy + 30); Start-Sleep -Milliseconds 400
    Wake-Hud

    # Mini-carte : clic (coin bas droite, puis haut gauche), glisser vers le centre ; la lecture continue.
    $mark = Get-LogMark
    $map = Find-Element 'MiniMapImage'
    if ($null -eq $map) { Fail 'Mini-carte : image introuvable' }
    else {
        Click-At $map 0.95 0.95; Start-Sleep -Milliseconds 500
        $crop = Get-LastCrop $mark
        Check (($null -ne $crop) -and (($crop.X + $crop.W) -ge 1278) -and (($crop.Y + $crop.H) -ge 718)) "Mini-carte : un clic en bas à droite y amène la vue, sans dépasser le bord ($(Format-Crop $crop))"
        Check (Test-CropSize $crop 1.5 1280 720) "Mini-carte : la vue garde sa taille au bord (pas de bandes) ($(Format-Crop $crop))"
        $mark = Get-LogMark
        $map = Find-Element 'MiniMapImage'
        Click-At $map 0.03 0.03; Start-Sleep -Milliseconds 500
        $crop = Get-LastCrop $mark
        Check (($null -ne $crop) -and ($crop.X -le 1) -and ($crop.Y -le 1)) "Mini-carte : un clic en haut à gauche y amène la vue ($(Format-Crop $crop))"
        $mark = Get-LogMark
        $r = (Find-Element 'MiniMapImage').Current.BoundingRectangle
        Move-Mouse ([int]($r.X + 4)) ([int]($r.Y + 4))
        [UiTestInput]::mouse_event([UiTestInput]::LeftDown, 0, 0, 0, [UIntPtr]::Zero)
        for ($i = 1; $i -le 8; $i++) { Move-Mouse ([int]($r.X + 4 + ($r.Width / 2 - 4) * $i / 8)) ([int]($r.Y + 4 + ($r.Height / 2 - 4) * $i / 8)) }
        [UiTestInput]::mouse_event([UiTestInput]::LeftUp, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 400
        $crop = Get-LastCrop $mark
        Check (($null -ne $crop) -and ([math]::Abs($crop.X - (1280 - $crop.W) / 2) -le 4) -and ([math]::Abs($crop.Y - (720 - $crop.H) / 2) -le 4)) "Mini-carte : glisser le rectangle déplace la vue en direct (centre : $(Format-Crop $crop))"
        $miniLog = Read-LogFrom $mark
        Check (-not ($miniLog -match 'Ouverture : ')) 'Mini-carte : aucun changement de clip'
        Check (Test-Playing) 'Mini-carte : la lecture continue (pas de pause, pas de 2x)'
        Check (-not ($miniLog -match 'vitesse ')) 'Mini-carte : la vitesse ne change pas'
        $mark = Get-LogMark
        Click-Element (Find-Element 'MiniMapResetButton')
        Check (Wait-Log $mark 'recadrage supprimé \(zoom 100 %\)' 3) 'Mini-carte : le bouton « 100 % » revient à l''image entière'
        Start-Sleep -Milliseconds 400
        Check (-not (Test-Shown 'MiniMapResetButton')) 'Mini-carte : elle disparaît à 100 %'
    }

    # Retour progressif à 100 %, puis impossible de descendre plus bas.
    Wake-Hud
    Zoom-At ($script:cx - 250) $script:cy 2
    Release-Right
    $mark = Get-LogMark
    Zoom-At ($script:cx - 250) $script:cy (-2)
    Check (Wait-Log $mark 'recadrage supprimé \(zoom 100 %\)' 3) 'Zoom : molette vers le bas → retour à 100 % (image entière)'
    $mark = Get-LogMark
    [UiTestInput]::Wheel(-120); Start-Sleep -Milliseconds 400
    $indicator = Find-Element 'ZoomIndicator'
    Check ((-not ((Read-LogFrom $mark) -match 'recadrage')) -and ($null -ne $indicator) -and ($indicator.Current.Name -eq 'Zoom 100 %')) 'Zoom : impossible de descendre sous 100 %'
    Release-Right
    Check (-not (Test-Shown 'MiniMapResetButton')) 'Mini-carte : absente à 100 %'

    # 200 % : déplacement (bouton central, glisser) jusqu'aux quatre bords, sans bandes ni changement de clip.
    $mark = Get-LogMark
    Zoom-At $script:cx $script:cy 4
    Release-Right
    $before = Get-LastCrop $mark
    Check (Test-CropSize $before 2.0 1280 720) "Zoom 200 % : la partie visible remplit toute la zone ($(Format-Crop $before), attendu $($script:expectedCrop))"
    $mark = Get-LogMark
    Drag-Middle $script:cx $script:cy 120 64
    $after = Get-LastCrop $mark
    Check (($null -ne $before) -and ($null -ne $after) -and ($after.X -lt $before.X) -and ($after.Y -lt $before.Y)) "Zoom : bouton central → l'image suit la souris ($(Format-Crop $before) → $(Format-Crop $after))"
    $mark = Get-LogMark
    $edge = Pan-Until { Drag 300 } { param($c) $c.X -eq 0 } $mark
    Check (-not ((Read-LogFrom $mark) -match 'Ouverture : ')) 'Zoom : glisser au clic gauche déplace l''image sans changer de clip'
    Check (($null -ne $edge) -and ($edge.X -eq 0) -and (Test-CropSize $edge 2.0 1280 720)) "Zoom : arrêt au bord gauche de l'image, sans bande ($(Format-Crop $edge))"
    $mark = Get-LogMark
    $edge = Pan-Until { Drag (-300) } { param($c) ($c.X + $c.W) -ge 1278 } $mark
    Check (($null -ne $edge) -and (($edge.X + $edge.W) -ge 1278) -and (Test-CropSize $edge 2.0 1280 720)) "Zoom : arrêt au bord droit, sans bande ($(Format-Crop $edge))"
    $mark = Get-LogMark
    $edge = Pan-Until { Drag-Middle $script:cx ($script:cy - 150) 0 300 } { param($c) $c.Y -eq 0 } $mark
    Check (($null -ne $edge) -and ($edge.Y -eq 0) -and (Test-CropSize $edge 2.0 1280 720)) "Zoom : arrêt au bord haut, sans bande ($(Format-Crop $edge))"
    $mark = Get-LogMark
    $edge = Pan-Until { Drag-Middle $script:cx ($script:cy + 150) 0 (-300) } { param($c) ($c.Y + $c.H) -ge 718 } $mark
    Check (($null -ne $edge) -and (($edge.Y + $edge.H) -ge 718) -and (Test-CropSize $edge 2.0 1280 720)) "Zoom : arrêt au bord bas, sans bande ($(Format-Crop $edge))"
    $mark = Get-LogMark
    Drag-Middle $script:cx ($script:cy + 150) 0 (-300)
    Check (-not ((Read-LogFrom $mark) -match 'recadrage')) 'Zoom : au bord, continuer à tirer ne déplace plus rien'

    # Vitesse pendant le zoom : le zoom ne bouge pas.
    $mark = Get-LogMark
    Send-Key '2'
    [void] (Wait-Log $mark 'vitesse 2x appliquée' 3)
    Send-Key '0'
    [void] (Wait-Log $mark 'vitesse 1x appliquée' 3)
    Check ((-not ((Read-LogFrom $mark) -match 'recadrage')) -and (Test-Shown 'MiniMapResetButton')) 'Zoom : changer de vitesse garde le zoom et la mini-carte'
    $mark = Get-LogMark
    Send-Key 'z'
    Check (Wait-Log $mark 'recadrage supprimé \(zoom 100 %\)' 3) 'Zoom : la touche Z revient à 100 %'

    # Changement de fichier : retour à 100 %.
    Zoom-At $script:cx $script:cy 2
    Release-Right
    Wake-Hud; $mark = Get-LogMark
    Invoke-Element 'NextArrow'
    Check (Wait-Log $mark 'recadrage annulé \(nouveau fichier' 10) 'Zoom : le clip suivant s''ouvre à 100 %'
    Start-Sleep -Milliseconds 800
    Check (-not (Test-Shown 'MiniMapResetButton')) 'Zoom : plus de mini-carte au clip suivant'
    Start-Sleep -Milliseconds 200
    Wake-Hud; $mark = Get-LogMark
    Invoke-Element 'PreviousArrow'
    [void] (Wait-Log $mark 'Ouverture : .*02 - clip\.mp4' 10)
    Start-Sleep -Seconds 1

    # ----- 7. Plein écran : barre de fenêtre en haut de l'écran -----
    Update-View
    $windowed = @($script:vx, $script:vy, $script:vw, $script:vh)
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    Wake-Hud
    $mark = Get-LogMark
    Invoke-Element 'FullscreenButton'; Start-Sleep -Milliseconds 1500
    Check (Test-Fullscreen) "Plein écran : la vidéo couvre tout l'écran ($($script:vw)x$($script:vh))"
    Move-Mouse $script:cx $script:cy; Start-Sleep -Milliseconds 300
    Check (-not (Test-Shown 'WindowBarClose')) 'Plein écran : barre de fenêtre cachée tant que la souris n''est pas en haut'
    Move-Mouse ($script:cx + 200) $screen.Top; Start-Sleep -Milliseconds 500
    Check ((Test-Shown 'WindowBarMinimize') -and (Test-Shown 'WindowBarRestore') -and (Test-Shown 'WindowBarClose')) 'Plein écran : souris en haut → barre avec Réduire, Quitter le plein écran et Fermer'
    $title = Get-Name 'WindowBarTitle'
    Check ($title -like '*02 - clip*') "Plein écran : la barre affiche le nom du clip ($title)"
    Save-Shot '14-plein-ecran-barre.png'
    Check (Test-Fullscreen) 'Plein écran : la barre ne fait pas quitter le plein écran ni redimensionner la vidéo'
    Check (Test-Playing) 'Plein écran : la lecture continue avec la barre affichée'
    Move-Mouse $script:cx $script:cy; Start-Sleep -Milliseconds 2200
    Check (-not (Test-Shown 'WindowBarClose')) 'Plein écran : la barre disparaît quand la souris s''en éloigne'

    # Zoom en plein écran : sans bandes, mini-carte affichée.
    $mark = Get-LogMark
    Zoom-At $script:cx $script:cy 2
    Release-Right
    $crop = Get-LastCrop $mark
    Check (Test-CropSize $crop 1.5 1280 720) "Plein écran : zoom 150 % qui remplit l'écran ($(Format-Crop $crop), attendu $($script:expectedCrop))"
    Check (Test-Shown 'MiniMapResetButton') 'Plein écran : mini-carte affichée'
    Save-Shot '17-plein-ecran-zoom.png'
    $mark = Get-LogMark
    Send-Key 'z'
    Check (Wait-Log $mark 'recadrage supprimé \(zoom 100 %\)' 3) 'Plein écran : touche Z → 100 %'
    Check (Test-Fullscreen) 'Plein écran : la touche Z ne quitte pas le plein écran'

    # Réduire, puis restaurer comme depuis la barre des tâches : retour en plein écran, lecture continue.
    $mark = Get-LogMark
    Move-Mouse ($script:cx + 200) $screen.Top; Start-Sleep -Milliseconds 500
    $button = Find-Element 'WindowBarMinimize'
    if ($null -ne $button) { Click-Element $button }
    Start-Sleep -Milliseconds 1200
    Check ((Get-WindowState) -eq 'Minimized') "Barre de fenêtre : « Réduire » réduit la fenêtre ($(Get-WindowState))"
    $main = Get-MainWindow
    if ($null -ne $main) { [void] [UiTestInput]::ShowWindow([IntPtr] $main.Current.NativeWindowHandle, 9) } # SW_RESTORE
    Start-Sleep -Milliseconds 1500
    Check (Test-Fullscreen) 'Barre de fenêtre : restaurée, la fenêtre revient en plein écran'
    Check (Test-Playing) 'Barre de fenêtre : la lecture continue après réduction et restauration'
    Check (-not ((Read-LogFrom $mark) -match 'Ouverture : ')) 'Barre de fenêtre : réduire ne recharge pas le clip'

    # Quitter le plein écran par la barre : la fenêtre retrouve sa taille, aucune barre ajoutée en fenêtré.
    Move-Mouse ($script:cx + 200) $screen.Top; Start-Sleep -Milliseconds 500
    $button = Find-Element 'WindowBarRestore'
    if ($null -ne $button) { Click-Element $button }
    Start-Sleep -Milliseconds 1500
    Update-View
    Check ((-not (Test-Fullscreen)) -and ([math]::Abs($script:vw - $windowed[2]) -le 2) -and ([math]::Abs($script:vh - $windowed[3]) -le 2)) "Barre de fenêtre : « Quitter le plein écran » rend la fenêtre d'origine ($($script:vw)x$($script:vh))"
    Move-Mouse $script:cx ($script:vy + 1); Start-Sleep -Milliseconds 500
    Check (-not (Test-Shown 'WindowBarClose')) 'Fenêtré : pas de barre de fenêtre ajoutée en haut de la vidéo'
    Check (Test-Playing) 'Fenêtré : la lecture continue'
    Move-Mouse $script:cx $script:cy

    # ----- 8. Vidéo verticale : zoom sans déformation -----
    $mark = Get-LogMark
    $second = Start-Process -FilePath $exe -ArgumentList "`"$verticalClip`"" -PassThru
    if (-not $second.WaitForExit(15000)) { Stop-Process -Id $second.Id -Force -ErrorAction SilentlyContinue }
    Check (Wait-Log $mark 'première image : \d+ ms \(autre instance : verticale\.mp4\)' 15) 'Vidéo verticale : ouverte'
    Start-Sleep -Seconds 1
    Wake-Hud
    $mark = Get-LogMark
    Zoom-At $script:cx $script:cy 2
    Release-Right
    $crop = Get-LastCrop $mark
    Check (Test-CropSize $crop 1.5 360 640) "Vidéo verticale : zoom 150 % sans déformation ($(Format-Crop $crop), attendu $($script:expectedCrop))"
    Save-Shot '18-verticale-zoom.png'
    $mark = Get-LogMark
    Send-Key 'z'
    Check (Wait-Log $mark 'recadrage supprimé \(zoom 100 %\)' 3) 'Vidéo verticale : retour à 100 %'

    # ----- 9. Décodage réel des conteneurs vidéo -----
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


    # ----- 10. Lecteur par défaut (seule étape qui appelle WIC et le registre) -----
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

    # ----- 11. Fermeture par la croix de la barre de fenêtre (plein écran) -----
    Send-Key 'f'; Start-Sleep -Milliseconds 1500
    Check (Test-Fullscreen) 'Fermeture : plein écran avec la touche F'
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    Move-Mouse $script:cx $script:cy; Start-Sleep -Milliseconds 200
    Move-Mouse ($script:cx + 200) $screen.Top; Start-Sleep -Milliseconds 500
    $button = Find-Element 'WindowBarClose'
    if ($null -eq $button) { Fail 'Fermeture : croix de la barre de fenêtre introuvable' }
    else {
        Click-Element $button
        $script:closedByTest = $script:app.WaitForExit(15000)
        Check $script:closedByTest 'Fermeture : la croix de la barre de fenêtre ferme l''application'
        if ($script:closedByTest) { Check ($script:app.ExitCode -eq 0) "Fermeture : sortie normale (code $($script:app.ExitCode))" }
    }
}
catch {
    Fail "Scénario interrompu : $($_.Exception.Message)"
}
finally {
    if ($script:closedByTest) {
        # Fermée volontairement par le dernier scénario.
    }
    elseif (-not $script:app.HasExited) {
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
