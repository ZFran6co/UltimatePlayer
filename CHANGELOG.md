# Versions

Les notes de chaque release GitHub sont tirées de ce fichier (section dont le titre commence par l'étiquette).

## v0.2.0 — 15 décembre 2026

Corrections et améliorations demandées après les essais de la v0.1.0 (lot 1 de la [demande 0.2](docs/DEMANDE_0.2.md)). La mise à jour depuis le dépôt (lot 2) n'est pas encore incluse : elle attend des choix sur le dépôt, voir `docs/STATUT.md`.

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
