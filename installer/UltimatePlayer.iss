; Installateur UltimatePlayer (Inno Setup 6).
; Installation par utilisateur, sans droits administrateur, dans %LOCALAPPDATA%\Programs\UltimatePlayer.
; Compilation : iscc /DAppVersion=1.2.3 /DPublishDir=<dossier publié> /DOutputDir=<sortie> installer\UltimatePlayer.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif
#ifndef NumericVersion
  #define NumericVersion "0.0.0.0"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
AppId={{6F1D3C2A-8B4E-4F7A-9C21-5D0E8A7B3F64}
AppName=UltimatePlayer
AppVersion={#AppVersion}
AppVerName=UltimatePlayer {#AppVersion}
AppPublisher=Ultimate Player
VersionInfoVersion={#NumericVersion}
DefaultDirName={autopf}\UltimatePlayer
DefaultGroupName=UltimatePlayer
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
ChangesAssociations=yes
UninstallDisplayIcon={app}\UltimatePlayer.exe
UninstallDisplayName=UltimatePlayer
SetupIconFile=..\src\UltimatePlayer.App\Assets\UltimatePlayer.ico
OutputDir={#OutputDir}
OutputBaseFilename=UltimatePlayer-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; GroupDescription: "Raccourcis :"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\UltimatePlayer"; Filename: "{app}\UltimatePlayer.exe"
Name: "{autodesktop}\UltimatePlayer"; Filename: "{app}\UltimatePlayer.exe"; Tasks: desktopicon

[Registry]
; Toutes les clés sont dans HKCU (HKA en installation par utilisateur). Windows interdit à une application de se
; déclarer lecteur par défaut : l'utilisateur choisit UltimatePlayer dans Paramètres > Applications par défaut.
; ----- ProgID (un par catégorie) -----
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Video"; ValueType: string; ValueName: ""; ValueData: "Vidéo (UltimatePlayer)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Video\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"",0"
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Video\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "UltimatePlayer"
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Video\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"" ""%1"""
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Animation"; ValueType: string; ValueName: ""; ValueData: "Animation GIF (UltimatePlayer)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Animation\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"",0"
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Animation\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "UltimatePlayer"
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Animation\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"" ""%1"""
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Audio"; ValueType: string; ValueName: ""; ValueData: "Audio (UltimatePlayer)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Audio\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"",0"
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Audio\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "UltimatePlayer"
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Audio\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"" ""%1"""
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Image"; ValueType: string; ValueName: ""; ValueData: "Image (UltimatePlayer)"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Image\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"",0"
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Image\shell\open"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "UltimatePlayer"
Root: HKA; Subkey: "Software\Classes\UltimatePlayer.Image\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"" ""%1"""

; ----- Application (liste « Ouvrir avec ») -----
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "UltimatePlayer"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\UltimatePlayer.exe"" ""%1"""

; ----- Capabilities + RegisteredApplications (Paramètres > Applications par défaut) -----
Root: HKA; Subkey: "Software\UltimatePlayer"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "UltimatePlayer"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Lecteur vidéo, audio et photo rapide pour un usage personnel."
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "UltimatePlayer"; ValueData: "Software\UltimatePlayer\Capabilities"; Flags: uninsdeletevalue

; ----- Extensions : « Ouvrir avec », types pris en charge, Capabilities -----
Root: HKA; Subkey: "Software\Classes\.avi\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".avi"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".avi"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.flv\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".flv"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".flv"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.m4v\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".m4v"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".m4v"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.mkv\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".mkv"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mkv"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.mov\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".mov"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mov"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.mp4\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".mp4"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mp4"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.mpeg\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".mpeg"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mpeg"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.mpg\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".mpg"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mpg"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.ts\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".ts"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".ts"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.webm\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".webm"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".webm"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.wmv\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Video"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".wmv"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".wmv"; ValueData: "UltimatePlayer.Video"
Root: HKA; Subkey: "Software\Classes\.gif\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Animation"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".gif"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".gif"; ValueData: "UltimatePlayer.Animation"
Root: HKA; Subkey: "Software\Classes\.aac\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".aac"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".aac"; ValueData: "UltimatePlayer.Audio"
Root: HKA; Subkey: "Software\Classes\.flac\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".flac"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".flac"; ValueData: "UltimatePlayer.Audio"
Root: HKA; Subkey: "Software\Classes\.m4a\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".m4a"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".m4a"; ValueData: "UltimatePlayer.Audio"
Root: HKA; Subkey: "Software\Classes\.mp3\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".mp3"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mp3"; ValueData: "UltimatePlayer.Audio"
Root: HKA; Subkey: "Software\Classes\.ogg\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".ogg"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".ogg"; ValueData: "UltimatePlayer.Audio"
Root: HKA; Subkey: "Software\Classes\.opus\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".opus"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".opus"; ValueData: "UltimatePlayer.Audio"
Root: HKA; Subkey: "Software\Classes\.wav\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".wav"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".wav"; ValueData: "UltimatePlayer.Audio"
Root: HKA; Subkey: "Software\Classes\.wma\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".wma"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".wma"; ValueData: "UltimatePlayer.Audio"
Root: HKA; Subkey: "Software\Classes\.avif\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".avif"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".avif"; ValueData: "UltimatePlayer.Image"
Root: HKA; Subkey: "Software\Classes\.bmp\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".bmp"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".bmp"; ValueData: "UltimatePlayer.Image"
Root: HKA; Subkey: "Software\Classes\.heic\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".heic"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".heic"; ValueData: "UltimatePlayer.Image"
Root: HKA; Subkey: "Software\Classes\.jpeg\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".jpeg"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jpeg"; ValueData: "UltimatePlayer.Image"
Root: HKA; Subkey: "Software\Classes\.jpg\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".jpg"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".jpg"; ValueData: "UltimatePlayer.Image"
Root: HKA; Subkey: "Software\Classes\.png\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".png"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".png"; ValueData: "UltimatePlayer.Image"
Root: HKA; Subkey: "Software\Classes\.tif\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".tif"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tif"; ValueData: "UltimatePlayer.Image"
Root: HKA; Subkey: "Software\Classes\.tiff\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".tiff"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tiff"; ValueData: "UltimatePlayer.Image"
Root: HKA; Subkey: "Software\Classes\.webp\OpenWithProgids"; ValueType: string; ValueName: "UltimatePlayer.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\Applications\UltimatePlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".webp"; ValueData: ""
Root: HKA; Subkey: "Software\UltimatePlayer\Capabilities\FileAssociations"; ValueType: string; ValueName: ".webp"; ValueData: "UltimatePlayer.Image"

[Run]
Filename: "{app}\UltimatePlayer.exe"; Description: "Lancer UltimatePlayer"; Flags: nowait postinstall skipifsilent unchecked

; Désinstallation : les réglages (%APPDATA%\UltimatePlayer) et les journaux (%LOCALAPPDATA%\UltimatePlayer) sont conservés.
