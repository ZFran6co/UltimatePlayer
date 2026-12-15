# Décodage (LibVLC)

## Configuration actuelle

LibVLC 3.0.24 (paquet NuGet `VideoLAN.LibVLC.Windows`, bibliothèques x64 seulement), piloté par LibVLCSharp 3.10.2.

LibVLC et son lecteur sont créés **une seule fois**, sur un thread dédié, dès le démarrage, pendant que la fenêtre s'affiche. Toutes les commandes (ouvrir, lire, déplacer, arrêter) passent par ce thread : l'interface ne se bloque jamais, même si l'arrêt du média précédent prend du temps. Le lecteur est réutilisé d'un fichier à l'autre ; le suivant et le précédent sont préparés à l'avance (métadonnées lues, lecture non démarrée).

Options globales (`LibVlcEngine.BaseOptions`) :

| Option | Raison |
|---|---|
| `--no-osd`, `--no-video-title-show`, `--no-snapshot-preview` | Aucun texte de LibVLC sur la vidéo : l'interface est celle d'UltimatePlayer |
| `--no-spu` | Pas de sous-titres affichés automatiquement |
| `--no-stats`, `--no-lua`, `--no-media-library` | Démarrage plus rapide, rien d'inutile chargé |
| `--aout=mmdevice,directsound,any` | Sortie audio Windows standard, avec repli |
| `--quiet` | Journal de LibVLC désactivé (voir Diagnostic) |

Souris et clavier de LibVLC sont désactivés : tout passe par WPF. La vitesse de lecture utilise le filtre audio par défaut de LibVLC (scaletempo), qui garde la hauteur du son.

Options par média :

| Cas | Options |
|---|---|
| Décodage Auto (défaut) | Accélération matérielle activée (`EnableHardwareDecoding`) |
| Décodage Logiciel (réglage, ou bouton « Réessayer en décodage logiciel ») | `:avcodec-hw=none` |
| GIF animé | `:demux=avformat`, `:input-repeat=65535` (boucle sans réouverture) |
| Reprise après erreur | `:start-time=<s>` (une seconde avant la position atteinte) |

## Clips NVIDIA ShadowPlay

**À faire.** Le cahier des charges prévoit de régler les options de tolérance de LibVLC sur 3 à 5 clips problématiques. Ces clips n'ont pas encore été fournis : aucune option spécifique n'est appliquée pour l'instant.

Méthode prévue, sans recompiler :

1. Activer le journal de LibVLC : lancer UltimatePlayer avec la variable d'environnement `ULTIMATEPLAYER_VLC_LOG=1` (avertissements et erreurs de LibVLC copiés dans le journal, 40 lignes par fichier au plus).

   ```powershell
   $env:ULTIMATEPLAYER_VLC_LOG = '1'; & "$env:LOCALAPPDATA\Programs\UltimatePlayer\UltimatePlayer.exe" "D:\Clips\clip.mp4"
   ```

2. Essayer des options par fichier dans `%APPDATA%\UltimatePlayer\settings.json`, réglage caché `advancedLibVlcOptions` (appliqué à chaque ouverture), par exemple :

   ```json
   "advancedLibVlcOptions": [ ":avcodec-skip-loop-filter=0", ":file-caching=1000" ]
   ```

3. Pour chaque option retenue, compléter le tableau ci-dessous, puis l'intégrer au code avec le clip qu'elle corrige.

| Clip | Problème observé | Option retenue | Effet |
|---|---|---|---|
| (à compléter) | | | |

Un fichier original n'est jamais modifié ni réencodé pour être lu.

## Diagnostic

- Journal : `%LOCALAPPDATA%\UltimatePlayer\logs\UltimatePlayer.log` (5 fichiers de 1 Mo au plus). Le chemin de chaque fichier y est écrit **avant** son ouverture : après un plantage natif, la dernière ligne « Ouverture : » désigne le fichier fautif.
- `ULTIMATEPLAYER_VLC_LOG=1` : messages de LibVLC dans le journal.
- `ULTIMATEPLAYER_PERF_LOG=1` (ou Réglages, Diagnostic, Journal de performance) : chronos d'ouverture jusqu'à la première image, étapes du démarrage (`Perf étape`), étapes internes de LibVLC (`Perf moteur`, avec le temps écoulé depuis la demande de lecture) et gels du thread d'interface de plus de 100 ms.
