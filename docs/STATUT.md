# Statut des fonctions

Règle du cahier des charges : une fonction est **terminée et testée** quand ses tests de tous les niveaux requis ont réussi ; **implémentée, non validée sous Windows** quand seul le niveau A a réussi ; **à développer** sinon.

- **Niveau A** : tests xUnit de `Core`. 213 tests réussis sous Linux (SDK .NET 10.0.116, FFmpeg 6.1.1). Ils doivent aussi passer dans la CI Windows (`windows-latest`, FFmpeg 7.1.1).
- **Niveau B** : CI Windows (compilation, tests, installateur, test de fumée avec captures d'écran).
- **Niveau C** : checklist manuelle sous Windows, [TESTS_MANUELS.md](TESTS_MANUELS.md).

Mis à jour le 15 décembre 2026. Les niveaux B et C n'ont pas encore été exécutés : **aucune fonction ne peut encore être déclarée « terminée et testée »**. Ce tableau sera mis à jour après la première exécution de la CI Windows, puis après tes tests manuels.

## Lecture et navigation

| Fonction | Statut | Tests |
|---|---|---|
| Liste temporaire du dossier (vidéos, sons, photos ; sans sous-dossiers ni temporaires ; fichiers masqués ignorés sauf celui ouvert) | Implémentée, non validée sous Windows | A : `FolderTests`, `MediaFormatsTests` ; C : Explorateur |
| Tri naturel comme l'Explorateur, ou par date de modification | Implémentée, non validée sous Windows | A : `NaturalSortTests` |
| Ouverture immédiate du fichier sans attendre l'analyse du dossier ; flèches actives une fois l'analyse terminée | Implémentée, non validée sous Windows | A : `PlaylistTests` (logique) ; C |
| Suivant / précédent, fin de liste sans effet, « Boucler le dossier » | Implémentée, non validée sous Windows | A : `PlaylistTests` (100 clips, n° 50 → 51 → 50) |
| Suivi du dossier en direct ; fichier courant supprimé ailleurs → suivant et message discret | Implémentée, non validée sous Windows | A : `FolderTests`, `PlaylistTests` ; C |
| Aléatoire sans répétition, « Précédent » fidèle à l'historique, retour à l'ordre du nom depuis le fichier courant | Implémentée, non validée sous Windows | A : `PlaylistTests` |
| Boucle du clip (R), lecture automatique du suivant | Implémentée, non validée sous Windows | C |
| Fusion des appuis rapides sur les flèches (seul le dernier fichier est ouvert) | Implémentée, non validée sous Windows | A : `PlaybackTests` (coalescence) ; C |
| Préparation des voisins (métadonnées vidéo, décodage des photos) | Implémentée, non validée sous Windows | C (ressenti, chronos) |
| Vitesses 0,25x à 4x, touches 0/1/2/3, son à hauteur conservée (filtre scaletempo de LibVLC) | Implémentée, non validée sous Windows | A : `PlaybackTests` ; C (écoute) |
| Maintien du clic → 2x, retour exact, annulations (capture, focus, réduction, plein écran, erreur, Échap) | Implémentée, non validée sous Windows | A : `HoldToSpeedTests` ; C |
| Clic court = pause, double-clic = plein écran (les deux clics s'annulent côté pause) | Implémentée, non validée sous Windows | A : `HoldToSpeedTests` ; C |

## Interface

| Fonction | Statut | Tests |
|---|---|---|
| Contrôles superposés à la vidéo (fenêtre transparente alignée), apparition à la souris, masquage après 2/3/5 s, fondu de 200 ms, curseur masqué en plein écran | Implémentée, non validée sous Windows | A : `ViewerLogicTests` (logique) ; B : captures ; C |
| Barre de progression (remplissage accent, plus épaisse au survol, clic/glisser, temps au survol) | Implémentée, non validée sous Windows | C |
| Boutons Précédent, −10 s, Lecture/Pause, +10 s, Suivant, volume, temps, badge de vitesse, plein écran, paramètres | Implémentée, non validée sous Windows | B : captures ; C |
| Raccourcis clavier (désactivés pendant la saisie) | Implémentée, non validée sous Windows | A : `ViewerLogicTests` (résolution) ; C |
| Menu rapide (vitesse, boucle, aléatoire, suivant automatique, Cut) et panneau « Tous les réglages » | Implémentée, non validée sous Windows | C |
| Réglages enregistrés (écriture regroupée), fichier corrompu → `.bak` et valeurs par défaut | Implémentée, non validée sous Windows | A : `SettingsTests` |
| Thème sombre (défaut) et clair | Implémentée, non validée sous Windows | C |

## Décodage et erreurs

| Fonction | Statut | Tests |
|---|---|---|
| LibVLC initialisé une fois, en parallèle de l'affichage, lecteur réutilisé | Implémentée, non validée sous Windows | B : test de fumée ; C |
| Décodage Auto (matériel) / Logiciel, « Réessayer en décodage logiciel » | Implémentée, non validée sous Windows | C |
| Tolérance aux clips NVIDIA ShadowPlay | **À développer** | Réglages à déterminer sur 3 à 5 clips problématiques que tu fourniras (voir [DECODAGE.md](DECODAGE.md)) |
| Message de fichier illisible, « Lecture interrompue à mm:ss », flèches toujours actives | Implémentée, non validée sous Windows | A : `ViewerLogicTests` (fin prématurée) ; C |
| Dossier inaccessible, gestion globale des exceptions, journal (5 × 1 Mo), chemin écrit avant chaque ouverture | Implémentée, non validée sous Windows | A : `LoggerTests` ; B : journal du test de fumée |
| GIF animés (LibVLC, démultiplexeur FFmpeg, en boucle) ; GIF fixes affichés comme photos | Implémentée, non validée sous Windows | A : `GifInspectorTests` ; C |

## Photos

| Fonction | Statut | Tests |
|---|---|---|
| JPG, PNG, BMP, GIF, TIFF par WIC ; orientation EXIF | Implémentée, non validée sous Windows | B : photo du test de fumée ; C |
| WebP par WIC, sinon SkiaSharp | Implémentée, non validée sous Windows | C |
| AVIF, HEIC par les extensions de Windows, sinon « Format non pris en charge sur cet ordinateur » | Implémentée, non validée sous Windows | C |
| Ajustement, zoom 10–800 % centré sur le curseur, 100 %, double-clic, déplacement, rotation ±90° | Implémentée, non validée sous Windows | A : `ViewerLogicTests` (`ImageViewport`) ; C |
| Préchargement précédent/suivant (3 images au plus), décodage réduit puis pleine résolution au zoom | Implémentée, non validée sous Windows | C |

## Cut et suppression

| Fonction | Statut | Tests |
|---|---|---|
| Mode rapide (copie, image clé précédente, « début réel » affiché) | Implémentée, non validée sous Windows | A : `CutServiceTests` (contenu image par image, écart entre flux ≤ 40 ms, SHA-256 de l'original inchangé, clip abîmé) |
| Mode précis (libx264 CRF 18 preset medium, ou h264_nvenc si accepté ; audio copié, toutes les pistes) | Implémentée, non validée sous Windows | A : `CutServiceTests` (libx264 ; NVENC non testable sans carte NVIDIA) |
| Noms `_cut`, `_cut_2`… sans jamais écraser (`-n`, revérification avant renommage) | Implémentée, non validée sous Windows | A : `CutUnitTests`, `CutServiceTests` |
| Vérification (flux vidéo, nombre de pistes audio, durée, décodage complet), temporaire supprimé en cas d'échec ou d'annulation | Implémentée, non validée sous Windows | A : `CutServiceTests` (échecs simulés, annulation) |
| Interface du Cut (frise à deux poignées, I/O, champs h:mm:ss.mmm, aperçu, progression, temps restant, annulation) | Implémentée, non validée sous Windows | C |
| Proposition de suppression (« Non » par défaut), suppression définitive en 3 tentatives, messages | Implémentée, non validée sous Windows | A : `DeletionTests`, `CutServiceTests` (bout en bout avec suivi du dossier) ; C |
| FFmpeg absent → Cut désactivé avec explication | Implémentée, non validée sous Windows | A : `CutServiceTests` |

## Intégration Windows et livraison

| Fonction | Statut | Tests |
|---|---|---|
| Arguments (espaces, accents, chemins longs, UNC), premier fichier si plusieurs | Implémentée, non validée sous Windows | B : chemin avec espaces et accents dans le test de fumée ; C |
| Instance unique (canal nommé), fenêtre ramenée au premier plan | Implémentée, non validée sous Windows | B : seconde instance du test de fumée ; C |
| Installateur Inno Setup par utilisateur (HKCU, menu Démarrer, désinstallation qui garde les réglages) | Implémentée, non validée sous Windows | A : `InstallerTests` (extensions déclarées) ; B : compilation ; C |
| Version portable sans associations, sommes SHA-256, release sur étiquette `v*` | Implémentée, non validée sous Windows | B |
| Performances (chronos au journal : ouverture → première image) | Implémentée, non validée sous Windows | Mesures à faire sous Windows (C) ; le test de fumée journalise un premier chrono |

## Hypothèses et interprétations

Choix faits là où le cahier des charges laissait une marge. Chacun se change facilement si tu préfères autrement.

1. **Badge de vitesse permanent** : petit badge visible quand les contrôles sont masqués et que la vitesse n'est pas 1x (réglage « Badge de vitesse permanent », activé par défaut). Avec les contrôles affichés, le badge de la barre de contrôles suffit.
2. **Ajustement des photos** : une image plus petite que la fenêtre reste à 100 % (pas d'agrandissement flou) ; 100 % signifie un pixel de l'image par pixel de l'écran, quelle que soit la mise à l'échelle de Windows.
3. **Tri par nom** : comme l'Explorateur, la comparaison porte d'abord sur le nom sans extension, ce qui place `clip.mp4` avant `clip_cut.mp4`.
4. **Fichiers masqués ou système** : ignorés dans la liste, sauf le fichier ouvert.
5. **Raccourcis** : les touches 0 à 3 marchent avec ou sans Maj (AZERTY) ; Ctrl et Alt sont laissés au système (Alt+F4…). « + » et « − » passent par la saisie de texte, pavé numérique compris.
6. **Échap** : quitte d'abord le plein écran, puis ferme le menu ouvert, puis le panneau des réglages, puis le Cut.
7. **Mode précis et WebM** : le H.264 n'est pas autorisé dans un conteneur WebM ; le mode précis y est donc indisponible (le mode rapide reste possible).
8. **Coupure du son au-dessus de 2x** : désactivée (le cahier ne la demande que si le rendu est inutilisable aux tests). Réglage caché `muteAboveTwoX` dans `settings.json` si besoin.
9. **Options LibVLC avancées** : réglage caché `advancedLibVlcOptions` (liste) dans `settings.json`, pour les essais sur les clips ShadowPlay, sans recompiler.
10. **Mode Cut par défaut** : rapide. La sélection initiale couvre toute la vidéo.
11. **Cut et navigation** : changer de fichier ferme le panneau Cut (la sélection appartenait au fichier précédent) ; un export en cours continue, avec une pastille de progression et un bouton Annuler.
12. **Volume** : enregistré (réglage « Volume », 80 par défaut) ; la coupure du son (M) vaut pour la session.
13. **WebP** : SkiaSharp a été retenu comme bibliothèque de repli (plus léger que Magick.NET).
14. **Version CI** : hors étiquette, la version est `0.0.0-ci.<numéro de build>`.
