<#
.SYNOPSIS
  Test d'interface de l'application publiée (niveau B) : vrais clics, UI Automation et journal, sous Windows.

.DESCRIPTION
  À lancer avec Windows PowerShell 5.1 (powershell.exe), qui fournit UI Automation.
  Scénarios (version 0.4) :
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
    9. Décodage réel d'un échantillon de chaque conteneur vidéo déclaré (première image affichée par le moteur).
   10. Bouton « Définir Ultimate Player comme lecteur par défaut » : associations écrites dans HKCU, message affiché.
   11. Fermeture par la croix de la barre de fenêtre en plein écran.
  Ajouts de la version 0.4 : fenêtre adaptée à la forme de la vidéo, nouvelle barre (volume et pourcentage, commandes
  centrales, −10 s / +30 s), image par image (Alt+flèches), retour au premier plan par un clic sur la vidéo, vidéos de
  téléphone tournées, vidéos 21:9 et 4:3 (zoom jusqu'aux quatre coins), bandes noires remplies en plein écran.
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
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int x, int y, int width, int height, bool repaint);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
    public static uint ProcessAt(int x, int y)
    {
        POINT p; p.X = x; p.Y = y;
        uint pid; GetWindowThreadProcessId(WindowFromPoint(p), out pid);
        return pid;
    }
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
    # Une image clé toutes les 2 s, comme les téléphones et les caméras (le recul image par image décode depuis la précédente).
    if (-not (New-Media (Join-Path $clips ("0$n - clip.mp4")) @('-c:v', 'libx264', '-preset', 'veryfast', '-g', '60', '-pix_fmt', 'yuv420p', '-c:a', 'aac') $seconds '1280x720')) {
        throw "Génération du clip $n impossible."
    }
}
$verticalDir = Join-Path $root 'verticale'
New-Item -ItemType Directory -Path $verticalDir | Out-Null
$verticalClip = Join-Path $verticalDir 'verticale.mp4'
if (-not (New-Media $verticalClip @('-c:v', 'libx264', '-preset', 'veryfast', '-pix_fmt', 'yuv420p', '-c:a', 'aac') 20 '360x640')) {
    throw 'Génération de la vidéo verticale impossible.'
}

# Vidéo de téléphone : enregistrée couchée (1280x720) en quatre quarts de couleur, avec une consigne de rotation d'un quart
# de tour (affichée en portrait). Sert à vérifier que le zoom vise bien ce que l'on voit.
$phoneDir = Join-Path $root 'telephone'
New-Item -ItemType Directory -Path $phoneDir | Out-Null
$phonePlain = Join-Path $phoneDir 'plat.mp4'
$phoneClip = Join-Path $phoneDir 'telephone.mp4'
& $ffmpeg -hide_banner -loglevel error -y -f lavfi -i 'color=c=black:s=1280x720:r=30' -t 20 `
    -vf 'drawbox=x=0:y=0:w=640:h=360:c=red:t=fill,drawbox=x=640:y=0:w=640:h=360:c=lime:t=fill,drawbox=x=0:y=360:w=640:h=360:c=blue:t=fill,drawbox=x=640:y=360:w=640:h=360:c=yellow:t=fill' `
    -c:v libx264 -preset veryfast -pix_fmt yuv420p $phonePlain 2>&1 | Out-Null
& $ffmpeg -hide_banner -loglevel error -y -display_rotation 90 -i $phonePlain -c copy $phoneClip 2>&1 | Out-Null
if (-not (Test-Path $phoneClip)) { throw 'Génération de la vidéo de téléphone impossible.' }
Remove-Item $phonePlain

$ratioDir = Join-Path $root 'ratios'
New-Item -ItemType Directory -Path $ratioDir | Out-Null
$wideClip = Join-Path $ratioDir 'cinema-21x9.mp4'
$classicClip = Join-Path $ratioDir 'tele-4x3.mp4'
if (-not (New-Media $wideClip @('-c:v', 'libx264', '-preset', 'veryfast', '-pix_fmt', 'yuv420p', '-c:a', 'aac') 30 '1680x720')) { throw 'Génération de la vidéo 21:9 impossible.' }
if (-not (New-Media $classicClip @('-c:v', 'libx264', '-preset', 'veryfast', '-pix_fmt', 'yuv420p', '-c:a', 'aac') 30 '960x720')) { throw 'Génération de la vidéo 4:3 impossible.' }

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
$env:ULTIMATEPLAYER_UPDATE_DRYRUN = '1' # mises à jour : téléchargement et vérification réels, installateur jamais lancé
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
    $element = Find-Button $label
    if (($null -eq $element) -or $element.Current.IsOffscreen) { $element = Find-Named $label }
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

