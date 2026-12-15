# Versions

Les notes de chaque release GitHub sont tirées de ce fichier (section dont le titre commence par l'étiquette).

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
