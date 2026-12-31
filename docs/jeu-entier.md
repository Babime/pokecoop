# Faire un jeu entier

Pour « Fais Pokémon Platine en entier », « ajoute le jeu X », « comme Noir » : le jeu reçoit toutes les mécaniques de PokeCoop, sans que l'utilisateur relance entre deux étapes. Cette demande suffit : elle autorise le nouveau thread et sa file d'attente. Elle n'autorise ni fusion ni version publiée.

Tu reçois la demande : lis « Lancer ». Ton message dit « étape N » : va directement à « Travailler sur une étape ».

## Lancer

N'écris pas de code du jeu dans la conversation où la demande arrive. Tu prépares la file, puis tu rends la main.

1. **Le jeu.** Trouve sa ROM dans le dossier `ROMs` du Bureau, avec son code et sa langue. Si plusieurs ROM conviennent et que le choix change le travail, pose la question. Une ROM absente : dis-le et arrête-toi.
2. **Ce qui manque.** Regarde les listes de jeux du README, `src/PokeCoop.Pokemon/Jeux` et `tools/PokeCoop.Lab/essais`. Retire de la file les étapes déjà faites et celles que l'utilisateur ne veut pas. L'étape 6 reste toujours.
3. **Un seul jeu à la fois**, car les jeux modifient les mêmes fichiers. Cherche avec `t3_thread_list` un thread de jeu encore au travail (titre « Pokémon … ») et avec `gh pr list` une pull request de jeu pas encore fusionnée.
   - Aucun thread au travail : crée un thread avec `t3_thread_launch`, titre « Pokémon Platine : jeu entier », `workspaceStrategy` de type `worktree`, branche `feat/jeu-platine`, base `origin/master` (ou la branche de la pull request de jeu en attente, pour profiter de son travail), `startFromOrigin: true`. Son premier message est l'étape 1.
   - Il y en a un : mets les étapes du nouveau jeu à la suite dans sa file, l'étape 1 comprise. Ajoute à celle-ci : « Crée d'abord la branche `feat/jeu-platine` depuis la branche actuelle. » L'utilisateur peut donc demander un jeu à tout moment.
4. **La file.** Envoie toutes les étapes suivantes tout de suite et dans l'ordre, avec `t3_thread_send`, `mode: "queue"` et `freshContext: true`. Chacune part seule quand la précédente finit, sans repayer l'historique. Contrôle l'ordre avec `t3_queue`.
5. **Le modèle** est celui de la conversation, sauf demande contraire. Jamais GPT-6.3 Astra : il consomme trop.
6. Donne à l'utilisateur le lien du thread et la liste des étapes, puis termine. Ne surveille pas le thread.

Le message d'une étape tient en quelques lignes, tout le reste est ici :

```
Pokémon Platine français (<code de la ROM>), étape 3 sur 6 : Rassemblement et Unstuck.
Lis docs/jeu-entier.md, partie « Travailler sur une étape », et ne fais que cette étape.
Branche : feat/jeu-platine. ROM : <chemin complet>.
Particularités : <demandes de l'utilisateur, ou aucune>.
```

Sans les outils de T3 Code, fais les étapes l'une après l'autre dans la même conversation, avec un commit à chaque fois.

**Reprendre une série arrêtée** (« continue Platine ») : les titres des commits de la branche disent quelles étapes sont faites. Remets les autres en file dans le même thread.

## Les étapes

| Étape | Contenu | Mots de `commun:` |
|---|---|---|
| 1 | Partie de test fabriquée, suivi des combats et de la carte, amis dessinés dans le jeu, Pokémon sauvages du lieu | `suivi amis rencontres` |
| 2 | Efficacité dans le menu d'attaque, Repousse permanente | `attaques repousse` |
| 3 | Rassemblement et Unstuck | `voyage` |
| 4 | MultiXP et limite de niveau ; catégories modernes pour un jeu GBA d'origine | `xp limite categories` |
| 5 | Combats de dresseur à deux | à écrire pour le jeu, sur le modèle de `noire.txt` |
| 6 | Vérification complète et pull request | tous |