# Ouvre un fichier dans l'instance en cours (comme un double-clic dans l'Explorateur) et attend sa première image.
function Open-InApp([string] $file) {
    $mark = Get-LogMark
    $second = Start-Process -FilePath $exe -ArgumentList "`"$file`"" -PassThru
    if (-not $second.WaitForExit(15000)) { Stop-Process -Id $second.Id -Force -ErrorAction SilentlyContinue }
    $name = [regex]::Escape([System.IO.Path]::GetFileName($file))
    $shown = Wait-Log $mark "première image : \d+ ms \(autre instance : $name\)" 15
    Start-Sleep -Milliseconds 1200 # taille de l'image connue, fenêtre adaptée
    Update-View
    return $shown
}

function Get-PixelColor([int] $x, [int] $y) {
    $bitmap = New-Object System.Drawing.Bitmap 1, 1
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try { $graphics.CopyFromScreen($x, $y, 0, 0, $bitmap.Size); $c = $bitmap.GetPixel(0, 0); return [pscustomobject]@{ R = $c.R; G = $c.G; B = $c.B } }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
}
function Get-ColorName($c) {
    if ($null -eq $c) { return 'inconnue' }
    $max = [math]::Max($c.R, [math]::Max($c.G, $c.B))
    if ($max -lt 60) { return 'noir' }
    if ($c.R -gt 150 -and $c.G -gt 150 -and $c.B -lt 110) { return 'jaune' }
    if ($c.R -gt 150 -and $c.G -lt 110 -and $c.B -lt 110) { return 'rouge' }
    if ($c.G -gt 150 -and $c.R -lt 110 -and $c.B -lt 110) { return 'vert' }
    if ($c.B -gt 150 -and $c.R -lt 110 -and $c.G -lt 110) { return 'bleu' }
    return "autre($($c.R),$($c.G),$($c.B))"
}

# Répète un geste de déplacement jusqu'au bord voulu (10 fois au plus) ; rend le dernier recadrage.
function Pan-Until([scriptblock] $gesture, [scriptblock] $reached, [long] $mark) {
    for ($i = 0; $i -lt 10; $i++) {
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

# Journal du zoom : « recadrage » (LibVLC) ou « zone visible » (mpv), même mesure en pixels de l'image redressée.
$ZoomRegion = '(?:recadrage|zone visible) (\d+)x(\d+)\+(\d+)\+(\d+)'
$ZoomAny = '(?:recadrage|zone visible)'
$Zoom100 = '(?:recadrage supprimé|zone visible : image entière) \(zoom 100 %\)'
$ZoomNewFile = '(?:recadrage annulé|zone visible : image entière) \(nouveau fichier'

function Get-LastCrop([long] $mark) {
    $found = [regex]::Matches((Read-LogFrom $mark), $ZoomRegion)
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
    Check ([math]::Abs($script:vw / $script:vh - 16 / 9) -lt 0.012) "Fenêtre : zone vidéo à la forme de la vidéo 16:9, sans bandes sur les côtés ($($script:vw)x$($script:vh))"
    $script:mpv = (Read-LogFrom 0) -match 'Moteur de lecture : mpv\.'
    Check $script:mpv 'Moteur : mpv utilisé (libmpv livrée avec l''application, pas de repli sur LibVLC)'
    $mpvLine = [regex]::Match((Read-LogFrom 0), 'mpv \S+ initialisé[^\r\n]*').Value
    if ($mpvLine) { Write-Host "::notice::$mpvLine" }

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
    if ($script:mpv) {
        # Le son et l'image avancent ensemble à chaque changement de vitesse : la position du son 0,4 s après le
        # changement a progressé comme celle de l'image depuis l'instant du changement (aucune relance, aucun trou).
        $syncLog = Read-LogFrom $holdStart
        $rates = [regex]::Matches($syncLog, 'vitesse (\d+(?:[.,]\d+)?)x appliquée \(son continu[^;]*; avant : image ([\d.]+) s, son ([\d.]+) s')
        $afters = [regex]::Matches($syncLog, 'synchro \(0,4 s après le passage à [^)]*\) : image ([\d.]+) s, son ([\d.]+) s, écart A/V (-?\d+) ms')
        $pairs = [math]::Min($rates.Count, $afters.Count)
        $worstGap = 0.0; $worstSync = 0
        for ($i = 0; $i -lt $pairs; $i++) {
            $inv = [Globalization.CultureInfo]::InvariantCulture
            $videoAdvance = [double]::Parse($afters[$i].Groups[1].Value, $inv) - [double]::Parse($rates[$i].Groups[2].Value, $inv)
            $audioAdvance = [double]::Parse($afters[$i].Groups[2].Value, $inv) - [double]::Parse($rates[$i].Groups[3].Value, $inv)
            $worstGap = [math]::Max($worstGap, [math]::Abs($audioAdvance - $videoAdvance))
            $worstSync = [math]::Max($worstSync, [math]::Abs([int]$afters[$i].Groups[3].Value))
        }
        Write-Host "::notice::Synchro aux changements de vitesse : $pairs mesures, écart d'avancée son/image maximal $([math]::Round($worstGap * 1000)) ms, écart A/V maximal $worstSync ms"
        Check ($pairs -ge 8) "Vitesse : positions du son et de l'image relevées à chaque changement ($pairs)"
        # Le tampon de sortie audio de mpv (environ 0,2 s) est joué à l'ancienne vitesse : un écart de cet ordre est
        # normal ; l'ancien silence (relance de la piste avec LibVLC) aurait donné environ une seconde.
        Check (($worstGap -le 0.25) -and ($worstSync -le 100)) "Vitesse : le son avance avec l'image à chaque changement, sans trou ($([math]::Round($worstGap * 1000)) ms, A/V $worstSync ms)"
    }

    # ----- 5. Vitesses : clavier, puis bouton « x1 » de la barre -----
    $speedStart = Get-LogMark
    $mark = $speedStart
    foreach ($step in @(@('2', '2x', 'x2'), @('0', '1x', 'x1'), @('1', '1[,.]5x', 'x1,5'), @('3', '3x', 'x3'), @('0', '1x', 'x1'))) {
        Send-Key $step[0]
        $label = $step[1] -replace '\[,\.\]', ','
        Check (Wait-Log $mark "vitesse $($step[1]) appliquée(, son relancé \(position inchangée\)| \(son continu)" 3) "Vitesse : touche $($step[0]) → $label appliquée, sans repositionnement"
        Wake-Hud
        Check ((Get-Name 'SpeedButton') -eq $step[2]) "Vitesse : le bouton affiche « $($step[2]) » ($(Get-Name 'SpeedButton'))"
        $mark = Get-LogMark
        Start-Sleep -Milliseconds 500
    }
    $speedLog = Read-LogFrom $speedStart
    Check (-not ($speedLog -match 'Ouverture : ')) 'Vitesse : aucun rechargement du clip (vitesse changée dynamiquement)'
    Check (-not ($speedLog -match 'déplacement à \d+ ms')) 'Vitesse : aucun repositionnement de la lecture'
    Check (Test-Playing) 'Vitesse : la lecture continue'

    # (disposition de la barre vérifiée après le menu des vitesses)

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

    Wake-Hud
    # Barre du bas : volume à gauche, lecture au centre, vitesse / paramètres / plein écran à droite, sur une même ligne.
    $layout = @{}
    foreach ($id in @('MuteButton', 'VolumeSlider', 'VolumePercent', 'PreviousButton', 'SeekBackButton', 'PlayPauseButton', 'SkipForwardButton', 'NextButton', 'SpeedButton', 'QuickMenuButton', 'FullscreenButton')) {
        $element = Find-Element $id
        if ($null -ne $element) { $layout[$id] = $element.Current.BoundingRectangle }
    }
    if ($layout.Count -eq 11) {
        $mid = { param($r) $r.X + $r.Width / 2 }
        $row = { param($r) $r.Y + $r.Height / 2 }
        $play = $layout['PlayPauseButton']
        Check (([math]::Abs((& $mid $play) - $script:cx) -le 3)) "Barre du bas : lecture / pause au milieu ($([int](& $mid $play)) pour $($script:cx))"
        Check ($play.Width -gt $layout['SeekBackButton'].Width) 'Barre du bas : lecture / pause plus grand que les autres boutons'
        Check (($layout['PreviousButton'].X -lt $layout['SeekBackButton'].X) -and ($layout['SeekBackButton'].X -lt $play.X) -and ($play.X -lt $layout['SkipForwardButton'].X) -and ($layout['SkipForwardButton'].X -lt $layout['NextButton'].X)) 'Barre du bas : précédent, −10 s, lecture, +30 s, suivant dans cet ordre'
        Check (($layout['MuteButton'].X -lt $layout['VolumeSlider'].X) -and ($layout['VolumeSlider'].X -lt $layout['VolumePercent'].X) -and ((& $mid $layout['VolumePercent']) -lt $layout['PreviousButton'].X)) 'Barre du bas : haut-parleur, barre de volume et pourcentage en bas à gauche'
        $s = $layout['SpeedButton']; $g = $layout['QuickMenuButton']; $f = $layout['FullscreenButton']
        Check (($s.X -gt $layout['NextButton'].X) -and ($s.X -lt $g.X) -and ($g.X -lt $f.X) -and (($f.X + $f.Width) -gt ($script:vx + $script:vw - 30))) 'Barre du bas : x1, engrenage puis plein écran, tout à droite'
        $rows = @($layout.Values | ForEach-Object { & $row $_ })
        $spread = ($rows | Measure-Object -Maximum).Maximum - ($rows | Measure-Object -Minimum).Minimum
        Check ($spread -le 3) "Barre du bas : tous les boutons sur une même ligne (écart $([int]$spread) px)"
    }
    else { Fail "Barre du bas : boutons introuvables ($($layout.Keys -join ', '))" }
    Save-Shot '19-barre-du-bas.png'

    # ----- 5 bis. Volume : barre précise, pourcentage, moteur -----
    $mark = Get-LogMark
    $slider = (Find-Element 'VolumeSlider').Current.BoundingRectangle
    Click-Left ([int]($slider.X + $slider.Width * 0.3)) ([int]($slider.Y + $slider.Height / 2)); Start-Sleep -Milliseconds 400
    $percent = Get-Name 'VolumePercent'
    $value = -1
    if ($percent -match '^(\d+) %$') { $value = [int]$Matches[1] }
    Check (($value -ge 15) -and ($value -le 35)) "Volume : un clic sur la barre règle le volume à cet endroit ($percent)"
    Check (Wait-Log $mark "volume $value %" 2) "Volume : appliqué au moteur audio (volume $value %)"
    $mark = Get-LogMark
    (Find-Element 'VolumeSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(63); Start-Sleep -Milliseconds 300
    Check (((Get-Name 'VolumePercent') -eq '63 %') -and (Wait-Log $mark 'volume 63 %' 2)) "Volume : n'importe quelle valeur de 0 à 100 % (63 % → « $(Get-Name 'VolumePercent') »)"
    $mark = Get-LogMark
    Send-Key '{UP}'; Start-Sleep -Milliseconds 300
    Wake-Hud
    Check ((Get-Name 'VolumePercent') -ne '63 %') "Volume : la flèche haut le change et le pourcentage suit ($(Get-Name 'VolumePercent'))"
    (Find-Element 'VolumeSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(80); Start-Sleep -Milliseconds 300
    Check ((Get-Name 'VolumePercent') -eq '80 %') 'Volume : retour à 80 %'

    # ----- 5 ter. Commandes centrales : −10 s, +30 s, lecture / pause -----
    Wake-Hud
    $before = Get-ElapsedSeconds
    $mark = Get-LogMark
    Click-Element (Find-Element 'SkipForwardButton'); Start-Sleep -Milliseconds 900
    Wake-Hud
    $after = Get-ElapsedSeconds
    $seek = [regex]::Matches((Read-LogFrom $mark), 'déplacement à (\d+) ms')
    Check (($null -ne $before) -and ($null -ne $after) -and ($after - $before -ge 29) -and ($after - $before -le 33)) "Bouton +30 s : la lecture avance de 30 s ($before → $after s)"
    $before = $after
    $mark = Get-LogMark
    Click-Element (Find-Element 'SeekBackButton'); Start-Sleep -Milliseconds 900
    Wake-Hud
    $after = Get-ElapsedSeconds
    Check (($null -ne $before) -and ($null -ne $after) -and ($before - $after -ge 8) -and ($before - $after -le 11)) "Bouton −10 s : la lecture recule de 10 s ($before → $after s)"
    Click-Element (Find-Element 'PlayPauseButton'); Start-Sleep -Milliseconds 600
    Check (-not (Test-Playing)) 'Bouton lecture / pause : pause'
    Wake-Hud
    Click-Element (Find-Element 'PlayPauseButton'); Start-Sleep -Milliseconds 600
    Check (Test-Playing) 'Bouton lecture / pause : la lecture reprend'

    # ----- 5 quater. Image par image (Alt+flèches) -----
    $mark = Get-LogMark
    Move-Mouse $script:cx $script:cy
    Send-Key '%{RIGHT}'; Start-Sleep -Milliseconds 1000 # premier appui : pause et image suivante
    $frameA = Get-RegionHash
    Start-Sleep -Milliseconds 900
    Check ((Get-RegionHash) -eq $frameA) 'Image par image : Alt+→ met la lecture en pause (image fixe)'
    Send-Key '%{RIGHT}'; Start-Sleep -Milliseconds 1000
    $frameB = Get-RegionHash
    Send-Key '%{RIGHT}'; Start-Sleep -Milliseconds 1000
    $frameC = Get-RegionHash
    Check (($frameB -ne $frameA) -and ($frameC -ne $frameB)) 'Image par image : chaque Alt+→ affiche une nouvelle image'
    Send-Key '%{LEFT}'; Start-Sleep -Milliseconds 2000
    $frameD = Get-RegionHash
    Check ($frameD -ne $frameC) 'Image par image : Alt+← change d''image'
    if ($script:mpv) { Check ($frameD -eq $frameB) 'Image par image : Alt+← revient exactement à l''image précédente (mpv)' }
    else { Write-Host "::notice::Image par image : Alt+← revient exactement à l'image précédente : $(if ($frameD -eq $frameB) { 'oui' } else { 'non (recul approché, limite de LibVLC 3)' })" }
    Send-Key '%{LEFT}'; Start-Sleep -Milliseconds 2000
    $frameE = Get-RegionHash
    Write-Host "::notice::Image par image : un second Alt+← change encore d'image : $(if ($frameE -ne $frameD) { 'oui' } else { 'non' })"
    if ($script:mpv) { Check ($frameE -eq $frameA) 'Image par image : un second Alt+← recule encore d''exactement une image (mpv)' }
    else { Write-Host "::notice::Image par image : le second Alt+← retrouve exactement la première image : $(if ($frameE -eq $frameA) { 'oui' } else { 'non (recul approché)' })" }
    Write-Host "::notice::Image par image : A=$frameA B=$frameB C=$frameC D=$frameD E=$frameE"
    ((Read-LogFrom $mark) -split "`r?`n" | Where-Object { $_ -match 'image (suivante|précédente)|déplacement à' }) | Select-Object -First 12 | ForEach-Object { Write-Host "     $_" }
    $frameLog = Read-LogFrom $mark
    Check (([regex]::Matches($frameLog, 'image suivante').Count -eq 3) -and ([regex]::Matches($frameLog, 'image précédente').Count -eq 2)) 'Image par image : 3 images suivantes et 2 précédentes demandées au moteur'
    Check (-not ($frameLog -match 'Ouverture : ')) 'Image par image : ni changement ni rechargement du clip'
    Save-Shot '20-image-par-image.png'
    Send-Key ' '; Start-Sleep -Milliseconds 600
    Check (Test-Playing) 'Image par image : Espace relance la lecture (le menu système de Windows n''a pas pris le clavier)'

    # ----- 5 quinquies. Pause près de la fin du clip : le son s'arrête aussitôt et reprend au même endroit -----
    if ($script:mpv) {
        Check (Open-InApp (Join-Path $clips '01 - clip.mp4')) 'Pause près de la fin : clip de 10 s ouvert'
        $inv = [Globalization.CultureInfo]::InvariantCulture
        $syncPattern = 'synchro \(([^)]*)\) : image ([\d.]+) s, son ([\d.]+) s'
        $iteration = 0
        foreach ($remaining in @(5.0, 2.0, 1.0, 0.5)) {
            Wake-Hud
            $goal = 10.0 - $remaining # position de la pause
            $target = $goal - 1.0
            $seekBar = Find-Element 'SeekBar'
            if ($null -eq $seekBar) { Fail 'Pause près de la fin : barre de progression introuvable'; break }
            $mark = Get-LogMark
            $range = $seekBar.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            $range.SetValue($target)
            if ($iteration -gt 0) {
                # Clip terminé : le déplacement par la barre relance la lecture à la position choisie, pas au début.
                $restarted = Wait-Log $mark 'synchro \(reprise\)' 2
                $restart = [regex]::Match((Read-LogFrom $mark), 'synchro \(reprise\) : image ([\d.]+) s')
                $restartAt = if ($restart.Success) { [double]::Parse($restart.Groups[1].Value, $inv) } else { -1 }
                Check ($restarted -and ($restartAt -ge $target - 0.3)) "Après la fin : déplacement à $target s par la barre, lecture reprise à cet endroit ($restartAt s) et non au début"
            }
            $iteration++
            # Pause quand la barre de progression (position du moteur, toutes les 80 ms) atteint le point voulu : le délai
            # entre le déplacement et la reprise varie trop sur le runner pour une attente fixe.
            $deadline = (Get-Date).AddSeconds(3)
            while (((Get-Date) -lt $deadline) -and ($range.Current.Value -lt $goal - 0.1)) { Start-Sleep -Milliseconds 15 }
            $mark = Get-LogMark
            Send-Key ' ' # pause
            Start-Sleep -Milliseconds 900
            $pauseLog = Read-LogFrom $mark
            $entries = [regex]::Matches($pauseLog, $syncPattern)
            $atPause = $entries | Where-Object { $_.Groups[1].Value -eq 'pause' } | Select-Object -First 1
            $later = $entries | Where-Object { $_.Groups[1].Value -like 'pause, 0,5 s*' } | Select-Object -First 1
            if (($null -eq $atPause) -or ($null -eq $later)) {
                Fail "Pause à $remaining s de la fin : positions du son non relevées"
                ($pauseLog -split "`r?`n" | Where-Object { $_ -match 'synchro|fin du fichier|déplacement' }) | Select-Object -First 6 | ForEach-Object { Write-Host "     $_" }
                continue
            }
            $videoAtPause = [double]::Parse($atPause.Groups[2].Value, $inv); $audioAtPause = [double]::Parse($atPause.Groups[3].Value, $inv)
            $audioLater = [double]::Parse($later.Groups[3].Value, $inv); $videoLater = [double]::Parse($later.Groups[2].Value, $inv)
            Write-Host "::notice::Pause à $([math]::Round(10 - $videoAtPause, 2)) s de la fin : son $audioAtPause → $audioLater s en 0,5 s, image $videoAtPause → $videoLater s"
            Check (([math]::Abs($audioLater - $audioAtPause) -le 0.02) -and ([math]::Abs($videoLater - $videoAtPause) -le 0.02)) "Pause à $remaining s de la fin : le son et l'image s'arrêtent aussitôt"
            $mark = Get-LogMark
            Send-Key ' ' # reprise
            Start-Sleep -Milliseconds 300
            $resume = [regex]::Matches((Read-LogFrom $mark), $syncPattern) | Where-Object { $_.Groups[1].Value -eq 'reprise' } | Select-Object -First 1
            $audioResume = if ($resume) { [double]::Parse($resume.Groups[3].Value, $inv) } else { -1 }
            Check (($null -ne $resume) -and ([math]::Abs($audioResume - $audioLater) -le 0.05)) "Pause à $remaining s de la fin : le son reprend au même endroit ($audioLater → $audioResume s)"
            Check (Wait-Log $mark 'fin du fichier' ($remaining + 3)) "Pause à $remaining s de la fin : le clip se termine normalement après la reprise"
            Start-Sleep -Milliseconds 300
        }
        Check (-not ((Read-LogFrom 0) -cmatch '\bERROR\b')) 'Pause près de la fin : aucune erreur'
        [void] (Open-InApp (Join-Path $clips '02 - clip.mp4'))
        Start-Sleep -Seconds 1
    }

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
    $errorTitle = Get-Name 'ErrorTitle'
    Write-Host "::notice::Avant le zoom : HUD affiché = $(Test-Shown 'QuickMenuButton'), message d'erreur = « $errorTitle »"
    $mark = Get-LogMark
    Zoom-At ($script:cx - 250) $script:cy 2
    $crop = Get-LastCrop $mark
    $indicator = Find-Element 'ZoomIndicator'
    Check ($null -ne $crop) 'Zoom : clic droit maintenu + molette vers le haut agrandit l''image (zone visible appliquée par le moteur)'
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
    Check ((-not (Test-Shown 'QuickMenuButton')) -and (-not ((Read-LogFrom $mark) -match $ZoomAny))) 'Zoom : un clic droit simple masque le HUD sans changer le zoom'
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
        Check (Wait-Log $mark $Zoom100 3) 'Mini-carte : le bouton « 100 % » revient à l''image entière'
        Start-Sleep -Milliseconds 400
        Check (-not (Test-Shown 'MiniMapResetButton')) 'Mini-carte : elle disparaît à 100 %'
    }

    # Retour progressif à 100 %, puis impossible de descendre plus bas.
    Wake-Hud
    Zoom-At ($script:cx - 250) $script:cy 2
    Release-Right
    $mark = Get-LogMark
    Zoom-At ($script:cx - 250) $script:cy (-2)
    Check (Wait-Log $mark $Zoom100 3) 'Zoom : molette vers le bas → retour à 100 % (image entière)'
    $mark = Get-LogMark
    [UiTestInput]::Wheel(-120); Start-Sleep -Milliseconds 400
    $indicator = Find-Element 'ZoomIndicator'
    Check ((-not ((Read-LogFrom $mark) -match $ZoomAny)) -and ($null -ne $indicator) -and ($indicator.Current.Name -eq 'Zoom 100 %')) 'Zoom : impossible de descendre sous 100 %'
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
    $edge = Pan-Until { Drag-Middle $script:cx ($script:cy + 60) 0 (-250) } { param($c) ($c.Y + $c.H) -ge 718 } $mark
    Check (($null -ne $edge) -and (($edge.Y + $edge.H) -ge 718) -and (Test-CropSize $edge 2.0 1280 720)) "Zoom : arrêt au bord bas, sans bande ($(Format-Crop $edge))"
    $mark = Get-LogMark
    Drag-Middle $script:cx ($script:cy + 60) 0 (-250)
    Check (-not ((Read-LogFrom $mark) -match $ZoomAny)) 'Zoom : au bord, continuer à tirer ne déplace plus rien'

    # Vitesse pendant le zoom : le zoom ne bouge pas.
    $mark = Get-LogMark
    Send-Key '2'
    [void] (Wait-Log $mark 'vitesse 2x appliquée' 3)
    Send-Key '0'
    [void] (Wait-Log $mark 'vitesse 1x appliquée' 3)
    Check ((-not ((Read-LogFrom $mark) -match $ZoomAny)) -and (Test-Shown 'MiniMapResetButton')) 'Zoom : changer de vitesse garde le zoom et la mini-carte'
    $mark = Get-LogMark
    Send-Key 'z'
    Check (Wait-Log $mark $Zoom100 3) 'Zoom : la touche Z revient à 100 %'

    # Changement de fichier : retour à 100 %.
    Zoom-At $script:cx $script:cy 2
    Release-Right
    Wake-Hud; $mark = Get-LogMark
    Invoke-Element 'NextArrow'
    Check (Wait-Log $mark $ZoomNewFile 10) 'Zoom : le clip suivant s''ouvre à 100 %'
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

    # Zoom en plein écran : l'écran du runner (4:3) laisse des bandes en haut et en bas à 100 % ; à 150 %, l'image les remplit.
    $probe = Get-BandProbe
    $dark = $null
    if ($null -ne $probe) {
        Click-Right ($script:cx - 100) $script:cy; Start-Sleep -Milliseconds 600
        $dark = Get-BrightFraction $probe
        Move-Mouse ($script:cx - 40) ($script:cy + 30); Start-Sleep -Milliseconds 400
    }
    $mark = Get-LogMark
    Zoom-At $script:cx $script:cy 2
    Release-Right
    $crop = Get-LastCrop $mark
    Check (Test-CropSize $crop 1.5 1280 720) "Plein écran : zoom 150 % qui remplit l'écran ($(Format-Crop $crop), attendu $($script:expectedCrop))"
    Check (Test-Shown 'MiniMapResetButton') 'Plein écran : mini-carte affichée'
    Save-Shot '17-plein-ecran-zoom.png'
    if ($null -ne $probe) {
        Click-Right ($script:cx + 100) $script:cy; Start-Sleep -Milliseconds 600
        $bright = Get-BrightFraction $probe
        Write-Host "::notice::Bandes noires en plein écran : part d'image dans la bande de 100 % = $dark ; à 150 % = $bright"
        Check (($dark -lt 0.1) -and ($bright -gt 0.6)) "Plein écran : plus de bandes noires à 150 % (image dans la bande : $dark → $bright)"
        Move-Mouse ($script:cx - 40) ($script:cy + 30); Start-Sleep -Milliseconds 400
    }
    else { Fail 'Plein écran : bande noire attendue à 100 % sur l''écran 4:3 du runner, introuvable' }
    $mark = Get-LogMark
    Send-Key 'z'
    Check (Wait-Log $mark $Zoom100 3) 'Plein écran : touche Z → 100 %'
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
    Check (Wait-Log $mark $Zoom100 3) 'Vidéo verticale : retour à 100 %'

    # ----- 8 bis. Vidéo de téléphone : enregistrée couchée, affichée en portrait -----
    $windowBefore = @($script:vw, $script:vh)
    $mark = Get-LogMark
    Check (Open-InApp $phoneClip) 'Vidéo de téléphone : ouverte'
    $orientation = [regex]::Match((Read-LogFrom $mark), 'orientation (\w+)|rotation (\d+)°').Value
    Write-Host "::notice::Vidéo de téléphone : $orientation"
    Check ($orientation -match 'RightTop|LeftBottom|rotation (90|270)°') "Vidéo de téléphone : enregistrée couchée, reconnue ($orientation)"
    Check (($script:vw -eq $windowBefore[0]) -and ($script:vh -eq $windowBefore[1])) 'Vidéo de téléphone : la fenêtre ne change pas pour une vidéo verticale'
    # Image affichée : portrait (720x1280), centrée ; on vise le centre de son quart haut gauche.
    $imageWidth = $script:vh * 720 / 1280
    $px = [int]($script:vx + ($script:vw - $imageWidth) / 2 + $imageWidth * 0.25)
    $py = [int]($script:vy + $script:vh * 0.3)
    Click-Right ($script:cx + 200) $script:cy; Start-Sleep -Milliseconds 600 # HUD masqué : seule la vidéo est mesurée
    $colorBefore = Get-ColorName (Get-PixelColor $px $py)
    $sideBefore = Get-ColorName (Get-PixelColor ($script:vx + 20) $script:cy)
    Check (($colorBefore -in @('rouge', 'vert', 'bleu', 'jaune')) -and ($sideBefore -eq 'noir')) "Vidéo de téléphone : affichée redressée, bandes latérales normales (visé : $colorBefore, bord : $sideBefore)"
    $mark = Get-LogMark
    Zoom-At $px $py 4
    Release-Right
    $crop = Get-LastCrop $mark
    $colorAfter = Get-ColorName (Get-PixelColor $px $py)
    $topAfter = Get-ColorName (Get-PixelColor $script:cx ($script:vy + 6))
    $sideAfter = Get-ColorName (Get-PixelColor ($script:vx + 20) $script:cy)
    Save-Shot '21-telephone-zoom.png'
    Check ($colorAfter -eq $colorBefore) "Vidéo de téléphone : zoom 200 % sur le point visé, la même zone reste sous le curseur ($colorBefore → $colorAfter)"
    # Partie visible mesurée dans l'image redressée (720x1280).
    Check (Test-CropSize $crop 2.0 720 1280) "Vidéo de téléphone : recadrage à la forme de l'image redressée, ni bande étroite ni déformation ($(Format-Crop $crop), attendu $($script:expectedCrop))"
    Check (($topAfter -ne 'noir') -and ($sideAfter -eq 'noir')) "Vidéo de téléphone : l'image remplit la hauteur, seules les bandes latérales normales restent (haut : $topAfter, bord : $sideAfter)"
    Move-Mouse ($script:cx - 40) ($script:cy + 30); Start-Sleep -Milliseconds 500
    $map = Find-Element 'MiniMapImage'
    if ($null -ne $map) {
        $r = $map.Current.BoundingRectangle
        Check ($r.Height -gt $r.Width) "Vidéo de téléphone : mini-carte en portrait, comme l'image affichée ($([int]$r.Width)x$([int]$r.Height))"
    }
    else { Fail 'Vidéo de téléphone : mini-carte introuvable' }
    $mark = Get-LogMark
    Send-Key 'z'
    Check (Wait-Log $mark $Zoom100 3) 'Vidéo de téléphone : retour à 100 %'

    # ----- 8 ter. Vidéos 21:9 et 4:3 : fenêtre adaptée, zoom 125 à 300 %, quatre coins -----
    foreach ($case in @(@($wideClip, 1680, 720, '21:9'), @($classicClip, 960, 720, '4:3'))) {
        $file = $case[0]; $w = $case[1]; $h = $case[2]; $label = $case[3]
        Check (Open-InApp $file) "$($label) : vidéo ouverte"
        $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
        $mainRect = (Get-MainWindow).Current.BoundingRectangle
        $ratio = $script:vw / $script:vh
        $fits = [math]::Abs($ratio - $w / $h) -lt 0.012
        # Vidéo trop haute pour l'écran à cette largeur : fenêtre à la hauteur maximale, bandes latérales inévitables.
        $limited = ($mainRect.Height -ge $work.Height - 2) -and ($ratio -gt $w / $h)
        Check ($fits -or $limited) "$($label) : zone vidéo adaptée à la vidéo ($($script:vw)x$($script:vh)$(if ($limited) { ', hauteur limitée par l''écran' }))"
        Check (($mainRect.Top -ge $work.Top - 1) -and ($mainRect.Bottom -le $work.Bottom + 1)) "$($label) : la fenêtre reste dans l'écran"
        foreach ($level in @(@(1, 1.25), @(2, 1.5), @(4, 2.0), @(6, 3.0))) {
            Send-Key 'z'; Start-Sleep -Milliseconds 300
            $mark = Get-LogMark
            Zoom-At $script:cx $script:cy $level[0]
            Release-Right
            $crop = Get-LastCrop $mark
            Check (Test-CropSize $crop $level[1] $w $h) "$($label) : zoom $([int]($level[1] * 100)) % sans bande parasite ($(Format-Crop $crop), attendu $($script:expectedCrop))"
        }
        Send-Key 'z'; Start-Sleep -Milliseconds 300
        Zoom-At $script:cx $script:cy 4
        Release-Right
        $corners = @(
            @('haut gauche', 150, 150, { param($c) ($c.X -eq 0) -and ($c.Y -eq 0) }),
            @('bas droit', -150, -150, { param($c) (($c.X + $c.W) -ge $w - 1) -and (($c.Y + $c.H) -ge $h - 1) }),
            @('haut droit', -150, 150, { param($c) (($c.X + $c.W) -ge $w - 1) -and ($c.Y -eq 0) }),
            @('bas gauche', 150, -150, { param($c) ($c.X -eq 0) -and (($c.Y + $c.H) -ge $h - 1) }))
        foreach ($corner in $corners) {
            $dx = $corner[1]; $dy = $corner[2]
            $mark = Get-LogMark
            $edge = Pan-Until { Drag-Middle $script:cx $script:cy $dx $dy } $corner[3] $mark
            Check (($null -ne $edge) -and (& $corner[3] $edge) -and (Test-CropSize $edge 2.0 $w $h)) "$($label) : coin $($corner[0]) atteint à 200 %, sans bande ($(Format-Crop $edge))"
        }
        $mark = Get-LogMark
        Send-Key 'z'
        Check (Wait-Log $mark $Zoom100 3) "$($label) : retour à 100 %"
    }

    # ----- 8 quater. Premier plan : un clic sur la vidéo ramène Ultimate Player devant une autre fenêtre -----
    Update-View
    $mainHandle = [IntPtr] (Get-MainWindow).Current.NativeWindowHandle
    $other = New-Object System.Windows.Forms.Form
    $other.Text = 'Autre fenêtre'
    $other.StartPosition = 'Manual'
    $other.Bounds = New-Object System.Drawing.Rectangle($script:vx, $script:vy, [int]($script:vw / 2), $script:vh)
    $other.BackColor = [System.Drawing.Color]::DarkSlateGray
    try {
        $other.Show(); $other.Activate(); [void] [UiTestInput]::SetForegroundWindow($other.Handle)
        for ($i = 0; $i -lt 10; $i++) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50 }
        $leftX = [int]($script:vx + $script:vw / 4)
        Check ([UiTestInput]::ProcessAt($leftX, $script:cy) -eq $PID) 'Premier plan : une autre fenêtre est devant Ultimate Player'
        Click-Left ([int]($script:vx + $script:vw * 0.8)) $script:cy
        for ($i = 0; $i -lt 16; $i++) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50 }
        Check ([UiTestInput]::GetForegroundWindow() -eq $mainHandle) 'Premier plan : un clic sur la vidéo active Ultimate Player'
        Check ([UiTestInput]::ProcessAt($leftX, $script:cy) -eq $script:app.Id) 'Premier plan : Ultimate Player repasse devant l''autre fenêtre'
        Check ((([UiTestInput]::GetWindowLong($mainHandle, -20)) -band 0x8) -eq 0) 'Premier plan : sans « toujours au premier plan »'
        $other.Activate(); [void] [UiTestInput]::SetForegroundWindow($other.Handle)
        for ($i = 0; $i -lt 10; $i++) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50 }
        Check ([UiTestInput]::ProcessAt($leftX, $script:cy) -eq $PID) 'Premier plan : une autre fenêtre peut de nouveau passer devant'
        Save-Shot '22-premier-plan.png'
    }
    finally { $other.Close(); $other.Dispose() }
    Start-Sleep -Milliseconds 400
    if (-not (Test-Playing)) { Send-Key ' '; Start-Sleep -Milliseconds 400 } # le clic d'activation a aussi mis en pause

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

    # ----- 10 bis. Mises à jour (réglages, sous « À propos ») : vraie requête à GitHub, essai à blanc -----
    Check (($null -ne (Find-Element 'CheckUpdatesButton')) -and ($null -ne (Find-Element 'UpdateStatus'))) 'Mises à jour : section présente dans les réglages, avec « Vérifier les mises à jour »'
    $mark = Get-LogMark
    Invoke-Element 'CheckUpdatesButton'
    $status = ''
    for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 500; $status = Get-Name 'UpdateStatus'; if ($status -and $status -notlike 'Recherche en cours*') { break } }
    Write-Host "::notice::Mises à jour : « $status »"
    $ciBuild = (Read-LogFrom 0) -match "Démarrage d'Ultimate Player 0\.0\.0-"
    if ($status -like 'Erreur de connexion*') {
        Write-Host '::warning::Mises à jour : GitHub injoignable depuis le runner, vérification non concluante.'
    }
    elseif ($ciBuild) {
        # Version de CI (0.0.0-ci.N) : toute version publiée est plus récente.
        Check ($status -like 'Mise à jour disponible : version *') "Mises à jour : nouvelle version trouvée ($status)"
        Check ($null -ne (Find-Element 'InstallUpdateButton')) 'Mises à jour : bouton « Mettre à jour maintenant » affiché'
        $mark = Get-LogMark
        Invoke-Element 'InstallUpdateButton'
        $verified = Wait-Log $mark 'téléchargé et vérifié \(SHA-256 [0-9a-f]{64}\)' 180
        $dry = Wait-Log $mark 'essai à blanc, installateur .* vérifié, non lancé' 10
        $status = Get-Name 'UpdateStatus'
        Write-Host "::notice::Mises à jour : « $status »"
        Check ($verified -and $dry) 'Mises à jour : installateur publié téléchargé, taille et empreinte SHA-256 vérifiées (installation non lancée : essai à blanc)'
        Check ($status -like 'Préparation de l''installation*') "Mises à jour : état affiché ($status)"
    }
    else {
        Check (($status -like '*déjà à jour*') -or ($status -like 'Mise à jour disponible*')) "Mises à jour : réponse claire ($status)"
    }
    Save-Shot '23-mises-a-jour.png'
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
