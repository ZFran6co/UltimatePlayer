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

## Changement de vitesse

**Symptôme (v0.1)** : après un changement de vitesse (2x puis retour à 1x, 1x → 0,5x…), le son se déforme ou se coupe pendant une demi-seconde à une seconde, comme un « recalibrage ».

**Cause, établie dans le code de LibVLC 3.0.24** (`src/input/decoder.c`, `src/audio_output/dec.c`, `modules/audio_output/wasapi.c`) :

1. Le décodeur audio remet chaque bloc à la sortie audio jusqu'à **2 s avant** son heure de lecture (`DecoderTimedWait(pts - AOUT_MAX_PREPARE_TIME)`, avec `AOUT_MAX_PREPARE_TIME` = 2 s). WASAPI est ouvert avec un tampon de la même durée ; DirectSound et waveOut, les replis, gardent eux aussi tout ce qu'on leur donne. Aucune option de LibVLC 3 ne réduit cette avance.
2. Ce son d'avance a déjà été traité (filtre `scaletempo`) à l'**ancienne** vitesse. Changer la vitesse ne fait que recaler l'horloge de lecture (`input_clock_ChangeRate`) : ni les décodeurs ni les tampons audio ne sont vidés.
3. La sortie audio constate alors un écart avec la nouvelle horloge (`aout_DecSynchronize`). Au-delà de quelques dizaines de millisecondes, elle vide ses tampons (« playback way too late: flushing buffers ») ou insère du silence. En deçà, elle **rééchantillonne le son jusqu'à ±10 %**, volontairement lentement, « pour le confort de l'auditeur ». C'est le recalibrage audible.

Côté application, la v0.1 n'appliquait la vitesse qu'une fois par changement, sans relancer le lecteur. Elle renvoyait seulement la sourdine au moteur à chaque changement : cet appel superflu est supprimé.

**Première correction (v0.2), abandonnée** : après chaque changement de vitesse, le lecteur était repositionné « à l'endroit où il se trouve » (`MediaPlayer.Time = Time`). Problème constaté au retour de x2 à x1 : un léger retour en arrière, parfois une impression de boucle, et des artefacts d'image. Cause, également établie dans le code de LibVLC 3.0.24 (`src/input/input.c`, `src/input/es_out.c`) : la position que donne LibVLC est celle du démultiplexeur moins ce qu'il a déjà en mémoire, rafraîchie toutes les 250 ms seulement. Elle est donc toujours un peu en retard sur l'image affichée, d'autant plus à 2x ; s'y repositionner fait reculer la lecture, et la recherche redécode depuis l'image clé précédente.

**Correction actuelle (v0.3)** : la position n'est **plus jamais** touchée lors d'un changement de vitesse. Seule la piste audio est relancée (désélectionnée puis resélectionnée) : LibVLC détruit et recrée le décodeur audio et vide la sortie audio, ce qui jette le son préparé à l'ancienne vitesse. La vidéo, sa position et ses tampons ne sont pas touchés (`ES_OUT_SET_ES` ne concerne que la piste audio). Le son repart, synchronisé sur l'image, avec les données que le démultiplexeur lit ensuite. De plus :

- les demandes rapprochées sont fusionnées : seule la dernière vitesse est appliquée ;
- une demande à la vitesse déjà en place ne fait rien (notamment à l'ouverture d'un fichier) ;
- la vitesse est donnée à l'ouverture du fichier, pas renvoyée ensuite.

**Contrepartie, à vérifier à l'oreille** : le son déjà lu par le démultiplexeur au moment du changement est perdu. Il en résulte un **court silence** juste après chaque changement de vitesse, de l'ordre de ce que LibVLC garde d'avance pour la vidéo (quelques dixièmes de seconde, selon le fichier et le décodage). C'est le compromis retenu : pas de retour en arrière, pas d'artefact, pas de décalage, au prix d'un bref silence. La CI n'ayant pas de carte son, ce point reste à juger sur votre PC (test 8 de la checklist). Si vous préférez le comportement natif de LibVLC (son conservé mais rattrapé en douceur, donc légèrement déformé pendant une à deux secondes), désactivez la relance dans `%APPDATA%\UltimatePlayer\settings.json` :

```json
"speedChangeResync": false
```

Le journal des performances écrit chaque changement : `Perf moteur : vitesse 2x appliquée, son relancé (position inchangée)`, et chaque repositionnement demandé par l'utilisateur : `Perf moteur : déplacement à … ms`. Le test d'interface de la CI vérifie qu'aucun repositionnement n'a lieu pendant les maintiens répétés et les changements de vitesse. Une suppression complète de tout effet sonore demanderait une sortie audio à faible latence propre à l'application, ou LibVLC 4, dont l'horloge a été réécrite mais qui n'existe pas encore en version stable.

## Image par image

Alt+→ et Alt+← (vidéo seulement) mettent la lecture en pause puis déplacent d'une image.

- **Méthode** : chaque appui est une recherche précise sur la grille des images de la vidéo (durée d'une image d'après la cadence du fichier). LibVLC repart de l'image clé précédente, décode jusqu'à une demi-image avant l'image visée et, en pause, affiche la première image dont l'horodatage suit, c'est-à-dire l'image visée, images B comprises. Avancer puis reculer revient exactement à la même image ; le test d'interface de la CI le vérifie sur une vidéo à 30 images/s.
- **Premier appui** : LibVLC ne donne qu'une position approchée de l'image affichée (à quelques images près). Le premier appui part de cette position arrondie à la grille : l'image obtenue est voisine de celle de la pause, sans être forcément la suivante exacte. Les appuis suivants sont exacts.
- **Limites (LibVLC 3)** : chaque pas redécode depuis l'image clé précédente, ce qui prend une fraction de seconde sur les fichiers dont les images clés sont espacées (plusieurs secondes en 4K). Sur une vidéo à cadence variable (fréquente sur les téléphones), la grille est celle de la cadence moyenne : un pas peut parfois sauter ou répéter une image. La commande « image suivante » de LibVLC, exacte même à cadence variable, n'est pas utilisée : juste après une recherche en pause, l'image qu'elle affiche dépend d'une course entre le décodeur et la sortie vidéo (constaté par le test d'interface, expliqué par le code de LibVLC : `input_DecoderFrameNext` demande l'image suivante à la sortie avant que le décodeur l'ait produite).
- Le relâchement d'Alt n'ouvre plus le menu système de Windows (qui aurait ensuite capté les touches) ; Alt+Espace l'ouvre toujours.

## Vidéos tournées (téléphones)

Les téléphones enregistrent souvent l'image couchée et indiquent dans le fichier qu'il faut la tourner d'un quart de tour. LibVLC l'affiche redressée, mais le recadrage du zoom se donne dans l'image telle qu'elle est enregistrée. Avant la v0.4, le zoom ignorait cette consigne : pour une vidéo de téléphone, la partie recadrée n'avait pas la forme de l'image affichée, d'où une image réduite à une bande étroite et une mini-carte décalée. Le zoom lit désormais l'orientation (noms EXIF, comme LibVLC), fait tous ses calculs dans l'image affichée et ne convertit que le recadrage final vers l'image enregistrée. La miniature de la mini-carte est redressée si LibVLC la fournit couchée. Le journal des performances indique l'orientation lue : `Perf moteur : image 1280x720, pixels 1:1, orientation RightTop`.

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
