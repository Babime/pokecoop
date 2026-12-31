# Consignes pour les agents

PokeCoop : application Windows (.NET 8, WPF). Le [README](README.md) décrit le projet, ses dossiers et ses limites. Réponds en français, avec des mots simples.

## Une demande de fonctionnalité ou de correction ne publie rien

Ne change pas `<Version>`, ne lance pas `tools\livrer.ps1 -Publier` et ne crée ni tag ni release, sauf si l'utilisateur demande de sortir une version. Une version publiée est aussitôt proposée à tous les joueurs.

## « Fais Pokémon X en entier » (ou « ajoute le jeu X », « comme Noir »)

Suis [docs/jeu-entier.md](docs/jeu-entier.md) : un thread pour le jeu, toutes ses étapes mises en file d'un coup, une seule pull request à la fin. La demande autorise ce thread ; l'utilisateur n'a rien à relancer ni à préciser.

## Une fonction nouvelle doit suivre dans les prochains jeux

Sans que l'utilisateur ait à le préciser, demande-toi si la fonction dépend du jeu (adresses, programme ajouté, lecture de la mémoire ou de la ROM).

- **Non** (interface, salon, réglages…) : elle marche partout, il n'y a rien à ajouter.
- **Oui** : fais-la pour les jeux déjà pris en charge que la demande vise. Dans la même pull request, ajoute une ligne au tableau des mécaniques de [docs/ajouter-un-jeu.md](docs/ajouter-un-jeu.md), son essai commun dans `_commun.txt`, et sa place dans une étape de [docs/jeu-entier.md](docs/jeu-entier.md). Les prochains jeux l'auront alors d'office. Dis à l'utilisateur quels jeux l'ont et lesquels ne l'ont pas encore.
- **Propre à un seul jeu** par nature : dis-le dans la pull request et n'ajoute rien aux listes.

## Vérifier un changement

- `dotnet test PokeCoop.sln` : les tests sans jeu. GitHub les relance sur chaque pull request ; ne fusionne pas s'ils sont rouges.
- `powershell -ExecutionPolicy Bypass -File tools\essayer-jeux.ps1` : les essais dans les vrais jeux (environ 3 minutes, `-Jeu` ou `-Essai` pour n'en faire qu'une partie). Lance-le quand un changement touche au jeu en marche, et lis seulement son résumé : ne refais pas ces essais à la main avec des captures.
- Pas de doublon : ce que le script vérifie déjà ne se reteste pas à la main. Pendant le travail, lance seulement `-Jeu` ou `-Essai` ; le script entier une fois, à la fin. Les essais à la main servent à découvrir ce qui n'a pas encore d'essai (adresses, valeurs attendues d'un nouveau jeu) ; dès qu'une fonction marche, écris son essai et passe par le script.
- Une seule mécanique existante dans un autre jeu : suis [docs/ajouter-un-jeu.md](docs/ajouter-un-jeu.md).
- Une fonction ou un jeu en plus : ajoute ses essais dans `tools/PokeCoop.Lab/essais` (un fichier par jeu, format expliqué en tête de `EssaisLab.cs`). Vérifie une première fois à la main que les valeurs attendues sont justes, puis que l'essai échoue quand la fonction est cassée. Le hasard des jeux DS et de Radical Red suit l'horloge : n'attends pas une espèce ou une XP précise.
- Les ROM, les sauvegardes et `sauvegardes-essais` ne vont jamais sur GitHub.

## « Sors une version » (ou « publie », « fais une release », « mets à jour pour tout le monde »)

Cette demande vaut accord pour toute la procédure, fusion dans `master` comprise. Va jusqu'au bout sans redemander chaque étape.

1. **Contenu.** Regarde `git status` et ce qui a changé depuis le dernier tag `v*`. La version contient le travail de cette conversation et ce qui est déjà dans `master`. D'autres chats peuvent travailler dans le même dossier : si des changements non enregistrés ne viennent pas de toi, demande avant de les inclure. Ne les efface pas et ne les mets pas de côté.
2. **Numéro.** Dans `Directory.Build.props`, augmente `<Version>` à partir de la dernière version publiée : `0.2.0` → `0.3.0` s'il y a une nouveauté, `0.2.0` → `0.2.1` s'il n'y a que des corrections. Un numéro donné par l'utilisateur passe avant.
3. **Nouveautés.** Écris `docs/versions/<version>.md` sur le modèle des précédents : une ligne `- ` par nouveauté, en français, pour les joueurs et sans jargon. PokeCoop affiche ce texte et le coupe à 1500 caractères.
4. **Essais dans les jeux.** `tools\essayer-jeux.ps1` doit finir sans « RATÉ ». Sinon, corrige avant de publier. Signale à l'utilisateur les essais « NON FAIT ».
5. **Fusion.** Enregistre le tout sur une branche, ouvre une pull request et fusionne-la dans `master`.
6. **Publication.** Depuis `master` à jour (`HEAD` identique à `origin/master`) et sans fichier non enregistré :
   ```powershell
   powershell -ExecutionPolicy Bypass -File tools\livrer.ps1 -Publier
   ```
   Le script teste, fabrique l'installeur et met en ligne. C'est long : prévois un délai large. Depuis un autre worktree, copie d'abord le dossier `moteurs` du dossier principal, sinon le script télécharge des moteurs plus récents que ceux qui ont été essayés.
7. **Vérification.** `gh release view v<version>` doit montrer une release publiée (ni brouillon ni préversion) avec `releases.win.json`, un `.nupkg`, `PokeCoopApp-win-Setup.exe` et `PokeCoopApp-win-Portable.zip`. Donne ensuite le lien et le résumé des nouveautés.

À ne jamais faire :

- Créer la release à la main ou avec `gh release create` : sans les fichiers de Velopack, PokeCoop ne sait pas l'installer.
- Contourner un refus de `livrer.ps1`. Corrige la cause ; si des tests échouent, rien ne sort.
- Remplacer ou supprimer une version déjà publiée. Un problème se corrige avec un numéro plus élevé.
- Changer `PokeCoopApp` (`--packId`) : les copies déjà installées ne trouveraient plus les mises à jour.
