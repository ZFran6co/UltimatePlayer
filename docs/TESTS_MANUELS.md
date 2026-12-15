# Tests manuels sous Windows (niveau C)

À dérouler sur la version installée (release ou artefact de la CI). Cocher chaque ligne, noter le résultat et, en cas d'échec, joindre le journal (`%LOCALAPPDATA%\UltimatePlayer\logs\UltimatePlayer.log`).

Pour les mesures de temps : activer **Réglages, Diagnostic, Journal de performance**. Chaque ouverture écrit alors une ligne `Perf ouverture → première image : … ms` dans le journal.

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
- [ ] Réglages, **Associations de fichiers…** ouvre les Applications par défaut ; UltimatePlayer y figure ; le choisir pour `.mp4`.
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
