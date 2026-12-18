# Tests manuels sous Windows (niveau C)

À dérouler sur la version installée (release ou artefact de la CI). Cocher chaque ligne, noter le résultat et, en cas d'échec, joindre le journal (`%LOCALAPPDATA%\UltimatePlayer\logs\UltimatePlayer.log`).

Pour les mesures de temps : activer **Réglages, Diagnostic, Journal de performance**. Chaque ouverture écrit alors une ligne `Perf ouverture → première image : … ms` dans le journal.

## Version 0.5 (moteur mpv, mises à jour)

La v0.5 change de moteur de lecture : mpv remplace LibVLC, qui reste en secours. Ces tests sont prioritaires ; ceux des versions précédentes restent valables.

**Test 16 — Retour de x2 à x1 : le son continue** (casque, un clip avec de la parole et un avec de la musique)
- [ ] Maintenir le clic (x2) 1 s, relâcher ; puis 5 s, relâcher ; recommencer une dizaine de fois, vite et lentement.
- [ ] Au relâchement, le son continue sans silence. Un très court instant (environ 0,1 à 0,2 s) peut encore être à l'ancienne vitesse : c'est le tampon de la carte son, pas une coupure.
- [ ] Image et son restent synchronisés (lèvres, coups de musique), sans retour en arrière ni image répétée.

**Test 17 — Pause près de la fin d'un clip**
- [ ] Mettre en pause quand il reste environ 5 s, 2 s, 1 s, puis une demi-seconde : le son s'arrête au même instant que l'image.
- [ ] Attendre quelques secondes, relancer : le son reprend exactement où il s'était arrêté, sans silence, et le clip se termine normalement.
- [ ] Même chose après un passage en x2, et sur plusieurs types de fichiers (ShadowPlay, téléphone, MKV…).
- [ ] Une fois le clip terminé, cliquer dans la barre de progression : la lecture reprend à l'endroit cliqué, pas au début.

**Test 18 — Zoom (comme sur un stream Discord)**
- [ ] Réglages → Décodage sur **Auto (matériel)** (là où la v0.4 échouait chez vous) : zoomer à 125, 150, 200, 300 % et plus sur une vidéo 16:9, une 21:9 ou 4:3, une verticale et une vidéo de téléphone.
- [ ] Déplacer l'image dans toutes les directions jusqu'aux quatre coins : elle suit la souris, sans saut, sans bande noire parasite, sans déformation ; elle s'arrête net aux bords.
- [ ] La mini-carte suit en direct ; la faire glisser déplace la vue.
- [ ] Revenir de 200 % à 100 % : l'image retrouve exactement son cadrage d'origine. Changer de clip : 100 %.

**Test 19 — Mises à jour**
- [ ] Engrenage → Tous les réglages → tout en bas, sous « À propos » : la section « Mises à jour » et le bouton « Vérifier les mises à jour ».
- [ ] Avec la dernière version installée : « Ultimate Player est déjà à jour ».
- [ ] Quand une version plus récente sera publiée : « Mettre à jour maintenant » télécharge, vérifie, ferme l'application, installe et la relance ; les réglages sont conservés et un message confirme la mise à jour.

**Test 20 — Premier démarrage**
- [ ] Après un redémarrage du PC, double-cliquer sur une vidéo dans l'Explorateur : elle démarre seule, image et son.
- [ ] Si elle ne démarre pas, un message « La lecture ne démarre pas » apparaît au bout de 15 s au lieu d'un écran noir : envoyer alors le journal (`%LOCALAPPDATA%\UltimatePlayer\logs\UltimatePlayer.log`, avec le journal de performance activé).

**Test 21 — Compatibilité du nouveau moteur**
- [ ] Rejouer des clips ShadowPlay, de téléphone et les fichiers qui posaient problème : ils se lisent comme avant ou mieux.
- [ ] Si un fichier ne se lit plus avec mpv : Réglages → Décodage → Moteur de lecture → LibVLC, relancer, réessayer, et signaler le fichier.

