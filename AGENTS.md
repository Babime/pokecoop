# Consignes pour les agents

PokeCoop : application Windows (.NET 8, WPF). Le [README](README.md) décrit le projet, ses dossiers et ses limites. Réponds en français, avec des mots simples.

## Une demande de fonctionnalité ou de correction ne publie rien

Ne change pas `<Version>`, ne lance pas `tools\livrer.ps1 -Publier` et ne crée ni tag ni release, sauf si l'utilisateur demande de sortir une version. Une version publiée est aussitôt proposée à tous les joueurs.

## « Sors une version » (ou « publie », « fais une release », « mets à jour pour tout le monde »)

Cette demande vaut accord pour toute la procédure, fusion dans `master` comprise. Va jusqu'au bout sans redemander chaque étape.

1. **Contenu.** Regarde `git status` et ce qui a changé depuis le dernier tag `v*`. La version contient le travail de cette conversation et ce qui est déjà dans `master`. D'autres chats peuvent travailler dans le même dossier : si des changements non enregistrés ne viennent pas de toi, demande avant de les inclure. Ne les efface pas et ne les mets pas de côté.
2. **Numéro.** Dans `Directory.Build.props`, augmente `<Version>` à partir de la dernière version publiée : `0.2.0` → `0.3.0` s'il y a une nouveauté, `0.2.0` → `0.2.1` s'il n'y a que des corrections. Un numéro donné par l'utilisateur passe avant.
3. **Nouveautés.** Écris `docs/versions/<version>.md` sur le modèle des précédents : une ligne `- ` par nouveauté, en français, pour les joueurs et sans jargon. PokeCoop affiche ce texte et le coupe à 1500 caractères.
4. **Fusion.** Enregistre le tout sur une branche, ouvre une pull request et fusionne-la dans `master`.
5. **Publication.** Depuis `master` à jour (`HEAD` identique à `origin/master`) et sans fichier non enregistré :
   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\livrer.ps1 -Publier
   ```
   Le script teste, fabrique l'installeur et met en ligne. C'est long : prévois un délai large. Depuis un autre worktree, copie d'abord le dossier `moteurs` du dossier principal, sinon le script télécharge des moteurs plus récents que ceux qui ont été essayés.
6. **Vérification.** `gh release view v<version>` doit montrer une release publiée (ni brouillon ni préversion) avec `releases.win.json`, un `.nupkg`, `PokeCoopApp-win-Setup.exe` et `PokeCoopApp-win-Portable.zip`. Donne ensuite le lien et le résumé des nouveautés.

À ne jamais faire :

- Créer la release à la main ou avec `gh release create` : sans les fichiers de Velopack, PokeCoop ne sait pas l'installer.
- Contourner un refus de `livrer.ps1`. Corrige la cause ; si des tests échouent, rien ne sort.
- Remplacer ou supprimer une version déjà publiée. Un problème se corrige avec un numéro plus élevé.
- Changer `PokeCoopApp` (`--packId`) : les copies déjà installées ne trouveraient plus les mises à jour.
