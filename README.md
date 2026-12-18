# Ultimate Player

[![CI](https://github.com/ZFran6co/UltimatePlayer/actions/workflows/ci.yml/badge.svg)](https://github.com/ZFran6co/UltimatePlayer/actions/workflows/ci.yml)

Lecteur vidéo, audio et photo pour Windows 10 et 11 (64 bits), à usage personnel. On l'ouvre sur un fichier depuis l'Explorateur, puis on parcourt tous les autres fichiers du dossier avec les flèches du clavier. Il ajoute la vitesse de lecture, le passage en 2x quand on maintient le clic, et un découpage intégré (Cut).

> **État du projet (v0.4).** Le code de toutes les fonctions du cahier des charges et des versions 0.2 à 0.4 est écrit, sauf la mise à jour depuis le dépôt (lot 2). 287 tests automatiques passent sous Linux et dans la CI Windows, ainsi qu'un test d'interface Windows qui pilote réellement l'application (194 vérifications). Limites connues : court silence au retour de x2 à x1, recul image par image approché (voir [docs/STATUT.md](docs/STATUT.md)). L'interface **n'a pas encore été validée à la main sous Windows** : voir [docs/STATUT.md](docs/STATUT.md) pour le statut de chaque fonction et [docs/TESTS_MANUELS.md](docs/TESTS_MANUELS.md) pour la checklist à dérouler.

## Installation

1. Ouvrir la page **Releases** du dépôt.
2. Télécharger `UltimatePlayer-Setup-x.y.z.exe`, puis le lancer. L'installation se fait pour l'utilisateur courant, sans droits administrateur, dans `%LOCALAPPDATA%\Programs\UltimatePlayer`, avec un raccourci dans le menu Démarrer.
3. **SmartScreen** : l'installateur n'est pas signé. Au premier lancement, Windows peut afficher « Windows a protégé votre ordinateur » : cliquer sur **Informations complémentaires**, puis **Exécuter quand même**.
4. Pour en faire le lecteur par défaut : roue dentée, **Tous les réglages**, section **Lecteur par défaut**, bouton **Définir Ultimate Player comme lecteur par défaut**. Ultimate Player prépare ses associations, ouvre la page Windows des applications par défaut (sur sa propre page sous Windows 11), puis affiche ce que Windows a réellement retenu. Windows ne permet à aucune application de se déclarer lecteur par défaut toute seule : la confirmation se fait dans cette page, avec le bouton « Définir par défaut » s'il est proposé, sinon type par type.

**Version portable** : `UltimatePlayer-x.y.z-portable-x64.zip`, à décompresser n'importe où. Elle fonctionne de la même façon. Elle n'installe aucune association ; le bouton **Définir Ultimate Player comme lecteur par défaut** les crée pour le dossier où elle se trouve (à refaire si on la déplace).

**Vérification** : `SHA256SUMS.txt`, publié avec chaque version, donne l'empreinte de chaque fichier (`Get-FileHash <fichier> -Algorithm SHA256` dans PowerShell).

**Désinstallation** : Paramètres Windows, Applications. Les réglages (`%APPDATA%\UltimatePlayer`) et les journaux (`%LOCALAPPDATA%\UltimatePlayer\logs`) sont conservés.

## Utilisation

- **Ouvrir** : double-clic sur une vidéo, un son ou une photo dans l'Explorateur, « Ouvrir avec », ou glisser-déposer dans la fenêtre. Un seul UltimatePlayer est ouvert à la fois : un nouveau fichier s'ouvre dans la fenêtre existante, qui passe au premier plan.
- **Liste du dossier** : l'ouverture d'un fichier crée une liste temporaire des vidéos, sons et photos du même dossier, sans les sous-dossiers ni les fichiers temporaires (`.tmp`, `.part`, `.crdownload`). Ordre : nom naturel, comme l'Explorateur (`clip_2` avant `clip_10`), ou date de modification. La liste suit le dossier en direct : fichiers ajoutés, renommés ou supprimés.
- **Contrôles** : ils apparaissent quand on bouge la souris et disparaissent après 3 s (2, 3 ou 5 s au choix). Ils restent affichés en pause, au survol et quand un menu est ouvert. Disposition inspirée de Films et TV : temps écoulé et durée de part et d'autre de la barre de progression ; en dessous, à gauche le volume (haut-parleur pour couper le son, barre de 0 à 100 % et pourcentage), au centre précédent, −10 s, lecture / pause (le bouton rond), +30 s et suivant, à droite le bouton de vitesse (« x1 »), la roue dentée des paramètres et le plein écran. Un clic ailleurs ferme le menu ouvert. **Clic droit** sur la vidéo : tout disparaît (contrôles, flèches, badges, mini-carte) jusqu'au prochain vrai mouvement de souris ; la lecture continue.
- **Plein écran** : amener la souris tout en haut de l'écran fait apparaître, par-dessus la vidéo, une barre avec le nom du clip et les boutons Réduire, Quitter le plein écran et Fermer. Elle disparaît peu après qu'on s'en éloigne ; la vidéo ne bouge pas et continue de jouer. En mode fenêtré, la barre de titre de Windows reste inchangée.
- **Fenêtre** : en mode fenêtré, la hauteur de la fenêtre suit la forme des vidéos horizontales (16:9, 21:9, 4:3…), à largeur constante : l'image occupe toute la largeur, sans bandes noires sur les côtés, sans être étirée ni rognée. Une vidéo verticale ne change pas la fenêtre. Réglable : Tous les réglages, Apparence, « Adapter la fenêtre à la forme de la vidéo ». Un clic n'importe où sur la vidéo ramène Ultimate Player au premier plan, comme toute fenêtre Windows.
- **Flèches latérales** : à gauche et à droite de la vidéo, fichier précédent et suivant ; elles passent au bleu au survol et suivent l'affichage des contrôles.
- **Maintien du clic** : maintenir le clic gauche sur la vidéo sans bouger passe en 2x. Le relâchement rétablit la vitesse précédente. Un clic court met en pause ou relance, un double-clic bascule le plein écran.
- **Glissement** : maintenir le clic gauche et glisser franchement vers la droite ouvre le fichier suivant, vers la gauche le précédent (une fois par geste). Un glissement qui commence avant le 2x ne déclenche ni pause ni 2x.
- **Vitesse** : bouton « x1 » en bas à droite, qui affiche toujours la vitesse réellement appliquée (« x2 » pendant un maintien du clic). Un clic ouvre le menu, en trois familles : ralenti (0,25x, 0,5x, 0,75x), vitesse normale (1x) et lecture accélérée (1,25x, 1,5x, 1,75x, 2x, 2,5x, 3x et 4x), la vitesse en cours cochée ; le choix s'applique aussitôt et ferme le menu. Aussi : touches 0 / 1 / 2 / 3, roue dentée, Vitesse. Le son garde sa hauteur et continue sans coupure : la vitesse change au fil de l'eau, sans relancer le son ni toucher à la position de lecture (moteur mpv, voir [docs/DECODAGE.md](docs/DECODAGE.md)). La pause arrête le son aussitôt, même à la toute fin d'un clip. La vitesse choisie vaut pour la session et revient à 1x au lancement suivant.
- **Zoom de la vidéo** : placer le curseur sur le détail voulu, **maintenir le clic droit et tourner la molette** vers le haut ; l'image s'agrandit autour du curseur, et le point visé reste sous la souris. Molette vers le bas pour revenir, jamais sous 100 %. Paliers : 100, 125, 150, 175, 200, 250, 300, 400, 500, 600 et 800 %, avec un petit indicateur temporaire. L'image agrandie remplit toute la zone d'affichage dès qu'elle la dépasse : plus de bandes noires parasites, sans déformation, pour les vidéos horizontales, verticales et celles des téléphones enregistrées couchées (orientation lue dans le fichier). Les bandes dues au ratio de la vidéo restent quand l'image est plus petite que la zone. Pour se déplacer dans l'image zoomée : maintenir le bouton central (ou le clic gauche) et glisser ; tout le contenu est accessible et le mouvement s'arrête aux bords de l'image. Une **mini-carte** apparaît en bas à droite au-dessus de 100 % : l'image entière en miniature et un rectangle bleu pour la partie visible ; un clic dessus y amène la vue, glisser le rectangle la déplace, et son bouton « 100 % » revient à l'image entière. La touche Z (ou Échap, quand il n'y a rien d'autre à fermer) revient aussi à 100 %, et chaque nouveau fichier s'ouvre à 100 %. Le zoom agrandit l'image entière dans la zone d'affichage et la déplace, comme le zoom d'un stream Discord : le moteur mpv ne dessine que la partie visible, quel que soit le décodage (matériel ou logiciel) ; le fichier n'est jamais modifié.
- **Image par image** : Alt+→ avance d'exactement une image, Alt+← recule d'exactement une image (moteur mpv ; avec le moteur de secours LibVLC, le recul n'est qu'approché). La lecture se met en pause au premier appui et ne reprend qu'avec Espace ou un clic ; la touche maintenue répète le pas.
- **Photos** : ajustées à la fenêtre, zoom à la molette (centré sur le curseur) de 10 % à 800 %, double-clic pour basculer entre l'ajustement et 100 %, glisser pour se déplacer, rotation visuelle (le fichier n'est jamais modifié).
- **Mises à jour** : roue dentée, Tous les réglages, tout en bas sous « À propos » : **Vérifier les mises à jour**, puis **Mettre à jour maintenant** si une version plus récente est publiée. L'installateur est téléchargé depuis les releases GitHub du projet, sa taille et son empreinte SHA-256 sont vérifiées avant tout lancement, puis il installe la nouvelle version par-dessus l'ancienne (réglages conservés) et relance Ultimate Player. Rien n'est vérifié sans votre clic. Version portable : la page de la version s'ouvre pour télécharger la nouvelle archive.
- **Moteur de lecture** : mpv par défaut ; LibVLC en secours (Tous les réglages, Décodage, au lancement suivant ; utilisé automatiquement si mpv manque).
- **Cut** : roue dentée, **Découper (Cut)** ; la croix du panneau le referme sans arrêter la vidéo. Choisir le début et la fin (poignées, touches I et O, ou champs `h:mm:ss.mmm`), le mode **Rapide** (copie sans perte, début aligné sur l'image clé précédente) ou **Précis** (réencodage H.264, à l'image près), puis **Exporter le clip**. Le clip est écrit à côté de l'original (`nom_cut.mp4`, puis `nom_cut_2.mp4`, etc.). Aucun fichier n'est jamais écrasé.
- **Suppression de l'original** : uniquement proposée après un Cut réussi et vérifié, avec « Non, conserver les deux fichiers » comme choix par défaut. La suppression est définitive (sans passer par la Corbeille). Aucune autre action de l'application ne supprime de fichier.

### Raccourcis clavier

| Touche | Action |
|---|---|
| Espace | Lecture / pause |
| → / ← | Fichier suivant / précédent |
| Maj + → / ← | +10 s / −10 s |
| Alt + → / ← | Image suivante / précédente (exactes avec mpv) ; met en pause |
| ↑ / ↓ | Volume +5 % / −5 % |
| F | Plein écran |
| Échap | Quitte le plein écran ; sinon ferme le menu, les réglages ou le Cut ; sinon remet le zoom de la vidéo à 100 % |
| M | Couper / rétablir le son |
| 0 / 1 / 2 / 3 | Vitesse 1x / 1,5x / 2x / 3x (avec ou sans Maj, pour les claviers AZERTY) |
| R | Boucle du clip ; rotation horaire en mode photo |
| + / − | Zoom avant / arrière (photos) |
| I / O | Début / fin du Cut à la position actuelle (mode Cut) |
| Z | Zoom de la vidéo à 100 % ; photo ajustée à la fenêtre |

Les raccourcis sont désactivés pendant la saisie dans un champ (temps du Cut). Aucune touche ne supprime de fichier.

### Souris

| Geste sur la vidéo | Action |
|---|---|
| Clic | Lecture / pause |
| Double-clic | Plein écran |
| Maintien sans bouger | 2x tant que le bouton est enfoncé |
| Maintien et glissement vers la droite / la gauche | Fichier suivant / précédent (vidéo à 100 %) |
| Maintien et glissement, vidéo zoomée | Déplace l'image zoomée |
| Clic droit | Masque tout le HUD jusqu'au prochain mouvement |
| Clic droit maintenu + molette | Zoom de la vidéo autour du curseur (100 % à 800 %) |
| Bouton central maintenu + glissement | Déplace l'image zoomée (vidéo ou photo) |
| Clic ou glissement sur la mini-carte | Déplace la vue de la vidéo zoomée |
| Souris tout en haut de l'écran (plein écran) | Barre de fenêtre : Réduire, Quitter le plein écran, Fermer |
| Molette | Zoom (photos) |

### Formats

Extensions reconnues : vidéo `.mp4 .mkv .avi .mov .wmv .webm .flv .mpg .mpeg .ts .m4v .mts .m2ts .3gp .vob .ogv .asf`, animation `.gif`, audio `.mp3 .m4a .aac .flac .wav .ogg .opus .wma`, image `.jpg .jpeg .png .webp .bmp .tif .tiff .avif .heic`. Le Cut s'applique aux conteneurs couverts par ses tests : `.mp4 .mkv .avi .mov .wmv .webm .flv .mpg .mpeg .ts .m4v`.

Reconnaître une extension ne veut pas dire qu'elle est compatible : un format n'est déclaré compatible qu'après un décodage réel. Depuis la v0.2, le test d'interface de la CI ouvre un échantillon de chacun des 17 conteneurs vidéo dans l'application publiée, sous Windows, et vérifie que le moteur de lecture (mpv) affiche la première image. Chaque conteneur n'est testé qu'avec un seul codec (par exemple H.264/AAC en MP4, VP9/Opus en WebM, MPEG-2 en VOB, Theora/Vorbis en OGV) : un fichier qui utilise un autre codec reste à essayer. AVIF et HEIC nécessitent les extensions d'images de Windows ; sans elles, l'application affiche « Format non pris en charge sur cet ordinateur ».

### Fichiers écrits par l'application

| Emplacement | Contenu |
|---|---|
| `%APPDATA%\UltimatePlayer\settings.json` | Réglages (un fichier illisible est copié en `settings.json.bak`, puis les valeurs par défaut sont restaurées) |
| `%LOCALAPPDATA%\UltimatePlayer\logs\` | Journal, 5 fichiers de 1 Mo au plus. Le chemin de chaque fichier y est écrit avant son ouverture |
| Dossier du clip | Clip découpé (`_cut`), et pendant l'export un temporaire `nom_cut.tmp.ext`, supprimé en cas d'échec ou d'annulation |

## Compilation

Prérequis : SDK .NET 10 (`global.json`), Windows 10/11 x64 pour exécuter l'application. Les projets Windows compilent aussi sous Linux (`EnableWindowsTargeting`), ce qui permet de lancer les tests de `Core` partout.

```powershell
pwsh build/fetch-tools.ps1
```

Récupère FFmpeg 7.1.1 (build GPL « essentials » de gyan.dev, miroir GitHub) et libmpv (compilation LGPL de zhongfly/mpv-winbuild, épinglée par son nom et son empreinte) dans `tools\` après vérification de leur empreinte SHA-256. Les binaires FFmpeg, libmpv et LibVLC ne sont jamais commités. La source de libmpv ne garde ses fichiers que 30 jours : si la compilation épinglée a disparu, la plus récente compilation LGPL est prise et la CI le signale en avertissement, avec son nom et son empreinte, pour mettre à jour l'épinglage. LibVLC 3.0.24 vient du paquet NuGet `VideoLAN.LibVLC.Windows`, dont la version et l'empreinte sont figées dans `packages.lock.json`.

```powershell
dotnet build UltimatePlayer.sln -c Release
```

```powershell
dotnet test src/UltimatePlayer.Tests
```

Les tests du Cut ont besoin de `ffmpeg` et `ffprobe` : `tools\` du dépôt, la variable `ULTIMATEPLAYER_TOOLS`, ou le `PATH` (sous Linux : `sudo apt-get install ffmpeg`).

```powershell
dotnet publish src/UltimatePlayer.App -c Release -r win-x64 --self-contained -o artifacts/publish
```

Publication autonome (runtime .NET embarqué, ReadyToRun). L'installateur se compile avec Inno Setup 6 :

```powershell
iscc /DAppVersion=1.0.0 /DNumericVersion=1.0.0.0 /DPublishDir=$PWD\artifacts\publish /DOutputDir=$PWD\artifacts\dist installer\UltimatePlayer.iss
```

### Intégration continue et versions

`.github/workflows/ci.yml` s'exécute à chaque push sur `main` ou `claude/**`, sur les pull requests et à la demande :

- tests de `Core` sous Linux (avec le FFmpeg d'Ubuntu) ;
- sous `windows-latest` : FFmpeg figé, compilation, tests avec le vrai FFmpeg, publication, **test de fumée** de l'application (lancement sur une vidéo générée, seconde instance avec une photo, captures d'écran et journal en artefact), installateur, archive portable et `SHA256SUMS.txt`.

**Publier une version** : sur GitHub, Releases, **Draft a new release**, nouvelle étiquette `vX.Y.Z` sur la bonne branche, **Publish release** (pas « Save draft »). La publication lance la même chaîne, puis la CI complète la release avec l'installateur, l'archive portable, les empreintes et les notes (section correspondante de [CHANGELOG.md](CHANGELOG.md)) ; compter environ 25 minutes. La version de l'application vient de l'étiquette. Une étiquette poussée seule (sans release) ne publie rien ; pour relancer une publication, Actions, **CI**, **Run workflow**, en choisissant l'étiquette.

**Publier par Claude** (`.github/workflows/claude.yml`) : écrire `@claude publie la version 0.3.0` dans un ticket du dépôt. Claude Code s'exécute alors dans GitHub Actions et suit la procédure de [CLAUDE.md](CLAUDE.md) : il vérifie le numéro et la section du CHANGELOG, crée la release, lance la CI si besoin et répond dans le ticket. Il n'écoute que les personnes qui ont un accès en écriture au dépôt. Mise en place, une seule fois :
1. Vérifier que l'application GitHub « Claude » est installée sur le dépôt (`github.com/apps/claude`, Configure).
2. Créer **un** secret dans Paramètres du dépôt > Secrets and variables > Actions : soit `CLAUDE_CODE_OAUTH_TOKEN` (abonnement Claude Pro ou Max : jeton donné par `claude setup-token` dans Claude Code), soit `ANTHROPIC_API_KEY` (clé de la Claude Console, facturée à l'usage).

Sur un dépôt privé, les Actions consomment le quota gratuit mensuel (minutes Windows comptées double) ; elles sont gratuites sur un dépôt public.

## Architecture

| Projet | Rôle |
|---|---|
| `UltimatePlayer.Core` | Logique sans interface, testée : liste et tri, suivi du dossier, maintien 2x, navigation, réglages, journal, Cut (FFmpeg) et suppression |
| `UltimatePlayer.Media` | Moteurs de lecture `IMediaEngine` : mpv (`Mpv/MpvEngine`, par défaut) et LibVLC (secours), chacun sur un thread dédié ; chargement et préchargement des photos (WIC, SkiaSharp pour WebP) |
| `UltimatePlayer.Windows` | Instance unique (canal nommé), associations de fichiers, barre de titre sombre, veille de l'écran |
| `UltimatePlayer.App` | Application WPF (MVVM) : fenêtre vidéo, fenêtre transparente des contrôles, menus, réglages, Cut |
| `UltimatePlayer.Tests` | Tests xUnit de niveau A |

La vidéo est rendue par le moteur (mpv ou LibVLC) dans une fenêtre native, sur laquelle WPF ne peut pas dessiner. Les contrôles sont donc dans une fenêtre transparente qui appartient à la fenêtre principale et reste alignée sur sa zone cliente. Elle reçoit toute la souris de la zone vidéo sans prendre le clavier.

Plus de détails : [docs/DECODAGE.md](docs/DECODAGE.md) (moteurs mpv et LibVLC, causes des défauts audio de LibVLC, diagnostic), [docs/STATUT.md](docs/STATUT.md) (statut des fonctions, hypothèses).

## Licences

Ultimate Player utilise libmpv (compilation LGPL), LibVLC (LGPL 2.1+), LibVLCSharp (LGPL 2.1+), FFmpeg (build GPL v3, exécutable séparé dans `tools\`, licence dans `tools\FFmpeg-LICENSE.txt`), SkiaSharp (MIT) et CommunityToolkit.Mvvm (MIT). Versions exactes et adresses de leur code source : [LICENCES-TIERCES.txt](LICENCES-TIERCES.txt), aussi livré avec l'application.