## Version 0.4 (zoom, barre de commandes, image par image, fenêtre)

**Test 12 — Zoom sur des vidéos variées**
- [ ] Une vidéo filmée au téléphone en portrait : zoom à 150, 200 et 300 % ; l'image ne devient jamais une bande étroite, le point visé reste sous le curseur, la mini-carte est en portrait et son rectangle bleu correspond à ce qu'on voit.
- [ ] Une vidéo 16:9, une 21:9 et une 4:3, en fenêtre puis en plein écran : à chaque niveau, aller dans les quatre coins (bouton central ou clic gauche maintenu) ; pas de zone noire hors de l'image, arrêt net aux bords.
- [ ] Déplacer le rectangle de la mini-carte : la vue suit ; déplacer la vue : le rectangle suit.
- [ ] Revenir à 100 % (molette, Z, bouton « 100 % ») puis changer de clip : image entière, centrée, sans mini-carte.

**Test 13 — Barre de commandes**
- [ ] Disposition : volume en bas à gauche, commandes de lecture au centre (lecture / pause plus grand), x1, engrenage et plein écran à droite, tout aligné.
- [ ] −10 s et +30 s : icônes lisibles, déplacement immédiat de la durée indiquée.
- [ ] Volume : glisser le curseur ; le pourcentage suit à l'unité près, le son change vraiment ; il est retrouvé au lancement suivant. Les flèches haut et bas le changent aussi.
- [ ] Menu des vitesses : familles Ralenti, Vitesse normale, Lecture accélérée ; la vitesse en cours est cochée.

**Test 14 — Image par image**
- [ ] Pendant la lecture, Alt+→ : pause sur l'image suivante. Plusieurs Alt+→ : une image de plus à chaque fois (regarder un objet en mouvement).
- [ ] Alt+← : environ une image en arrière (recul approché avec LibVLC 3). Noter à quel point c'est gênant : un recul exact demanderait le moteur mpv.
- [ ] Après des Alt+flèche, Espace relance la lecture normalement, son et image synchronisés.

**Test 15 — Premier plan et forme de la fenêtre**
- [ ] Ultimate Player en fenêtre, une autre application devant lui en partie : un clic sur la vidéo ramène Ultimate Player devant. Cliquer ensuite sur l'autre application : elle repasse devant (Ultimate Player n'est pas « toujours au premier plan »).
- [ ] Même chose après avoir ouvert puis fermé la page Windows des applications par défaut (bouton des réglages).
- [ ] En fenêtre, une vidéo 16:9 : pas de bandes noires sur les côtés. Une vidéo verticale : la fenêtre ne change pas. Le réglage « Adapter la fenêtre à la forme de la vidéo » désactivé : la fenêtre ne bouge plus.

## Version 0.3 (vitesse, plein écran, zoom)

Nouveautés et corrections de la version 0.3. La CI Windows en vérifie une partie automatiquement (`build/ui-test.ps1`) ; le son, le ressenti et l'aspect se jugent ici.

**Test 8 — Retour de x2 à x1** (casque ou haut-parleurs, clip avec du mouvement et de la parole)
- [ ] Maintenir le clic gauche (x2) quelques secondes, relâcher : la lecture continue **en avant**, sans revenir en arrière, sans rejouer un passage, sans image abîmée.
- [ ] Le refaire dix fois de suite, à des moments différents : même résultat à chaque fois ; le son reste synchronisé avec l'image.
- [ ] Noter ce que l'on entend juste après chaque relâchement : un **court silence** (quelques dixièmes de seconde) est attendu ; un son déformé, un écho ou un retour en arrière ne le sont pas.
- [ ] Même chose avec les touches 0 à 3 et avec le menu des vitesses.
- [ ] Si le court silence gêne : refaire le test avec `"speedChangeResync": false` (voir [DECODAGE.md](DECODAGE.md)) et dire lequel est préférable.

