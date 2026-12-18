# Versions

Les notes de chaque release GitHub sont tirées de ce fichier (section dont le titre commence par l'étiquette).

## v0.5.0 — 18 décembre 2026

Nouveau moteur de lecture, mpv : il supprime les causes de la coupure du son au retour de x2 à x1 et du son qui continuait pendant une pause en fin de clip (mesuré dans la CI, à confirmer à l'oreille), et le zoom est fait au rendu de l'image. LibVLC reste disponible en secours. Nouveau bouton de mise à jour dans les réglages. Les réglages existants sont conservés.

**Corrections**

- **Silence au retour de x2 à x1.** Cause, trouvée dans le code de LibVLC 3 : le son part vers la carte son jusqu'à 2 s à l'avance, déjà traité à l'ancienne vitesse. Pour le jeter, la v0.3 relançait la piste audio, et le son déjà lu dans le fichier était perdu, d'où environ une seconde de silence. mpv change la vitesse au fil de l'eau, sans relance, repositionnement ni vidage du son : le son continue. Mesuré dans la CI sur 10 changements de vitesse : son et image avancent ensemble à 0,12 s près au plus (le tampon de la carte son), écart de synchronisation de 80 ms au plus.
- **Pause près de la fin : l'image s'arrête mais le son continue, puis manque à la reprise.** Cause, également dans LibVLC 3 : à la fin du fichier, LibVLC attend que la carte son ait tout joué en gardant un verrou que la pause doit aussi prendre ; la pause n'était donc appliquée qu'une fois le son fini. Même racine que le problème précédent (le son préparé d'avance), mais un autre mécanisme. Avec mpv, la pause arrête le son et l'image au même instant, et la reprise repart au même endroit : vérifié dans la CI à 4,9 s, 2 s, 0,9 s et 0,3 s de la fin. Ce test a montré que mpv, réglé par défaut, avait une version réduite du même défaut dans les 0,2 à 0,4 dernières secondes (enchaînement audio « sans blanc ») : ce réglage, inutile ici, est désactivé.
- **Zoom.** L'agrandissement est fait par mpv au rendu de l'image, dans la zone vidéo, que le décodage soit matériel ou logiciel. Il ne dépend plus du recadrage de LibVLC, dont le résultat changeait selon le décodage. Toujours ancré sous le curseur, avec déplacement jusqu'aux bords exacts, retour exact à 100 % et mini-carte.
- **Après la fin d'un clip**, cliquer dans la barre de progression reprend la lecture à l'endroit cliqué.

**Nouveautés**

- **Mises à jour** : engrenage → Tous les réglages → section « Mises à jour », sous « À propos ». « Vérifier les mises à jour » interroge les versions publiées sur GitHub. « Mettre à jour maintenant » télécharge l'installateur et vérifie sa taille et son empreinte SHA-256 (celles de `SHA256SUMS.txt`, publié avec chaque version) ; il n'est lancé que s'il est identique. Ultimate Player se ferme, s'installe par-dessus l'ancienne version et se relance, réglages conservés. Version portable : la page de la version s'ouvre. Aucune vérification automatique, rien d'envoyé à part la requête anonyme à GitHub.
- **Démarrage** : la lecture est lancée quand mpv confirme que le fichier est chargé. Si aucune image n'arrive en 15 s, le message « La lecture ne démarre pas » remplace l'écran noir, avec un bouton pour réessayer.
- **Image par image** : Alt+← recule maintenant d'exactement une image.
- **Moteur de lecture** au choix dans les réglages (Décodage) : mpv (recommandé) ou LibVLC (secours). L'installateur grossit en conséquence (libmpv-2.dll, qui contient FFmpeg : 98,6 Mo avant compression).

**Validé**

- 307 tests automatiques, sous Linux et dans la CI Windows.
- Test d'interface Windows avec mpv : 224 vérifications réussies. Notamment : première image 0,3 s après l'ouverture depuis l'Explorateur (1,8 s après le lancement du processus, sur une machine sans carte graphique) et 0,07 à 0,17 s pour les fichiers suivants ; maintiens répétés et changements de vitesse sans repositionnement ; pause près de la fin ; image par image exacte dans les deux sens ; zoom de 125 à 300 % sur des vidéos 16:9, 21:9, 4:3, verticale et de téléphone, avec arrêt aux quatre bords ; bouton de mise à jour (essai à blanc : la v0.4.0 publiée est téléchargée et son empreinte vérifiée, sans l'installer) ; décodage d'un échantillon de chaque format déclaré.

**À vérifier par toi**

- Le son à l'oreille : la CI n'a pas de carte son (mpv y utilise une sortie muette qui garde la même horloge).
- L'écran noir au premier démarrage : il ne se reproduit pas dans la CI, et sa cause sur ton PC n'est pas connue. Si le message « La lecture ne démarre pas » apparaît, envoie le journal.
- Le zoom en décodage matériel sur ton PC (le runner n'a pas de carte graphique).
- La première vraie mise à jour se fera de la v0.5.0 vers la version suivante : jusque-là, le bouton ne peut répondre que « déjà à jour ».
- Tests 16 à 21 de `docs/TESTS_MANUELS.md`.

## v0.4.0 — 16 décembre 2026

Zoom corrigé pour les vidéos de téléphone, nouvelle barre de commandes inspirée de Films et TV, image par image, fenêtre adaptée à la vidéo et retour au premier plan. Les réglages existants sont conservés.

**Corrections**

- **Zoom : image réduite à une bande étroite, mini-carte décalée.** Cause : les vidéos de téléphone sont souvent enregistrées couchées et affichées tournées ; le zoom ignorait cette consigne, et LibVLC recadre l'image déjà tournée. Le recadrage demandé sortait alors de l'image, et LibVLC n'en affichait qu'une bande. Le zoom lit désormais l'orientation et calcule tout dans l'image affichée. Vérifié sur une vidéo de téléphone et sur des vidéos 16:9, 21:9 et 4:3, de 125 à 300 %, jusqu'aux quatre coins.
- **Fenêtre qui ne revenait pas au premier plan.** Cause : les commandes sont dans une fenêtre transparente qui ne s'active pas au clic ; cliquer sur la vidéo ne ramenait donc jamais Ultimate Player devant, seule sa barre de titre le faisait. Un clic sur la vidéo active maintenant la fenêtre principale, sans « toujours au premier plan ».
- **Bandes noires sur les côtés en fenêtre.** Cause : une fenêtre de 1280×720 laisse, avec sa barre de titre, une zone vidéo un peu plus large que le 16:9. En mode fenêtré, la hauteur de la fenêtre suit maintenant la forme des vidéos horizontales, sans étirer ni rogner l'image (réglage « Adapter la fenêtre à la forme de la vidéo »).

**Nouveautés**

- **Barre de commandes** : volume en bas à gauche (haut-parleur, barre précise de 0 à 100 %, pourcentage) ; au centre précédent, −10 s, lecture / pause (bouton rond, plus grand), +30 s et suivant, avec des icônes simples ; à droite x1, engrenage et plein écran ; temps écoulé et durée de part et d'autre de la barre de progression. Le menu des vitesses est classé en Ralenti, Vitesse normale et Lecture accélérée. Maj+→ garde son pas de 10 s.
- **Image par image** : Alt+→ met en pause et avance d'exactement une image ; Alt+← recule d'environ une image (LibVLC 3 ne permet pas de recul exact, voir `docs/DECODAGE.md`).

**Inchangé, à décider**

- Le court silence au retour de x2 à x1 reste celui de la v0.3. Avec LibVLC 3, un changement de vitesse sans aucune coupure n'est pas possible proprement (le son est préparé 2 s à l'avance). La solution envisagée est le moteur mpv, qui permettrait aussi le recul exact image par image. Elle n'est pas faite dans cette version (voir `docs/STATUT.md`).

**Validé**

- 287 tests automatiques, sous Linux et dans la CI Windows.
- Test d'interface Windows : 194 vérifications réussies, dont la disposition de la barre (lecture / pause centré au pixel près, tous les boutons sur une même ligne), le volume (clic sur la barre, valeur précise, flèche haut, moteur audio), +30 s et −10 s, l'image par image, la vidéo de téléphone (même zone sous le curseur après le zoom, mini-carte en portrait), les vidéos 21:9 et 4:3 de 125 à 300 % et leurs quatre coins, les bandes noires remplies en plein écran, et le retour au premier plan devant une autre fenêtre.

**À vérifier par toi**

- L'aspect de la nouvelle barre et des icônes, le ressenti de l'image par image, le zoom sur tes propres vidéos de téléphone et ShadowPlay, la fenêtre qui s'adapte : tests 12 à 15 de `docs/TESTS_MANUELS.md`.

## v0.3.0 — 15 décembre 2026

Corrections de lecture, barre de fenêtre en plein écran, nouvelle barre du bas et zoom revu. La mise à jour depuis le dépôt n'est toujours pas incluse. Les réglages existants sont conservés.

**Corrections**

- **Retour de x2 à x1 : petit retour en arrière, boucle et artefacts.** Cause, trouvée dans le code de LibVLC 3 : la correction de la v0.2 repositionnait la lecture sur la position rapportée par LibVLC, qui est en retard sur l'image affichée (elle n'est rafraîchie que toutes les 250 ms et retranche ce qui est en mémoire). La lecture reculait donc à chaque changement de vitesse, et la recherche redécodait depuis l'image clé précédente. Désormais, la position n'est plus jamais touchée : seule la piste audio est relancée pour jeter le son préparé à l'ancienne vitesse. Contrepartie : un court silence après chaque changement, à juger à l'oreille (détails dans `docs/DECODAGE.md`).
- **Zoom : bandes noires conservées.** La partie visible gardait les proportions de la vidéo, donc les bandes de l'image ajustée. L'image agrandie remplit maintenant toute la zone dans chaque sens où elle la dépasse, sans déformation, pour les vidéos horizontales comme verticales, et le déplacement s'arrête exactement aux bords de l'image.
- Le zoom est recalculé quand la fenêtre change de taille ou passe en plein écran.

**Nouveautés**

- **Plein écran** : la souris tout en haut de l'écran fait apparaître une barre par-dessus la vidéo, avec le nom du clip, Réduire, Quitter le plein écran et Fermer. Elle disparaît peu après, sans interrompre la lecture ni changer la taille de la vidéo.
- **Barre du bas** : à gauche, un bouton « x1 » qui affiche la vitesse réellement appliquée, et la roue dentée juste à côté ; à droite, le plein écran. Le bouton ouvre un petit menu des vitesses (0,25x à 4x, avec 2,5x en plus), la vitesse en cours cochée ; le choix s'applique aussitôt. Un clic à côté ferme le menu sans mettre en pause.
- **Mini-carte du zoom** : en bas à droite au-dessus de 100 %, l'image entière en miniature et un rectangle bleu pour la partie visible, qui suit en direct. Clic pour y aller (déplacement en douceur), glisser le rectangle, bouton « 100 % » pour revenir à l'image entière.

**Validé**

- 269 tests automatiques, sous Linux et dans la CI Windows.
- Test d'interface Windows (UI Automation, vrais clics) : 136 vérifications réussies. Notamment : cinq maintiens du clic de suite sans aucun repositionnement ni rechargement, le temps écoulé avançant à chaque fois ; vitesses au clavier et par le menu ; barre plein écran (affichage, Réduire puis restauration, Quitter le plein écran, Fermer) ; zoom à 150 % qui remplit la bande noire de 100 %, arrêt aux quatre bords à 200 %, mini-carte (clic, glisser, bouton 100 %), vidéo verticale, retour à 100 % au clip suivant.
- Ce test a révélé que la barre du bas recouvrait le bouton « 100 % » de la mini-carte : corrigé.

**À vérifier par toi**

- Le son au retour de x2 à x1 (court silence attendu, la CI n'a pas de carte son), l'aspect de la barre plein écran, de la mini-carte et de la barre du bas : tests 8 à 11 de `docs/TESTS_MANUELS.md`.

## v0.2.0 — 15 décembre 2026

Corrections et améliorations demandées après les essais de la v0.1.0. La mise à jour depuis le dépôt (lot 2) n'est pas encore incluse : elle attend des choix sur le dépôt, voir `docs/STATUT.md`.

**Corrections**

- **Panneau Cut toujours affiché, croix sans effet.** Cause : le panneau prenait le Cut pour contexte de données, mais sa visibilité était liée à `Cut.IsOpen` comme s'il était resté dans le contexte du lecteur. La liaison échouait, et le panneau restait donc visible quoi qu'il arrive. Il est maintenant fermé par défaut, la croix le ferme vraiment, et la vidéo continue. Un test automatique détecte désormais ce type d'erreur.
- **À-coup de 0,5 à 1 s après un changement de vitesse.** Cause, trouvée dans le code de LibVLC 3 : le son est préparé jusqu'à 2 s à l'avance, à l'ancienne vitesse, puis rattrapé lentement. La lecture est maintenant recalée sur la position exacte à chaque changement effectif ; les demandes rapides sont fusionnées et les appels superflus supprimés. Détails et réglage dans `docs/DECODAGE.md`.

**Nouveautés**

- Grandes flèches précédent / suivant à gauche et à droite de la vidéo, blanches, bleues au survol.
- Glissement : maintenir le clic gauche et glisser vers la droite pour le clip suivant, vers la gauche pour le précédent. Un maintien sans bouger reste le 2x.
- Clic droit sur la vidéo : tout le HUD disparaît, la lecture continue ; un vrai mouvement de souris le fait revenir. Les contrôles ne clignotent plus quand la souris est presque immobile.
- Réglages, **Lecteur par défaut** : le bouton « Définir Ultimate Player comme lecteur par défaut » prépare les associations, ouvre la page officielle de Windows et affiche ce que Windows a réellement retenu. HEIC et AVIF ne sont associés que si leur codec Windows est présent.
- **Zoom de la vidéo à la souris** : clic droit maintenu + molette, centré sur le curseur (le point visé reste sous la souris), de 100 % à 800 %, avec un passage animé et un indicateur temporaire. Pour se déplacer dans l'image zoomée : bouton central ou glisser. Touche Z pour revenir à 100 % ; chaque fichier s'ouvre à 100 %. Le zoom est appliqué par la sortie vidéo de LibVLC (recadrage), sans relancer le décodage. Un clic droit simple masque toujours le HUD.
- Nouveaux conteneurs vidéo : `.mts`, `.m2ts`, `.3gp`, `.vob`, `.ogv`, `.asf`. Ils se lisent, mais ne se découpent pas.
- Nom affiché « Ultimate Player » (interface, installateur, Windows). Les identifiants techniques, les réglages et l'emplacement d'installation ne changent pas.

**Validé**

- 265 tests automatiques, sous Linux et dans la CI Windows.
- Nouveau test d'interface Windows (UI Automation, vrais clics), à chaque passage de la CI : Cut, clic droit, flèches, glissement, vitesses, bouton lecteur par défaut, et décodage réel d'un échantillon de chacun des 17 conteneurs vidéo déclarés, et le zoom (ancrage sous le curseur mesuré, limites, déplacement, retour à 100 %). 65 vérifications réussies.
- Ce test a révélé un blocage suivi d'un plantage en enchaînant beaucoup de fichiers. En cause : la pré-analyse LibVLC des fichiers voisins, libérée en pleine analyse. Elle est remplacée par une simple lecture anticipée du fichier, et le même scénario passe désormais sans incident.

**À vérifier par toi**

- Le ressenti des gestes et des flèches, le son aux changements de vitesse (la CI n'a pas de carte son) et les écrans Windows des applications par défaut : tests 1 à 6 de `docs/TESTS_MANUELS.md`.

## v0.1.0 — 15 décembre 2026

Première version téléchargeable, à tester sous Windows. Toutes les fonctions du cahier des charges sont implémentées. La plupart restent **à valider à la main sous Windows** avec la checklist `docs/TESTS_MANUELS.md` ; le statut de chaque fonction est dans `docs/STATUT.md`.

**Contenu**

- Lecture vidéo et audio par LibVLC 3.0.24 (décodage matériel, « Réessayer en décodage logiciel »), photos (WIC, WebP par SkiaSharp), GIF animés.
- Liste temporaire du dossier : tri naturel ou par date, suivi en direct, aléatoire, boucle du clip ou du dossier, suivant automatique.
- Maintien du clic → 2x, vitesses de 0,25x à 4x, raccourcis clavier, contrôles superposés à la vidéo, plein écran, thèmes sombre et clair.
- Cut rapide (copie sans perte) et précis (réencodage H.264), sans jamais écraser de fichier ; proposition de supprimer l'original, « Non » par défaut.
- Installateur par utilisateur (sans droits administrateur), version portable, empreintes SHA-256. FFmpeg 7.1.1 (GPL v3) est fourni comme programme séparé dans `tools\`, avec sa licence.

**Validé**

- 215 tests automatiques, sous Linux et dans la CI Windows.
- Test de fumée Windows : lancement sur une vidéo, seconde instance avec une photo, captures d'écran, journal sans erreur.

**Pas encore validé ou à faire**

- Tout ce qui demande tes tests manuels (Explorateur, ressenti, affichage, Cut sur un vrai clip).
- Tolérance aux clips NVIDIA ShadowPlay : à régler sur 3 à 5 clips problématiques que tu fourniras.
- Démarrage à froid : 2,0 s sur le runner de la CI (sans GPU), pour une cible de 1,0 s. À mesurer sur ton PC avec le « Journal de performance ».
