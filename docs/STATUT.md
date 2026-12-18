# Statut des fonctions

Règle du cahier des charges : une fonction est **terminée et testée** quand ses tests de tous les niveaux requis ont réussi ; **implémentée, non validée sous Windows** quand seul le niveau A a réussi ; **à développer** sinon.

- **Niveau A** : tests xUnit de `Core`. **307/307 réussis** sous Linux (SDK .NET 10.0.116, FFmpeg 6.1.1) et dans la CI Windows (`windows-latest`, Windows 10.0.26100, FFmpeg 7.1.1).
- **Niveau B** : CI Windows. **Réussi** : compilation sans avertissement, tests, publication autonome, installateur `UltimatePlayer-Setup-0.0.0-ci.10.exe` compilé, archive portable et `SHA256SUMS.txt` ; test de fumée (détail ci-dessous). Release `v0.1.0` publiée par la CI (passage 12) : installateur, archive portable et `SHA256SUMS.txt`, notes tirées de `CHANGELOG.md`.
- **Niveau B, test d'interface** (`build/ui-test.ps1`) : l'application publiée est pilotée par UI Automation et de vrais clics de souris sur le runner Windows. **224 vérifications réussies, aucune en échec** au passage 19 du dépôt public (version 0.5, moteur mpv) ; détail plus bas.
- **Niveau C** : checklist manuelle sous Windows, [TESTS_MANUELS.md](TESTS_MANUELS.md). **Pas encore exécuté.**

Mis à jour le 18 décembre 2026 : version 0.5, après le 19ᵉ passage de la CI du dépôt public. Sont **terminées et testées** les seules fonctions dont tous les tests prévus relèvent du niveau A (ou A et B). Toutes les autres attendent tes tests manuels (niveau C) : elles restent « implémentées, non validées sous Windows », avec la mention « B réussi » quand le test de fumée les couvre.

### Test de fumée (niveau B) du 15 décembre 2026

Sur le runner Windows (sans GPU ni carte son), dans un dossier `UltimatePlayer smoke été` (espaces et accent), passage 10 :

| Vérification | Résultat |
|---|---|
| Lancement avec un clip en argument, comme depuis l'Explorateur | Réussi (LibVLC 3.0.24) |
| Seconde instance lancée avec une photo | Réussi : elle passe la main et se ferme ; la photo s'affiche dans la première fenêtre en 33 ms |
| Captures d'écran (artefact `smoke-test`) | 1024 × 768, environ 85 couleurs distinctes pour la vidéo, 58 pour la photo : l'image n'est ni noire ni vide (à regarder toi-même dans l'artefact) |
| Journal | Version affichée, chemin écrit avant chaque ouverture, chronos présents, aucune erreur, aucun gel de l'interface après le démarrage |

Chronologie du démarrage à froid (cible du cahier : 1,0 s sur SSD), en ms depuis le lancement du processus :