**Test 9 — Barre du bas et menu des vitesses**
- [ ] À gauche de la barre : un bouton « x1 », la roue dentée juste à côté ; à droite : le bouton plein écran.
- [ ] Clic sur « x1 » : un petit menu s'ouvre (0,25x à 4x, dont 2,5x), la vitesse en cours est cochée.
- [ ] Choisir 1,5x : appliqué tout de suite, le menu se ferme, le bouton affiche « x1,5 », la lecture ne s'arrête pas.
- [ ] Rouvrir le menu puis cliquer ailleurs (sur la vidéo) : le menu se ferme, sans pause.
- [ ] Pendant un maintien du clic, le bouton affiche « x2 », puis revient à la vitesse choisie au relâchement.

**Test 10 — Plein écran : barre de fenêtre**
- [ ] En plein écran, amener la souris tout en haut de l'écran : une barre apparaît par-dessus la vidéo avec le nom du clip, Réduire, Quitter le plein écran et Fermer. La vidéo ne bouge pas, ne change pas de taille, continue de jouer.
- [ ] Éloigner la souris : la barre disparaît après un court instant ; elle n'apparaît pas au milieu de l'écran ni en mode fenêtré.
- [ ] Réduire : la fenêtre se réduit ; la rouvrir depuis la barre des tâches : retour en plein écran.
- [ ] Quitter le plein écran : la fenêtre retrouve sa taille d'avant. Fermer : l'application se ferme normalement.
- [ ] Les contrôles du bas, les flèches et le clic droit fonctionnent comme avant pendant que la barre est visible.

