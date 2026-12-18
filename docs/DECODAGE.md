# Décodage et moteurs de lecture

## Moteur par défaut : mpv (depuis la v0.5)

Ultimate Player lit les vidéos et les sons avec **mpv** (bibliothèque libmpv-2.dll, compilation LGPL, voir `LICENCES-TIERCES.txt`). LibVLC 3 reste livré comme **moteur de secours** : Réglages, Décodage, « Moteur de lecture » (pris en compte au lancement suivant). Si libmpv manque ou ne se charge pas, LibVLC prend le relais tout seul et le journal l'indique (`Moteur mpv indisponible (…) : moteur de secours LibVLC utilisé`).

**Pourquoi ce changement.** Trois défauts de la v0.4 viennent de la conception audio de LibVLC 3, établie dans son code :

1. **Retour de x2 à x1 : environ une seconde de silence.** LibVLC remet le son à la sortie audio jusqu'à 2 s avant son heure (`AOUT_MAX_PREPARE_TIME`), déjà étiré à l'ancienne vitesse. La v0.3 relançait la piste audio pour jeter ce son ; le son déjà lu par le démultiplexeur était alors perdu, d'où le silence.
2. **Pause juste avant la fin du clip : le son continue, puis silence à la reprise.** À la fin du fichier, LibVLC attend que tout le son préparé (jusqu'à 2 s) soit joué : `aout_DecFlush(aout, wait=true)` garde la sortie audio verrouillée pendant un `Sleep` de la durée restante (sortie WASAPI). La pause demande ce même verrou : elle n'est appliquée qu'après, quand le son est fini ; à la reprise, il n'en reste plus pour la dernière seconde d'image. Les deux défauts ont donc la même origine (le son préparé longtemps à l'avance), mais deux mécanismes différents.
3. **Zoom : bandes et bandes étroites sur certains PC.** Le zoom passait par le recadrage de LibVLC, dont le comportement dépend du chemin de décodage (matériel ou logiciel) et de l'orientation.

**Avec mpv :**

- la vitesse change au fil de l'eau : le son n'est ni relancé, ni vidé, ni repositionné. Seul le petit tampon de sortie (environ 0,2 s) est joué à l'ancienne vitesse ; la CI mesure, à chaque changement, l'avance du son et celle de l'image (écart d'environ 0,1 s, aucun trou) ;
- la pause arrête la sortie audio aussitôt, même à quelques centaines de millisecondes de la fin ; la reprise repart au même instant (mesuré par la CI à 5 s, 2 s, 1 s et 0,5 s de la fin). mpv a lui aussi, par défaut, une version réduite du défaut n° 2 : en mode d'enchaînement « sans blanc » (`gapless-audio=weak`), il déclare le son fini dès qu'il l'a entièrement confié à la carte son, 0,2 à 0,4 s avant la fin réelle, et une pause dans ce dernier instant laisse d'abord jouer ce reste (`ao_set_paused` → `ao_drain`). La CI a trouvé cet état à 0,33 s de la fin (position du son déjà indisponible : mpv tenait le son pour fini). Ultimate Player désactive ce mode (`gapless-audio=no`), inutile puisque chaque clip est chargé séparément ; contrepartie, la sortie son est rouverte à chaque fichier ;
- le zoom agrandit l'image entière et la déplace dans la zone d'affichage (`video-zoom`, `video-pan-x/y`), après rotation et quel que soit le décodage : mpv ne dessine que ce qui est visible ;
- l'image par image est exacte dans les deux sens (`frame-step`, `frame-back-step`).

**Réglages de mpv** (`MpvEngine`) : aucun fichier de configuration, script, raccourci ou affichage propre à mpv (`config=no`, `load-scripts=no`, `osc=no`, `input-default-bindings=no`…) ; fin de fichier : dernière image affichée, lecture en pause (`keep-open=yes`), Ultimate Player décide de la suite ; décodage matériel `hwdec=auto-safe` (ou `no` en décodage logiciel) ; sortie audio WASAPI, avec `null` en dernier recours (aucun périphérique : l'horloge audio continue) ; pas d'enchaînement audio « sans blanc » (`gapless-audio=no`, voir plus haut). La pause, état global de mpv, est fixée avant chaque ouverture puis confirmée quand mpv annonce le fichier chargé : la lecture ne démarre que lorsque le média est prêt.

**Journal des performances** (Réglages, Diagnostic) : chaque changement de vitesse, pause et reprise écrit les positions de l'image et du son et l'écart de synchronisation mesurés par mpv, par exemple `Perf moteur : synchro (pause) : image 8.032 s, son 8.051 s, écart A/V 19 ms, vitesse 1x, pause yes`.

Les sections suivantes décrivent le moteur de secours LibVLC.

# Moteur de secours : LibVLC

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

## Changement de vitesse (LibVLC)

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

## Image par image (LibVLC ; exacte avec mpv)

Alt+→ et Alt+← (vidéo seulement) mettent la lecture en pause puis déplacent d'une image.

- **Image suivante : exacte.** Commande « image suivante » de LibVLC (`libvlc_media_player_next_frame`) : l'image décodée suivante dans l'ordre d'affichage, images B et cadence variable comprises. Le test d'interface de la CI vérifie que chaque Alt+→ affiche une nouvelle image et que la lecture reste en pause.
- **Image précédente : approchée.** LibVLC 3 n'a pas de commande pour reculer d'une image. Ultimate Player tient à jour la position de l'image affichée et demande une recherche précise juste avant l'image voulue. Deux limites de LibVLC 3, établies dans son code et constatées par le test d'interface, empêchent de garantir l'image exacte :
  1. la position de départ que rapporte LibVLC n'est juste qu'à quelques images près ;
  2. la recherche « précise » s'arrête sur l'horodatage de décodage d'un bloc et non sur celui d'affichage (`es_out.c`, `decoder.c`) : avec des images B, deux positions voisines peuvent afficher la même image, ou sauter une image.
  Le recul change donc bien d'image, d'environ une image, mais pas toujours exactement de la précédente ; juste après un recul, le premier Alt+→ peut ne rien changer à l'écran (la sortie vidéo demande l'image avant que le décodeur l'ait produite). Un recul exact demanderait un autre moteur de lecture : mpv sait reculer d'une image exactement (voir la proposition dans `docs/STATUT.md`).
- Le relâchement d'Alt n'ouvre plus le menu système de Windows (qui aurait ensuite capté les touches) ; Alt+Espace l'ouvre toujours.

## Vidéos tournées (téléphones, LibVLC ; mpv les redresse lui-même)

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