Le tableau des mécaniques de [ajouter-un-jeu.md](ajouter-un-jeu.md) fait foi. Une mécanique qui y figure sans être ici va dans l'étape la plus proche ; écris-la alors aussi dans ce tableau.

**Mettre à niveau un jeu déjà fait** (« mets Émeraude à niveau », « mets tous les jeux à niveau ») : même méthode, avec seulement les étapes où il manque une mécanique, puis l'étape 6.

## Travailler sur une étape

Tu n'as pas vu les étapes précédentes. Lis [ajouter-un-jeu.md](ajouter-un-jeu.md), puis les commits de ta branche (`git log origin/master..HEAD`) : leur texte donne les adresses trouvées et ce qui a été écarté. Si les deux pages se contredisent, celle-ci passe avant.

- **Seulement ton étape.** Pars du jeu déjà fait le plus proche et paramètre son code, sans le recopier.
- **Vérifie peu, mais bien** : `tools\essayer-jeux.ps1 -Jeu` sur ton jeu et sur celui dont tu partages le code, les tests .NET des projets touchés, et chaque essai nouveau doit échouer quand on casse sa fonction exprès. L'essai complet de tous les jeux attend l'étape 6.
- **Termine par un commit**, sans pull request. Titre : `Platine 3/6 : Rassemblement et Unstuck`. Son texte est la seule mémoire de l'étape suivante : adresses et décalages trouvés, ce qui est écarté, ce qui n'a pas pu être vérifié, ce qui aidera la suite. Un piège utile à d'autres jeux va dans le guide.
- **Bloqué après trois pistes sérieuses ?** Laisse le jeu normal pour cette mécanique, sans code à moitié actif, note les pistes dans le commit et passe à la suite.
- **Ne pose pas de question et ne demande pas de jouer** : personne n'est là pour répondre. Choisis le plus prudent et écris-le dans le commit.
- **Ne termine pas ton tour en attendant une commande en arrière-plan** : la fin du tour lance l'étape suivante.
- **Seul**, sans sous-agents, trois émulateurs à la fois au plus.
- **Moteurs et sauvegardes de test** sont dans le dossier principal du projet (première ligne de `git worktree list`), pas dans ton worktree. `essayer-jeux.ps1` les y trouve seul ; `lab jeu` a besoin des chemins.
- **Ne touche jamais aux vraies parties** (`%LOCALAPPDATA%\PokeCoop`, dossiers des émulateurs) et ne ferme pas un PokeCoop ouvert.
- Finis par deux ou trois phrases en français simple.

### Étape 5 : combats à deux

La plus longue. Lis « combats à deux » dans le README, puis `src/PokeCoop.Pokemon/Duo` et les bancs `Duo*Lab.cs`. Vérifie que le jeu a les fonctions de combat multiple avant d'écrire du code. Mêmes règles que dans les autres jeux : pas de fuite, vitesse ×1, états rapides bloqués, équipe intacte pour l'autre, et une suite prévue si la liaison coupe. Terminé quand un combat gagné et un combat perdu se jouent en entier dans le banc, avec une suite juste chez les deux joueurs.

### Étape 6 : vérification et pull request

1. Compare la `fiche` du jeu avec celle du jeu modèle, et avec le tableau des mécaniques de `origin/master` : une fonction a pu s'y ajouter pendant la série. Fais-la si elle est simple, sinon signale-la à la fin. Un oubli simple se termine ici ; une mécanique écartée après trois pistes ne se recommence pas.
2. Relis tout le changement une fois : code en double, autre jeu modifié sans raison, version inconnue qui doit rester normale, ROM mélangée.
3. Mets à jour les listes de jeux du README, le guide et, pour l'XP, `docs/experience.md`.
4. `tools\essayer-jeux.ps1` en entier et `dotnet test PokeCoop.sln`, une fois chacun. Après une correction, relance seulement la partie touchée.
5. Une seule pull request pour tout le jeu, vers `master`, ou vers la branche du jeu précédent si elle n'est pas encore fusionnée. Attends que les tests GitHub soient verts. Ne fusionne pas et ne publie rien.
6. Dernier message, en français simple : un tableau des mécaniques (marche, ne marche pas, pas vérifié), le lien de la pull request, et la question « je fusionne ? ».