| Étape | Passage 10 |
|---|---|
| Première ligne du journal (chargement de .NET) | ≈ 690 |
| Fenêtre principale construite | 1 220 |
| Contrôles affichés (construction 63 ms, affichage 228 ms) | 1 647 |
| Lecture demandée à LibVLC | 1 660 |
| Première image vidéo (sortie vidéo créée, 334 ms après l'ouverture) | **1 991** |

Sur ce runner, la cible de 1,0 s n'est pas atteinte. Le runner varie beaucoup d'un passage à l'autre : chargement de .NET entre 180 et 690 ms, initialisation de LibVLC entre 0,4 et 3,2 s. Il n'a pas de GPU (LibVLC y recrée trois fois sa sortie vidéo) et ne dit donc pas grand-chose de ton PC : la mesure qui compte est la tienne (niveau C). Si la cible n'est pas atteinte chez toi, les pistes sont, dans l'ordre : le cache des greffons LibVLC généré à l'installation, une fenêtre de contrôles plus légère (panneaux construits à la première ouverture) et le démarrage .NET.

Enseignements des passages 2 à 10, appliqués dans le code :

- Jusqu'au passage 7, la « première image » d'une vidéo était comptée au démarrage de la lecture, environ 300 ms trop tôt. Elle correspond désormais à la création de la sortie vidéo ; seul un son se mesure au démarrage de la lecture.
- Afficher la fenêtre des contrôles pendant que LibVLC crée sa sortie vidéo a figé l'interface jusqu'à 17,6 s (passage 9). L'ordre est désormais fixe : contrôles affichés, puis surface vidéo confiée à LibVLC.
- Un test reposant sur de vrais délais a échoué une fois sur le runner chargé (passage 3). Il est maintenant piloté par une minuterie manuelle.

## Version 0.5 (moteur mpv, son, zoom, mises à jour, démarrage)

| Demande | Statut | Cause trouvée / réalisation | Tests |
|---|---|---|---|
| Moteur de lecture | mpv par défaut, LibVLC en secours ; B réussi | libmpv (LGPL, compilation zhongfly/mpv-winbuild épinglée par empreinte SHA-256, voir `build/fetch-tools.ps1`) pilotée par son API C. Si libmpv manque ou ne se charge pas, LibVLC prend le relais avec un avertissement au journal. Choix dans les réglages (Décodage) | B : mpv utilisé, version au journal ; décodage d'un échantillon de chaque format déclaré |
| Coupure du son au retour de x2 à x1 | Cause supprimée avec mpv, B réussi ; **C indispensable** (à l'oreille, sur ton PC) | LibVLC 3 envoie le son jusqu'à 2 s à l'avance (`AOUT_MAX_PREPARE_TIME`) ; la relance de la piste de la v0.3 perdait le son déjà lu, d'où le silence. mpv change la vitesse sans relance ni repositionnement ni vidage | B : 10 changements de vitesse, avancée du son et de l'image égale à 118 ms près au plus, écart A/V de 80 ms au plus ; maintiens répétés sans repositionnement. Le runner n'a pas de carte son |
| Pause près de la fin : le son continue | Cause supprimée avec mpv, B réussi ; **C indispensable** (à l'oreille) | LibVLC 3, en fin de fichier, attend la fin du son (`aout_DecFlush` avec attente) en tenant le verrou que la pause doit prendre (`aout_DecChangePause`). Même racine que la coupure (son préparé d'avance), autre mécanisme. Avec mpv, la pause est immédiate ; mpv en avait une version réduite dans les 0,2 à 0,4 dernières secondes (`gapless-audio=weak` : son tenu pour fini dès qu'il est confié à la carte son, puis `ao_drain` à la pause), désactivée (`gapless-audio=no`) | B : pause à 4,9 s, 2 s, 0,9 s et 0,3 s de la fin, position du son immobile (0,02 s près) 0,5 s après la pause, reprise au même endroit (0,05 s près), fin normale du clip ; déplacement après la fin repris à l'endroit choisi |
| Zoom façon stream Discord | Implémenté avec mpv, A et B réussis ; C à faire (GPU, tes vidéos) | Agrandissement au rendu (`video-zoom`, `video-pan-x/y`) au lieu du recadrage de LibVLC, qui dépendait du chemin de décodage ; même modèle `VideoZoom` (ancrage au curseur, bords exacts, jamais sous 100 %, retour à 100 % au changement de clip), mini-carte conservée | A : `VideoZoomTests` ; B : 150 %, 200 %, quatre bords, mini-carte (clic, glisser, 100 %), plein écran, vidéo verticale, vidéo de téléphone (rotation 270°), 21:9 et 4:3 de 125 à 300 % |
| Image par image | Exacte dans les deux sens avec mpv, B réussi | `frame-step` / `frame-back-step` de mpv | B : 3 images suivantes, 2 précédentes, retour exact aux images de départ |
| Bouton de mise à jour | Implémenté, A et B réussis (essai à blanc) ; installation réelle à tester par toi | Releases GitHub du projet ; installateur lancé seulement si sa taille et son empreinte SHA-256 correspondent à `SHA256SUMS.txt` ; installation silencieuse par-dessus, relance, réglages conservés ; copie portable : page de la version. Aucun système Microsoft Store, MSIX, App Installer ou winget dans le projet : rien à concurrencer | A : `UpdateCatalogTests` (17 cas) ; B : vraie requête à GitHub, v0.4.0 trouvée, téléchargée et vérifiée sans l'installer |
| Écran noir au premier démarrage | Atténué ; **cause non reproduite** | Lecture lancée à la confirmation du chargement par mpv ; si aucune image après 15 s, message « La lecture ne démarre pas » avec nouvel essai, et avertissement au journal | B : première image 297 ms après l'ouverture depuis l'Explorateur (1 763 ms après le lancement du processus, runner sans GPU), 70 à 165 ms pour les fichiers suivants ; un démarrage à froid après redémarrage du PC n'est pas possible dans la CI |

**Test d'interface (niveau B), version 0.5** : 224 vérifications réussies au passage 19. Les passages 15 à 18 ont mis au jour : la barre de progression sans pilote UI Automation (ajouté), le déplacement après la fin qui repartait du début avec mpv (corrigé), les milliers d'avis de progression du téléchargement qui saturaient l'interface (un par point de pourcentage désormais), et la pause retardée de mpv dans les 0,3 dernières secondes (`gapless-audio`, désactivé).

## Version 0.4 (zoom, barre de commandes, image par image, fenêtre)

| Demande | Statut | Cause trouvée / réalisation | Tests |
|---|---|---|---|
| Zoom : bandes parasites, image en bande étroite, mini-carte décalée | Corrigée, A et B réussis ; C à faire (tes vidéos) | Vidéos de téléphone enregistrées couchées : l'orientation n'était pas lue, et LibVLC 3 recadre l'image déjà tournée ; le recadrage sortait de l'image et LibVLC n'en montrait qu'une bande. Orientation lue (noms EXIF), calculs dans l'image affichée, recadrage dans le repère de LibVLC | A : `VideoZoomTests` (32 cas : 6 ratios et orientations × 3 zones × 4 niveaux × 4 coins, correspondance EXIF) ; B : vidéo de téléphone (même zone sous le curseur, recadrage 720×641 pour 720×640, bandes latérales normales seulement, mini-carte en portrait) ; 21:9 et 4:3 de 125 à 300 % et quatre coins à 200 % ; plein écran : bande de 100 % remplie à 150 % |
| Coupure du son au retour de x2 à x1 | **Non corrigée** (comportement de la v0.3) | LibVLC 3 prépare le son 2 s à l'avance ; sans relance, repositionnement ou son déformé, pas de solution propre avec ce moteur. Piste : moteur mpv (changement de vitesse sans vider le son, recul image par image exact). Non entrepris : il faut d'abord vérifier une compilation de libmpv sous LGPL et d'origine sûre | — |
| Barre de commandes façon Films et TV | Implémentée, B réussi ; C à faire (aspect) | Volume + pourcentage à gauche, précédent / −10 s / lecture / +30 s / suivant au centre, x1 / engrenage / plein écran à droite ; icônes −10 / +30 dessinées (pas de ressources de Microsoft) ; menu des vitesses en trois familles | A : `PlaybackTests` (familles) ; B : disposition (lecture / pause centré à 0 px près, ordre, une seule ligne), volume (clic à 27 %, 63 %, flèche haut, moteur), +30 s (59 → 90 s), −10 s (90 → 81 s), lecture / pause |
| Bandes latérales en fenêtre | Implémentée, B réussi ; C à faire | Zone vidéo plus large que le 16:9 à cause de la barre de titre ; hauteur de la fenêtre adaptée aux vidéos horizontales, bornée à l'écran ; vidéos verticales inchangées ; réglage désactivable | B : 16:9 → 1028×578, 21:9 → 1028×441, 4:3 → hauteur maximale de l'écran, fenêtre toujours dans l'écran, vidéo verticale sans changement |
| Image par image (Alt+flèches) | Image suivante exacte, B réussi ; **image précédente approchée** | Suivante : commande native de LibVLC. Précédente : recherche précise, limitée par LibVLC 3 (position de départ approchée, recherche arrêtée sur l'horodatage de décodage, voir [DECODAGE.md](DECODAGE.md#image-par-image)) ; menu système de Windows neutralisé au relâchement d'Alt | A : raccourcis (`ViewerLogicTests`) ; B : pause, 3 images suivantes distinctes, le recul change d'image, Espace relance ; recul exact constaté **non** sur la vidéo de test |
| Premier plan de la fenêtre | Corrigée, B réussi | La fenêtre des contrôles ne s'active pas au clic (voulu pour le clavier) : un clic sur la vidéo active désormais la fenêtre principale, sans « toujours au premier plan » | B : autre fenêtre devant, clic sur la vidéo → Ultimate Player au premier plan et devant elle, pas de « toujours au premier plan », l'autre fenêtre peut repasser devant |

**Test d'interface (niveau B), version 0.4** : 194 vérifications réussies au passage 12. Les passages 9 à 11 ont mis au jour : le repère du recadrage de LibVLC pour les vidéos tournées (corrigé), la commande « image suivante » peu fiable juste après une recherche en pause, et la recherche précise qui ne tombe pas toujours sur l'image visée (d'où le recul approché).

## Version 0.3 (vitesse, plein écran, zoom)

| Demande | Statut | Cause trouvée / réalisation | Tests |
|---|---|---|---|
| Retour de x2 à x1 sans retour en arrière ni artefact | Corrigée, A et B réussis ; **C indispensable** (son) | La v0.2 se repositionnait sur la position rapportée par LibVLC, en retard sur l'image affichée (rafraîchie toutes les 250 ms, moins ce qui est en mémoire) : recul et redécodage. La position n'est plus jamais touchée ; seule la piste audio est relancée ([DECODAGE.md](DECODAGE.md#changement-de-vitesse)). Contrepartie : court silence après chaque changement | B : 5 maintiens de suite, 2x puis 1x à chaque fois, aucun rechargement, **aucun repositionnement** (journal), temps écoulé toujours croissant (6, 10, 13, 17, 20 s : 17 s de vidéo en 11,9 s) ; vitesses 2 / 1 / 1,5 / 3 / 1 au clavier, son relancé sans repositionnement. Le runner n'a pas de carte son |
| Barre de fenêtre en plein écran | Implémentée, B réussi ; C à faire (aspect, ressenti) | Barre superposée en haut de la fenêtre des contrôles, affichée quand la souris touche le haut de l'écran (bord de l'écran lu dans Windows), masquée 1,2 s après que la souris s'en éloigne ; jamais en mode fenêtré | B : cachée au départ, affichée en haut avec le nom du clip, plein écran conservé, lecture continue, disparition ; Réduire → réduite, restaurée en plein écran, lecture continue ; Quitter le plein écran → taille d'origine ; Fermer → sortie normale (code 0) |
| Barre du bas : « x1 » + roue dentée à gauche, plein écran à droite, menu des vitesses | Implémentée, A et B réussis ; C à faire (aspect) | Le bouton affiche la vitesse effective (`Speed`), le menu utilise la même commande que les réglages et le clavier ; 2,5x ajoutée ; clic à côté → fermeture sans pause | A : `PlaybackTests` (liste, libellés) ; B : position des boutons, ouverture au clic, 11 vitesses présentes, 2x appliquée et menu fermé, bouton « x2 », clic à côté → fermé sans pause ni changement, retour à 1x |
| Zoom sans bandes noires, bords, vidéos verticales | Corrigée, A et B réussis ; C à faire (qualité, ressenti) | Modèle de galerie (`VideoZoom`) : l'image agrandie remplit la zone dans chaque sens où elle déborde, sinon elle est centrée ; le recadrage demandé à LibVLC a exactement la forme de la zone occupée (aucune déformation) ; recalculé au changement de taille de la fenêtre | A : `VideoZoomTests` (15 cas : ancrage, sans bandes en 16:10, vidéo verticale, pixels non carrés, quatre bords, changement de taille) ; B : à 150 %, recadrage 854×566 pour 853×565 attendus et **bande noire de 100 % remplie d'image** (0 % → 100 % de pixels d'image) ; à 200 %, arrêt aux quatre bords sans bande ; plein écran 854×640 ; vidéo verticale 360×428 |
| Mini-carte | Implémentée, B réussi ; C à faire (aspect) | Miniature prise par LibVLC au début du zoom (avant le recadrage, fichier temporaire supprimé aussitôt), rectangle de la zone visible, clic (déplacement animé), glisser, bouton « 100 % » ; placée au-dessus de la barre du bas | B : affichée au-dessus de 100 %, miniature prise, clic en bas à droite et en haut à gauche, glisser vers le centre, lecture et vitesse inchangées, bouton « 100 % », absente à 100 % et au clip suivant, présente en plein écran |

**Test d'interface (niveau B), version 0.3** : 136 vérifications réussies au passage 6. Les passages 2 à 5 ont servi à corriger le test et l'application :

- La barre du bas (barre de progression de 44 unités comprise) recouvrait le bas de la mini-carte : son bouton « 100 % » ne recevait pas les clics quand les contrôles étaient affichés. Corrigé dans l'application (mini-carte remontée et décalée de la flèche « suivant »).
- Les lignes du menu des vitesses n'étaient pas lisibles par UI Automation (ni par un lecteur d'écran) : elles portent désormais leur libellé.
- Sur le runner, l'écran (1024 px) est plus étroit que la fenêtre par défaut (1280 px, centrée), qui déborde donc à gauche : le test la ramène dans l'écran avant de cliquer. Sur un écran plus large, la question ne se pose pas.

## Version 0.2 — lot 1 (demande du 15 décembre 2026)

| Demande | Statut | Cause trouvée / réalisation | Tests |
|---|---|---|---|
| 1. Panneau Cut toujours ouvert, croix sans effet | Corrigée, B réussi ; C à faire | Le panneau prenait `Cut` pour contexte de données tout en liant sa visibilité à `Cut.IsOpen` : la liaison cherchait `Cut.Cut.IsOpen`, échouait, et le panneau restait visible. Liaison corrigée. | A : `XamlBindingTests` (échoue sur l'ancien code) ; B : fermé à l'ouverture, ouvert par les paramètres, fermé par la croix, rouvert, vidéo qui continue |
| 2. Flèches latérales | Implémentée, B réussi ; C à faire (aspect, bleu au survol) | Boutons dans la couche des contrôles (aucun effet sur la surface vidéo), cachés en début et fin de liste | B : suivant, précédent, disparition avec le HUD |
| 3. Glissement gauche / droite | Implémentée, A et B réussis ; C à faire (ressenti) | Machine à états commune au clic, au 2x et au glissement (`HoldToSpeedController`) : déplacement de plus de 10 unités avant 250 ms → geste ; navigation à 80 unités horizontales, une fois par geste | A : `HoldToSpeedTests` (9 cas) ; B : droite → suivant, gauche → précédent, simple clic, maintien → 2x |
| 4. À-coup au changement de vitesse | Corrigée côté moteur, B réussi ; **C indispensable** (son) | LibVLC 3 prépare le son jusqu'à 2 s à l'avance à l'ancienne vitesse puis le rattrape lentement ([DECODAGE.md](DECODAGE.md#changement-de-vitesse)) ; recalage précis à chaque changement effectif, demandes fusionnées, appels superflus supprimés | B : vitesses 2 / 1 / 1,5 / 3 / 1 appliquées et recalées sans recharger le clip ; le runner n'a pas de carte son |
| 5–6. Clic droit, HUD centralisé | Implémentée, A et B réussis ; C à faire (plein écran) | État « masqué par l'utilisateur » dans `ControlsAutoHide`, prioritaire sur la pause et les menus ; retour seulement après 8 unités de déplacement (3 après le masquage automatique) | A : `HudVisibilityTests` (6 cas) ; B : tout disparaît, lecture continue, tremblement sans effet, vrai mouvement → retour |
| 7. Lecteur par défaut | Implémentée, A et B réussis ; **C indispensable** (écrans de Windows) | Enregistrement HKCU identique à l'installateur (`FileAssociationPlan`), page officielle de Windows, état relu extension par extension (`AssocQueryString`), jamais d'écriture dans UserChoice ; HEIC/AVIF selon les décodeurs WIC | A : `InstallerTests`, `FileAssociationPlanTests` ; B : clés écrites, commande d'ouverture, message, pas de fausse réussite |
| Conteneurs `.mts .m2ts .3gp .vob .ogv .asf` | Ajoutés, B réussi (décodage réel) | Lus par LibVLC ; non découpables (Cut limité aux conteneurs testés) | B : première image affichée pour un échantillon de chacun des 17 conteneurs vidéo déclarés |
| Zoom de la vidéo à la souris (demande complémentaire) | Implémentée, A et B réussis (15 vérifications, passage 18) ; **C indispensable** (fluidité, qualité, ressenti) | Recadrage par la sortie vidéo de LibVLC (`crop geometry`, appliqué par Direct3D11 sans recréer la sortie ni relancer le décodage, réaffiché toutes les 80 ms même en pause) ; zone visible aux proportions de la vidéo, bornée ; point sous le curseur conservé (`VideoZoom`) ; passage animé de 120 ms | A : `VideoZoomTests` (11 cas : ancrage à 4 positions, minimum 100 %, paliers, bornes, bandes noires, pixels non carrés, touche Z), `HoldToSpeedTests` (déplacement) ; B : scénario de zoom du test d'interface |
| 8. Mise à jour depuis le dépôt | **À développer** (lot 2) | En attente de trois choix : accès au dépôt, signature, version portable | — |
| 9. Nom « Ultimate Player » | Fait | Interface, titre, installateur, Windows ; identifiants techniques inchangés | A : `InstallerTests` |

**Test d'interface (niveau B)** : 51 vérifications réussies au passage 15, puis 65 au passage 18 avec le zoom. Notamment :

- **Zoom :** clic droit maintenu et deux crans de molette, curseur à gauche du centre. Indicateur « Zoom 150 % », recadrage 853×480 à partir de X = 110 (un zoom centré aurait donné 213) : le point visé reste bien sous le curseur. Le HUD ne bouge pas, la lecture continue, et il n'y a aucun changement de fichier. Retour à 100 % à la molette, aucun effet en dessous. Déplacement au bouton central puis au clic gauche, borné au bord de l'image (X = 0), sans changer de clip. Touche Z : 100 %. Clip suivant : recadrage annulé, 100 %.

- **Associations :** message affiché « Associations préparées pour 35 types de fichiers… ». État lu dans Windows sur le runner vierge : « vidéos 4/17 · GIF 0/1 · audio 2/8 · images 2/9 ». Windows retient en effet Ultimate Player pour les extensions qui n'avaient aucune autre application, et c'est bien ce qui est affiché ; aucune réussite globale n'est annoncée.
- **Codecs WIC :** les décodeurs HEIC et AVIF du runner ont été détectés, d'où 9 types d'images.
- **Instabilité découverte et corrigée :** le premier passage du test a mis au jour un blocage d'environ 30 s puis un plantage (corruption mémoire) en enchaînant 17 fichiers. Le moteur préparait les fichiers voisins avec une pré-analyse de LibVLC (`Media.Parse`), qu'il libérait parfois en pleine analyse, ce qui est une cause connue de corruption dans LibVLC 3. La préparation lit désormais le début et la fin du fichier pour le cache disque, sans LibVLC. Le passage suivant, sur le même scénario, n'a montré ni blocage ni plantage. Cela ne constitue pas une preuve absolue : à surveiller lors de tes essais.

## Lecture et navigation

| Fonction | Statut | Tests |
|---|---|---|
| Liste temporaire du dossier (vidéos, sons, photos ; sans sous-dossiers ni temporaires ; fichiers masqués ignorés sauf celui ouvert) | Implémentée, non validée sous Windows | A : `FolderTests`, `MediaFormatsTests` ; C : Explorateur |
| Tri naturel comme l'Explorateur, ou par date de modification | **Terminée et testée** | A : `NaturalSortTests` |
| Ouverture immédiate du fichier sans attendre l'analyse du dossier ; flèches actives une fois l'analyse terminée | Implémentée, non validée sous Windows | A : `PlaylistTests` (logique) ; C |
| Suivant / précédent, fin de liste sans effet, « Boucler le dossier » | Implémentée, non validée sous Windows | A : `PlaylistTests` (100 clips, n° 50 → 51 → 50) |
| Suivi du dossier en direct ; fichier courant supprimé ailleurs → suivant et message discret | Implémentée, non validée sous Windows | A : `FolderTests`, `PlaylistTests` ; C |
| Aléatoire sans répétition, « Précédent » fidèle à l'historique, retour à l'ordre du nom depuis le fichier courant | **Terminée et testée** | A : `PlaylistTests` |
| Boucle du clip (R), lecture automatique du suivant | Implémentée, non validée sous Windows | C |
| Fusion des appuis rapides sur les flèches (seul le dernier fichier est ouvert) | Implémentée, non validée sous Windows | A : `PlaybackTests` (coalescence) ; C |
| Préparation des voisins (lecture anticipée des vidéos pour le cache disque depuis la v0.2, décodage des photos) | Implémentée, non validée sous Windows | B : enchaînement de 17 fichiers sans incident ; C (ressenti, chronos) |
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
| Réglages enregistrés (écriture regroupée), fichier corrompu → `.bak` et valeurs par défaut | **Terminée et testée** | A : `SettingsTests` |
| Thème sombre (défaut) et clair | Implémentée, non validée sous Windows | C |

## Décodage et erreurs

| Fonction | Statut | Tests |
|---|---|---|
| LibVLC initialisé une fois, en parallèle de l'affichage, lecteur réutilisé | Implémentée, non validée sous Windows (B réussi) | B : test de fumée ; C |
| Décodage Auto (matériel) / Logiciel, « Réessayer en décodage logiciel » | Implémentée, non validée sous Windows | C |
| Tolérance aux clips NVIDIA ShadowPlay | **À développer** | Réglages à déterminer sur 3 à 5 clips problématiques que tu fourniras (voir [DECODAGE.md](DECODAGE.md)) |
| Message de fichier illisible, « Lecture interrompue à mm:ss », flèches toujours actives | Implémentée, non validée sous Windows | A : `ViewerLogicTests` (fin prématurée) ; C |
| Journal (5 × 1 Mo), chemin écrit avant chaque ouverture | **Terminée et testée** | A : `LoggerTests` ; B : journal du test de fumée |
| Dossier inaccessible, gestion globale des exceptions | Implémentée, non validée sous Windows | C |
| GIF animés (LibVLC, démultiplexeur FFmpeg, en boucle) ; GIF fixes affichés comme photos | Implémentée, non validée sous Windows | A : `GifInspectorTests` ; C |

## Photos

| Fonction | Statut | Tests |
|---|---|---|
| JPG, PNG, BMP, GIF, TIFF par WIC ; orientation EXIF | Implémentée, non validée sous Windows (B réussi pour le PNG) | B : photo du test de fumée ; C |
| WebP par WIC, sinon SkiaSharp | Implémentée, non validée sous Windows | C |
| AVIF, HEIC par les extensions de Windows, sinon « Format non pris en charge sur cet ordinateur » | Implémentée, non validée sous Windows | C |
| Ajustement, zoom 10–800 % centré sur le curseur, 100 %, double-clic, déplacement, rotation ±90° | Implémentée, non validée sous Windows | A : `ViewerLogicTests` (`ImageViewport`) ; C |
| Préchargement précédent/suivant (3 images au plus), décodage réduit puis pleine résolution au zoom | Implémentée, non validée sous Windows | C |

## Cut et suppression

| Fonction | Statut | Tests |
|---|---|---|
| Mode rapide (copie, image clé précédente, « début réel » affiché) | Implémentée, non validée sous Windows | A : `CutServiceTests` (contenu image par image, écart entre flux ≤ 40 ms, SHA-256 de l'original inchangé, clip abîmé) |
| Mode précis (libx264 CRF 18 preset medium, ou h264_nvenc si accepté ; audio copié, toutes les pistes) | Implémentée, non validée sous Windows | A : `CutServiceTests` (libx264 ; NVENC non testable sans carte NVIDIA) |
| Noms `_cut`, `_cut_2`… sans jamais écraser (`-n`, revérification avant renommage) | **Terminée et testée** | A : `CutUnitTests`, `CutServiceTests` |
| Vérification (flux vidéo, nombre de pistes audio, durée, décodage complet), temporaire supprimé en cas d'échec ou d'annulation | **Terminée et testée** | A : `CutServiceTests` (échecs simulés, annulation) |
| Interface du Cut (frise à deux poignées, I/O, champs h:mm:ss.mmm, aperçu, progression, temps restant, annulation) | Implémentée, non validée sous Windows | C |
| Proposition de suppression (« Non » par défaut), suppression définitive en 3 tentatives, messages | Implémentée, non validée sous Windows | A : `DeletionTests`, `CutServiceTests` (bout en bout avec suivi du dossier) ; C |
| FFmpeg absent → Cut désactivé avec explication | Implémentée, non validée sous Windows | A : `CutServiceTests` |

## Intégration Windows et livraison

| Fonction | Statut | Tests |
|---|---|---|
| Arguments (espaces, accents, chemins longs, UNC), premier fichier si plusieurs | Implémentée, non validée sous Windows (B réussi pour espaces et accents) | B : chemin avec espaces et accents dans le test de fumée ; C |
| Instance unique (canal nommé), fenêtre ramenée au premier plan | Implémentée, non validée sous Windows (B réussi) | B : seconde instance du test de fumée ; C |
| Installateur Inno Setup par utilisateur (HKCU, menu Démarrer, désinstallation qui garde les réglages) | Implémentée, non validée sous Windows (A et B réussis ; installation à tester) | A : `InstallerTests` (extensions déclarées) ; B : compilation ; C |
| Version portable sans associations, sommes SHA-256, release sur étiquette `v*` | Implémentée, non validée sous Windows (B réussi, release v0.1.0 publiée ; version portable à essayer) | B ; C |
| Performances : chronos au journal (ouverture → première image, étapes du démarrage, étapes de LibVLC, gels de l'interface > 100 ms) | Implémentée, non validée sous Windows (B : chronos journalisés, voir plus haut) | A : `LoggerTests` ; mesures à faire sur ton PC (C) |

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

### Version 0.2

15. **Périmètre** : le cahier des charges excluait le glissement (« swipe ») et la mise à jour par le réseau. La demande 0.2 les réclame : elle fait foi.
16. **Glissement** : seuils de 10 unités (au-delà, ce n'est plus un clic ni un maintien) et de 80 unités horizontales, déplacement au moins 1,5 fois plus horizontal que vertical. Un maintien immobile qui a déjà déclenché le 2x reste un 2x jusqu'au relâchement. Sur une photo ajustée à la fenêtre, le glissement change aussi de photo ; sur une photo zoomée, il la déplace.
17. **Flèches latérales** : cachées en début et en fin de liste, présentes aussi pour les photos et les sons. Les boutons précédent et suivant de la barre restent en place (réglage « Boutons Précédent / Suivant »).
18. **Clic droit** : masque aussi le badge de vitesse, les indicateurs et les messages ; la carte d'erreur (qui demande une action) reste visible. Une action au clavier ou un clic gauche refait apparaître le HUD, comme un mouvement de souris.
19. **Recalage de la vitesse** : activé par défaut ; réglage caché `speedChangeResync` pour le désactiver ([DECODAGE.md](DECODAGE.md#changement-de-vitesse)).
20. **Lecteur par défaut** : la section est en haut des réglages et remplace l'ancien bouton « Associations de fichiers… ». La version portable peut aussi créer ses associations, vers son propre dossier. L'installateur n'associe plus HEIC et AVIF : le bouton le fait si le codec est présent.
21. **Nouveaux conteneurs** : lus, mais non découpables tant que le Cut n'est pas testé sur eux.

### Zoom de la vidéo

22. **Technique** : WPF ne peut pas transformer la vidéo, dessinée par LibVLC dans une fenêtre native. Le zoom demande donc à la sortie vidéo de n'afficher qu'une partie de l'image (recadrage), à la place de l'image entière. Conséquence : les bandes noires éventuelles (vidéo 4:3 dans une fenêtre 16:9) restent en place ; l'image zoomée ne déborde pas dedans. Le recadrage se fait au pixel près de la vidéo source.
23. **Paliers** : 100, 125, 150, 175, 200, 250, 300, 400, 500, 600 et 800 % (`VideoZoom.Steps`). Un cran de molette = un palier. Les molettes à défilement fin additionnent leurs petits pas jusqu'à un cran.
24. **Déplacement** : bouton central maintenu, ou clic gauche maintenu et glissement (comme pour les photos zoomées). À 100 %, le glissement au clic gauche change toujours de clip ; zoomé, il déplace l'image et ne change jamais de clip. Le clic court (pause) et le maintien immobile (2x) restent inchangés.
25. **Retour à 100 %** : touche Z, Échap quand il n'y a rien d'autre à fermer, molette vers le bas. Chaque ouverture de fichier remet l'image entière. Le plein écran conserve le zoom en cours.
26. **HUD** : pendant le maintien du clic droit, les mouvements de souris ne font ni apparaître ni disparaître le HUD. Le clic droit n'est interprété comme « masquer le HUD » que s'il n'y a eu aucun cran de molette avant le relâchement.
27. **Photos** : clic droit maintenu + molette zoome aussi la photo (comme la molette seule), sans masquer le HUD.
