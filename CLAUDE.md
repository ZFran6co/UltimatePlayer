# Ultimate Player — consignes pour Claude

Lecteur vidéo, audio et photo pour Windows (C# .NET 10, WPF, LibVLC). Lire d'abord `README.md`, puis `docs/STATUT.md` (statut de chaque fonction, choix faits) et `docs/TESTS_MANUELS.md`.

- Répondre en français, simplement.
- Ne jamais déclarer une fonction « terminée et testée » sans test réussi ; signaler honnêtement ce qui reste à vérifier sous Windows.
- Nom affiché : « Ultimate Player ». Les identifiants techniques (`UltimatePlayer.exe`, ProgID, dossiers de réglages) ne changent pas.

## Publier une version (« @claude publie la version X.Y.Z »)

La publication construit l'installateur, la version portable et les empreintes SHA-256 avec la CI (`.github/workflows/ci.yml`), environ 25 minutes. Procédure :

1. Vérifier le numéro : forme `1.2.3` (suffixe de préversion possible, `1.2.3-beta.1`), et strictement plus récent que la dernière release (`gh release list`). Sinon, s'arrêter et l'expliquer dans le ticket ; ne jamais remplacer ni modifier une release existante.
2. Vérifier que `CHANGELOG.md` contient une section `## vX.Y.Z` : les notes de la release en sont tirées. Si elle manque, s'arrêter et demander de l'ajouter ; ne pas inventer de notes.
3. Créer la release sur la branche par défaut (celle du dépôt extrait : `git rev-parse --abbrev-ref HEAD`) :
   `gh release create vX.Y.Z --target <branche> --title "Ultimate Player X.Y.Z" --notes "Construction en cours : l'installateur et la version portable seront ajoutés par la CI (environ 25 minutes)."`
   Ajouter `--prerelease` si le numéro a un suffixe.
4. Attendre 60 secondes, puis vérifier qu'un passage de CI a démarré pour l'étiquette : `gh run list --workflow ci.yml --branch vX.Y.Z`. S'il n'y en a aucun (une release créée avec le jeton du workflow ne déclenche pas la CI), le lancer : `gh workflow run ci.yml --ref vX.Y.Z`. Ne jamais en lancer un second s'il en existe déjà un.
5. Répondre dans le ticket avec le lien de la release et celui du passage de CI. Ne pas annoncer que les fichiers sont disponibles : la CI les ajoute à la fin, et peut échouer.

Interdit pendant une publication : supprimer ou modifier une release ou une étiquette existante, pousser du code, changer les secrets ou les réglages du dépôt.