**Test 11 — Zoom sans bandes noires et mini-carte**
- [ ] Vidéo 16:9 dans une fenêtre plus haute (ou en plein écran sur un écran 16:10 ou 4:3) : à 150 %, l'image remplit toute la zone ; plus de bandes noires en haut et en bas.
- [ ] À 200 % et plus : se déplacer jusqu'aux quatre bords (bouton central ou clic gauche maintenu) ; tout le contenu est accessible, le mouvement s'arrête net au bord, sans zone vide ni déformation.
- [ ] Vidéo verticale (téléphone) : même chose, sans déformation.
- [ ] Une mini-carte apparaît en bas à droite dès que le zoom dépasse 100 % : image entière en miniature, rectangle bleu de la zone visible qui suit les déplacements en direct.
- [ ] Clic sur la mini-carte : la vue s'y déplace en douceur. Glisser le rectangle : la vue suit. Bouton « 100 % » : retour à l'image entière, la mini-carte disparaît.
- [ ] La mini-carte disparaît aussi avec un clic droit simple (HUD masqué) et au clip suivant (qui s'ouvre à 100 %).
- [ ] Changer de vitesse pendant le zoom : le zoom ne bouge pas.

## Version 0.2 (corrections et améliorations)

Ces tests couvrent les nouveautés de la version 0.2. La CI Windows en exécute automatiquement une partie (`build/ui-test.ps1`, voir [STATUT.md](STATUT.md)) : ici, il s'agit de les refaire à la main, avec le ressenti, le son et un vrai bureau Windows.

**Test 1 — Panneau Cut**
- [ ] Ouvrir une vidéo : le panneau Cut est fermé.
- [ ] Roue dentée, **Découper (Cut)** : le panneau s'ouvre au-dessus de la barre de lecture.
- [ ] Clic sur la croix : le panneau disparaît complètement ; la vidéo reste visible et continue de jouer.
- [ ] Le rouvrir, définir une sélection, le refermer : aucun export, aucune suppression.

**Test 2 — Flèches latérales**
- [ ] Une grande flèche blanche à gauche et à droite, au milieu de la hauteur, sur un fond à peine visible.
- [ ] Survol : la flèche survolée passe au bleu, en fondu ; l'autre reste blanche.
- [ ] Flèche droite : clip suivant ; flèche gauche : clip précédent. En début ou en fin de liste, la flèche concernée n'apparaît pas.
- [ ] Les flèches disparaissent avec le reste des contrôles.

**Test 3 — Glissement**
- [ ] Maintenir le clic gauche sur la vidéo et glisser franchement vers la droite : clip suivant, une seule fois par geste. Vers la gauche : clip précédent.
- [ ] Un simple clic met en pause ou relance, sans changer de clip ; un petit tremblement pendant le clic non plus.
- [ ] Un maintien sans bouger passe en 2x ; le relâchement revient à la vitesse d'avant.
- [ ] Glisser en partant d'un bouton, de la barre de progression, d'un menu ou du panneau Cut ne change pas de clip.
- [ ] Sur une photo ajustée à la fenêtre, le glissement change aussi de photo ; sur une photo zoomée, il déplace l'image.

**Test 4 — Vitesse** (casque ou haut-parleurs)
- [ ] 1x → 2x → 1x → 0,5x → 1x → 1,5x → 3x → 1x (menu, touches 0 à 3, maintien du clic) : le son garde sa hauteur, reste synchronisé avec l'image et ne se déforme plus après le changement.
- [ ] Noter s'il reste un à-coup, et sa nature : image figée un court instant (contrepartie du recalage), ou son déformé (ancien défaut).
- [ ] Changer plusieurs fois de vitesse très vite : la lecture reste stable.
- [ ] Si l'image figée gêne plus que l'ancien défaut : refaire le test avec `"speedChangeResync": false` (voir [DECODAGE.md](DECODAGE.md)) et indiquer lequel est préférable.

**Test 5 — HUD**
- [ ] Clic droit sur la vidéo : tous les contrôles, les flèches et le badge de vitesse disparaissent ; pas de menu ; la lecture continue.
- [ ] Bouger légèrement la souris (un ou deux pixels) : rien ne revient. La bouger franchement : tout revient.
- [ ] Même chose en plein écran (le curseur disparaît aussi).
- [ ] Souris immobile sur la vidéo : pas de clignotement des contrôles.

**Test 6 — Lecteur par défaut**
- [ ] Réglages : la section **Lecteur par défaut** est en haut, avec l'état lu dans Windows.
- [ ] Cliquer sur **Définir Ultimate Player comme lecteur par défaut** : un message indique que les associations sont préparées et que Windows doit confirmer ; la page des applications par défaut s'ouvre (directement sur Ultimate Player sous Windows 11).
- [ ] Dans Windows, choisir Ultimate Player (bouton « Définir par défaut » s'il existe, sinon type par type). Revenir dans Ultimate Player : l'état se met à jour et liste les extensions qui ne sont pas encore par défaut.
- [ ] Double-clic dans l'Explorateur sur un `.mp4`, un `.mkv`, un `.avi`, un `.mov` et un `.webm`, dont un dans `Vidéos d'été 2026` : ils s'ouvrent dans Ultimate Player.
- [ ] HEIC et AVIF : proposés seulement si les extensions d'images de Windows sont installées.
- [ ] L'application ne dit jamais « par défaut » pour une extension que Windows n'a pas confirmée.

**Test 7 — Zoom de la vidéo** (clic droit maintenu + molette)
- [ ] Curseur au centre, clic droit maintenu, molette vers le haut : l'image s'agrandit par paliers, avec l'indicateur « Zoom 125 % », « Zoom 150 % »… qui disparaît tout seul.
- [ ] Curseur sur un visage à gauche, puis sur un détail en bas à droite : le point visé reste sous le curseur pendant le zoom.
- [ ] Molette vers le bas : retour progressif à 100 % ; un cran de plus à 100 % ne fait rien (l'indicateur reste à « Zoom 100 % »).
- [ ] À 200 % : bouton central maintenu et glissement, puis clic gauche maintenu et glissement : l'image suit la souris et s'arrête aux bords, sans zone vide ; le glissement ne change pas de clip.
- [ ] Clic droit simple : le HUD se masque comme avant. Clic droit maintenu avec molette : le HUD ne bouge pas ; pas de menu ; pas de pause ; vitesse inchangée.
- [ ] Zoomer, puis passer au clip suivant (flèche, glissement à 100 %, clavier) : le nouveau clip est à 100 %. La touche Z revient aussi à 100 %.
- [ ] En plein écran : même comportement. Pendant le zoom, la lecture reste fluide et le son synchronisé.
- [ ] Qualité : à 300 % et plus, l'image reste propre (lissage), sans saccade pendant l'agrandissement.

## Préparation

- [ ] Un dossier de **100 clips** courts. Exemple avec le FFmpeg livré (PowerShell, dans un dossier vide) :

  ```powershell
  $ffmpeg = "$env:LOCALAPPDATA\Programs\UltimatePlayer\tools\ffmpeg.exe"
  1..100 | ForEach-Object { & $ffmpeg -hide_banner -loglevel error -f lavfi -i "testsrc2=size=1280x720:rate=30" -f lavfi -i "sine=frequency=440" -t 5 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest ("clip_{0}.mp4" -f $_) }
  ```

- [ ] Un dossier au nom avec **espaces et accents** (`Vidéos d'été 2026`), contenant quelques vidéos, sons et photos.
- [ ] Les **3 à 5 clips ShadowPlay** problématiques, et un clip de chaque format listé dans le README.
- [ ] Un dossier de **photos** : JPG d'appareil photo ou de téléphone (dont un en portrait avec orientation EXIF), PNG, GIF animé, GIF fixe, TIFF, WebP, et si possible AVIF/HEIC.

## Explorateur et intégration Windows

- [ ] Installation sans droits administrateur ; raccourci dans le menu Démarrer ; avertissement SmartScreen contourné par « Informations complémentaires » puis « Exécuter quand même ».
- [ ] Réglages, **Définir Ultimate Player comme lecteur par défaut** (voir « Version 0.2 », test 6).
- [ ] Application fermée : double-clic sur `clip_50.mp4` → la lecture démarre sans écran d'accueil (chrono : ≤ 1,0 s visé).
- [ ] L'en-tête affiche `clip_50.mp4` et `50 / 100`. Flèche droite → `clip_51.mp4` ; flèche gauche → `clip_50.mp4` (chrono : ≤ 300 ms visé).
- [ ] Application déjà ouverte : double-clic sur un autre fichier → il s'ouvre dans la même fenêtre, qui passe au premier plan (chrono : ≤ 300 ms visé). Une seule fenêtre UltimatePlayer.
- [ ] Clic droit, **Ouvrir avec**, UltimatePlayer, sur une vidéo, un son et une photo.
- [ ] Dossier avec espaces et accents : ouverture et navigation correctes.
- [ ] Sélection de plusieurs fichiers puis Entrée : seul le premier s'ouvre, sans erreur.
- [ ] Désinstallation : l'application disparaît, `%APPDATA%\UltimatePlayer\settings.json` reste.
- [ ] Version portable : fonctionne depuis un dossier quelconque ; le réglage Associations indique la version portable.

## Navigation et liste

- [ ] Fin de liste : flèche droite sur le dernier fichier ne fait rien ; idem à gauche sur le premier. Avec **Boucler le dossier** : passage au premier / dernier.
- [ ] Flèche droite maintenue : les fichiers défilent, l'interface ne gèle pas (dossier de 100 clips, puis de 500 si possible).
- [ ] Ajout d'un fichier dans le dossier pendant la lecture → il apparaît dans la liste (le total `x / n` change).
- [ ] Suppression du fichier en cours depuis l'Explorateur (si Windows l'autorise) → passage au suivant avec un message discret.
- [ ] Renommage du fichier en cours → l'en-tête suit le nouveau nom.
- [ ] Aléatoire : aucun fichier ne revient avant que tous soient passés ; Précédent revient dans l'ordre réellement vu ; désactiver l'aléatoire reprend l'ordre du nom à partir du fichier courant.
- [ ] Tri par date de modification (Réglages) : l'ordre change, la position est mise à jour.
- [ ] Lire le suivant automatiquement ; Boucler le clip (R) : le clip recommence.

## Lecture, vitesse, maintien du clic

- [ ] Clic court sur la vidéo : pause / lecture. Double-clic : plein écran, et l'état lecture/pause reste le même qu'avant.
- [ ] Maintien du clic gauche sur la vidéo : passage en 2x (indicateur « 2x ») ; relâchement : retour à 1x.
- [ ] Même test à 0,5x : retour à 0,5x. À 2x ou 3x : le maintien ne change rien. En pause : rien.
- [ ] Maintien puis relâchement **hors de la fenêtre** : retour à la vitesse d'origine, rien ne reste bloqué. Maintien puis Alt+Tab : vitesse d'origine rétablie.
- [ ] Aucun 2x en maintenant le clic sur les boutons, la barre de progression ou les menus.
- [ ] Vitesses 0,25x à 4x par le menu, touches 0/1/2/3 (avec et sans Maj) ; changement immédiat ; badge de vitesse affiché quand ≠ 1x ; **écoute** : son sans effet « chipmunk » ; noter si 3x et 4x sont audibles.
- [ ] Relancer l'application : vitesse revenue à 1x.

## Contrôles et interface

- [ ] Les contrôles apparaissent au mouvement de la souris, disparaissent après 3 s (puis 2 s et 5 s via les Réglages), avec un fondu ; ils restent en pause, au survol de la barre, menu ouvert.
- [ ] En plein écran, le curseur disparaît avec les contrôles et revient au mouvement.
- [ ] Barre de progression : plus épaisse au survol, temps affiché au-dessus du curseur, clic et glisser pour se déplacer.
- [ ] −10 s / +10 s (boutons et Maj + flèches) ; volume (bouton, curseur, flèches haut/bas avec indicateur, M).
- [ ] Temps écoulé / durée en `mm:ss`, et `h:mm:ss` pour une vidéo de plus d'une heure.
- [ ] Les contrôles restent alignés sur la vidéo quand on déplace, redimensionne, agrandit, réduit et restaure la fenêtre, et sur un second écran (mise à l'échelle différente si possible).
- [ ] Échap : quitte le plein écran ; sinon ferme le menu, le panneau des réglages, puis le Cut.
- [ ] Glisser-déposer d'un fichier dans la fenêtre.
- [ ] Thème clair puis sombre : changement immédiat, conservé au relancement.
- [ ] Processeur proche de 0 % en pause (Gestionnaire des tâches) ; mémoire ≤ 300 Mo en lecture 1080p.

## Décodage et erreurs

- [ ] Un clip de chaque format listé : lecture correcte (noter les formats réellement décodés, pour le README).
- [ ] Les 3 à 5 clips ShadowPlay : lecture, synchronisation, artefacts ; avec décodage Auto puis Logiciel. Noter le comportement de chacun (voir [DECODAGE.md](DECODAGE.md)).
- [ ] Fichier illisible (par exemple un `.mp4` contenant du texte) : message clair, boutons « Passer au fichier suivant » et « Réessayer en décodage logiciel », flèches toujours actives, aucun plantage.
- [ ] Fichier tronqué (copie interrompue) : « Lecture interrompue à mm:ss ».
- [ ] Clé USB retirée pendant la lecture : message, aucun plantage.
- [ ] Le journal contient le chemin de chaque fichier ouvert.

## Photos

- [ ] Ouverture d'une photo depuis l'Explorateur ; flèches vers une vidéo puis une photo (même navigation).
- [ ] Ajustée à la fenêtre ; molette : zoom centré sur le curseur, de 10 % à 800 % ; boutons + / − et touches + / − (clavier principal et pavé numérique).
- [ ] Bouton 100 % ; double-clic : bascule ajustement / 100 % ; glisser pour déplacer une image agrandie.
- [ ] Rotation gauche / droite (boutons) et R ; le fichier n'est pas modifié (date de modification inchangée).
- [ ] Photo de téléphone en portrait : orientation correcte (EXIF).
- [ ] Très grande image (plus de 6000 px) : affichage rapide, puis netteté complète en zoomant.
- [ ] GIF animé : animation en boucle ; GIF fixe : affiché comme une photo.
- [ ] WebP ; AVIF et HEIC (avec et sans les extensions d'images de Windows : message « Format non pris en charge sur cet ordinateur »).
- [ ] Plein écran (F, Échap) ; contrôles qui se masquent.

## Cut de bout en bout (sur un vrai clip)

- [ ] Roue dentée, **Découper (Cut)** : panneau avec frise, poignées, champs Début/Fin, durée de la sélection.
- [ ] Poignées déplaçables, hors sélection assombri ; I / O placent début et fin à la position actuelle ; champs `h:mm:ss.mmm` synchronisés ; une valeur invalide est refusée avec un message.
- [ ] Aperçu : lecture du début à la fin de la sélection, puis pause.
- [ ] Mode rapide : « Début réel » affiché avec « précision limitée aux images clés » ; export en quelques secondes ; `nom_cut.mp4` créé à côté ; **écoute** de la synchronisation ; toutes les pistes audio présentes (ShadowPlay : micro et son du jeu).
- [ ] Mode précis : progression et temps restant ; coupe à l'image près ; NVENC utilisé si carte NVIDIA (voir le journal), sinon x264.
- [ ] Second export du même passage : `nom_cut_2.mp4`, rien n'est écrasé.
- [ ] Annuler pendant l'export : aucun fichier partiel laissé dans le dossier.
- [ ] Après un export réussi : fenêtre « Votre clip a été découpé avec succès ! ». Entrée, Espace, Échap et la croix valent **Non** : les deux fichiers restent.
- [ ] **Oui, supprimer l'original** : le clip découpé s'ouvre, l'original disparaît du dossier (définitivement, pas dans la Corbeille) et de la liste.
- [ ] Original ouvert dans un autre programme pendant la suppression : message « … Les deux fichiers sont conservés. »
- [ ] Navigation normale ensuite (flèches, nouveau Cut).
- [ ] Sans `tools\ffmpeg.exe` (le renommer) : « Découper (Cut) » désactivé avec l'explication.

## Performances

Activer Réglages, Diagnostic, **Journal de performance**, puis reporter les chronos du journal (bouton « Ouvrir le dossier du journal ») :

- `Perf ouverture → première image : … ; depuis le lancement du processus : …` : le second chiffre, sur la première ouverture, donne le démarrage à froid.
- `Perf étape : …` et `Perf moteur : …` : chronologie détaillée du démarrage (fenêtre, surface vidéo, LibVLC), utile si la cible n'est pas atteinte.
- `Perf gel de l'interface : … ms` : écrit à chaque gel du thread d'interface de plus de 100 ms (aucune ligne = aucun gel). Les gels marqués `(démarrage)` ont lieu pendant la construction des fenêtres et relèvent du chrono de démarrage.
- Mémoire et processeur : Gestionnaire des tâches.

| Mesure | Cible | Mesuré |
|---|---|---|
| Double-clic, application fermée → première image (SSD) | ≤ 1,0 s | |
| Double-clic, application ouverte → première image | ≤ 300 ms | |
| Flèche suivant / précédent → première image | ≤ 300 ms | |
| Navigation rapide, dossier de 500 clips : gel de l'interface | ≤ 100 ms | |
| Mémoire en lecture 1080p | ≤ 300 Mo | |
| Processeur en pause | ≈ 0 % | |
