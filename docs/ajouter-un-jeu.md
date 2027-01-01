# Ajouter un jeu

Pour donner à un nouveau jeu les mécaniques que PokeCoop a déjà ailleurs. Lis cette page, puis seulement les fichiers qu'elle nomme pour ta mécanique.

## Règles de travail

- **Un jeu entier** se lance avec [jeu-entier.md](jeu-entier.md) : les mécaniques s'y enchaînent seules, chacune avec un contexte neuf. Pour une seule mécanique, cette page suffit ; elle se termine quand ses essais communs passent, avec une pull request verte.
- **Pas d'essai à la main pour ce que le banc sait faire.** Une capture sert à comprendre un échec, pas à prouver une réussite.
- **Un banc de plus n'est presque jamais utile.** `lab jeu` marche avec tous les jeux. S'il lui manque un ordre, ajoute-le dans `JeuLab.cs`, sans adresse propre à un jeu.
- **Bloqué après trois pistes sérieuses ?** Écris ce qui a été écarté dans la pull request et demande, au lieu de chercher sans fin.

## Avant de commencer

1. **La sauvegarde**, dans `sauvegardes-essais` (jamais dans git) : le joueur debout dans les hautes herbes, un Centre Pokémon déjà visité, au moins deux Pokémon de niveaux différents. Le premier obéit (attrapé dans cette partie, ou assez de badges), il est plus fort que les sauvages du lieu et il a une attaque qui fait des dégâts en première place. L'utilisateur a rarement le temps de jouer : ne lui demande pas de partie, fabrique-la (voir plus bas).
2. **Ce qui marche déjà.** Le suivi, les types et l'équipe sont souvent déjà là :
   ```powershell
   dotnet build tools\PokeCoop.Lab -c Release -v q --nologo
   tools\PokeCoop.Lab\bin\Release\net8.0\PokeCoop.Lab.exe jeu "<rom>" --cores moteurs --work <dossier temporaire> --sav sauvegardes-essais\<sauvegarde> --script "fiche; boot; info"
   ```
   `fiche` dit ce que PokeCoop sait faire avec ce jeu, et pourquoi il ne sait pas faire le reste. Les ordres sont en tête de `tools/PokeCoop.Lab/JeuLab.cs`.
3. **Le fichier d'essais**, `tools/PokeCoop.Lab/essais/<jeu>.txt` :
   ```
   titre: Noire
   rom: IRBF 256
   moteurs: desmume
   sauvegarde: noire.dsv
   commun: suivi
   ```
   À chaque mécanique terminée, ajoute son mot à `commun:`. Les essais viennent de `_commun.txt`, sans rien écrire de plus.

## Fabriquer une sauvegarde sans jouer

La section `[préparer]` d'un fichier d'essais fabrique la sauvegarde une seule fois, puis le script la garde dans `sauvegardes-essais`. `noire.txt` est le modèle DS, `rouge-feu.txt` et `emeraude.txt` les modèles GBA.

1. Appuyer sur A jusqu'à la fin de l'introduction (`A 6 24 640` pour Noir : même le clavier du nom se valide ainsi).
2. Sauvegarder avec le menu du jeu. Une sauvegarde vide faite hors du jeu est refusée : il en faut une vraie.
3. `partie depart 2 Route 1` y met trois Pokémon qui obéissent, deux badges, et le joueur dans l'herbe du lieu demandé (`Partie.cs`, avec PKHeX).

En génération 5, l'herbe est lue dans les cartes de la ROM : le lieu suffit. En génération 4, `partie` ne change encore que l'équipe ; il reste à y ajouter les badges et la place du joueur, que PKHeX sait écrire. Choisis un lieu sans scène d'histoire : la Route 3 de Noir bloque une partie qui vient de commencer, la Route 1 marche.

## Les mécaniques, dans l'ordre

Un jeu a son fichier dans `src/PokeCoop.Pokemon/Jeux`, une classe `GameSupport` ajoutée à `GameSupports.All`. Ce qui n'y est pas redéfini garde le comportement commun. L'application, la fiche du jeu et le banc la lisent tous : il n'y a rien à brancher ailleurs.

| Ordre | Mécanique | À redéfinir | Mot de `commun:` | Modèle GBA | Modèle DS |
|---|---|---|---|---|---|
| 1 | Suivi : équipe, lieu, combat, amis cachés sous les menus | `Tracker`, `FieldClear` | `suivi amis` | `KantoGba.cs` | `DsTracker.cs` (table `For`) |
| 2 | Pokémon sauvages du lieu | `Wild`, `Icons` | `rencontres` | `KantoWild.cs` | `WildZones.cs` |
| 3 | Efficacité dans le menu d'attaque | `Moves` | `attaques` | `KantoMoveMenu` | `MoveMenu.cs` (`Gen5`) |
| 4 | Repousse permanente | `RepelReason`, `SyncRepel`, `CleanSaveState` | `repousse` | `KantoRepel` | `PermanentRepel.cs` (fiche `Gen5`) |
| 5 | Rassemblement et Unstuck | `Travel` | `voyage` | `KantoTravel.cs`, `tools/kanto-gba/travel.c` | `VoyageGen5.cs`, `tools/voyage-nds` |
| 6 | MultiXP et limite de niveau | `Prepare`, `Experience`, `LevelCaps` | `xp limite` | `KantoExperience.cs`, `tools/kanto-gba/experience.c` | `Gen5Experience.cs`, `tools/experience-nds` |
| 7 | Combats de dresseur à deux | `Duo` | aucun : à écrire dans le fichier du jeu | `tools/duo-gba` (Émeraude) | `DuoGen5.cs`, `DuoRam.cs`, `tools/duo-nds` ; essais dans `noire.txt` |
| 8 | Catégories modernes (physique ou spéciale selon l'attaque) : jeux GBA d'origine seulement, la DS les a déjà | `Prepare`, `Split` | `categories` | `Categories/MoveSplit.cs`, `tools/categories-gba` | – |

Pour les catégories, l'essai commun vérifie seulement que l'option prend. Reprends aussi dans le fichier du jeu les essais de dégâts d'`emeraude.txt` (Poing-Feu, Bombe Beurk, Riposte, Voile Miroir, dégel).

Émeraude et Noir 2 sont antérieurs à ce registre et restent branchés directement. Un jeu de la même famille (Noir avec Noir 2) reprend leur code en le paramétrant par édition, sans le recopier. Un hack au moteur changé suit plutôt `RadicalRed*.cs`. Le combat de dresseur à deux est le plus long ; en génération 5, `tools/duo-nds` sert à plusieurs jeux : un `.ld` d'adresses par jeu, une ligne dans `DuoRam.Editions`, et le banc `duo5` joue les deux parties côte à côte.

## Trouver les adresses

1. **Partir des noms.** Les fonctions utiles sont déjà nommées avec leur adresse dans les `.ld` de `tools/*` et dans les commentaires du code. Cherche les mêmes noms dans le projet qui décompile le nouveau jeu : [pokeemerald](https://github.com/pret/pokeemerald) et [pokefirered](https://github.com/pret/pokefirered) pour la GBA, [pokeplatinum](https://github.com/pret/pokeplatinum) et [pokeheartgold](https://github.com/pret/pokeheartgold) pour la génération 4, [pokebw2](https://github.com/fuddlesworth/pokebw2) pour Noir 2 et Blanc 2.
2. **Sinon, partir des octets.** D'une langue ou d'une version à l'autre, le code d'une fonction change peu, mais ses adresses changent. Cherche le début de la fonction connue dans la nouvelle ROM, en ignorant les appels (`BL`) et les constantes. Sur DS, le banc le fait, pour toute une liste en une seconde :
   ```powershell
   tools\PokeCoop.Lab\bin\Release\net8.0\PokeCoop.Lab.exe cherche "<rom connue>" "<nouvelle rom>" 36:0217DD55 arm9:02016D69
   tools\PokeCoop.Lab\bin\Release\net8.0\PokeCoop.Lab.exe cherche "<rom>" --lire 21:021A9374
   ```
   Le nombre devant l'adresse est l'overlay (Noir 2 : la carte est dans le 36, 35, 12 et 11, le combat dans le 167, le menu d'équipe dans le 165 ; Noir : 21, 20, 10, puis 93 et 91). `--somme` donne la somme de contrôle de plusieurs morceaux de code. Bonne réponse : plus de 80 %, loin devant la deuxième. En dessous, lis les deux codes côte à côte avec `--lire`, ou pars d'une fonction voisine qui l'appelle. Une fonction de quelques instructions seulement ne se cherche pas seule : pars de celle qui l'appelle.
3. **Vérifier chaque adresse** en lisant la mémoire pendant la partie (`peek` du banc) avant d'écrire du code qui s'en sert.

Le compilateur des programmes ARM est GNU Arm Embedded. S'il n'est pas dans le PATH, donne son dossier `bin` à `compiler.ps1` avec `-Gcc` (sous Windows : `C:\Program Files\Arm\GNU Toolchain…\bin`).

## Ce qu'il ne faut pas casser

- Le fichier du joueur n'est jamais modifié. Sur GBA, les programmes vont dans une copie en mémoire ; sur DS, dans la RAM inutilisée.
- Un programme n'est posé que si le code du jeu est exactement celui attendu : somme de contrôle, comme `KantoRom.Fingerprint`. Une version inconnue garde le jeu normal et dit pourquoi.
- En partie partagée, rien ne change dans ce que le jeu exécute (`active` à faux).
- Un état rapide ne garde pas de trace de la Repousse (`CleanSaveState`).
- Une ROM mélangée par le randomizer doit continuer à marcher : reconnais le code, pas les données.

## Pièges déjà rencontrés

- **DS et Radical Red : le hasard suit l'horloge du PC.** N'attends jamais une espèce ou une XP précise. Émeraude, Rouge Feu et Vert Feuille donnent toujours le même résultat.
- **Un essai peut réussir pour rien.** La Repousse semblait marcher dans Noir 2 parce que le personnage sortait des herbes. `hunt` reste maintenant à une case de son départ et compte les pas.
- **Après `load`, le suivi doit repartir de zéro**, sinon il croit encore au combat d'avant. Le banc le fait.
- **XP de la génération 5 :** elle dépend du niveau de chaque Pokémon. La moitié de la part n'est pas la moitié du nombre affiché.
- **Un combat qui n'en finit pas : le Pokémon désobéit.** Un Pokémon reçu d'un autre dresseur, ou fabriqué, n'obéit pas au-dessus du niveau permis par les badges (Pikachu niveau 20 sans badge dans Radical Red).
- **Une fonction GBA à quatre paramètres ou plus se sert de r3**, que le détour ordinaire écrase. Prends la sorte 4 de la table des détours (`GbaProgram.cs`), qui le garde dans r12.
- **Medhyèna est immunisé contre Voile Miroir** (Ténèbres contre Psy) : un essai de dégâts doit choisir le type de l'adversaire.
- **Radical Red :** les Pokémon ne sont pas chiffrés comme dans Rouge Feu, et les numéros d'espèces sont différents.
- **Certains jeux affichent un résumé après « Continuer »** (Rouge Feu, Platine) : on n'est sur la carte qu'une fois ce résumé fermé avec B. `boot` s'en charge.
- **Combats de dresseur :** la question « changer de Pokémon ? » bloque un combat joué au bouton A. Passe le jeu en style « Défini ».
- **Noir et Blanc ne sont pas Noir 2 en plus vieux :** les fiches du jeu y ont le même début, puis des champs en moins. Une adresse juste ne suffit pas ; compare les deux fiches mot à mot en mémoire (`peek`) avant de reprendre un décalage de Noir 2.
- **« Trainer » contre un sauvage, « Lost » sans perdre de PV :** le suivi lit la fiche de combat au mauvais endroit, la partie fabriquée n'y est pour rien.
- **DS : les personnages d'un lieu n'existent qu'après y être entré à pied.** Une partie fabriquée directement sur une route n'a pas de dresseurs. Pose le joueur dans le lieu voisin (`--partie "badges lieu x,y"`), puis entre avec `vers x,y`.
- **Génération 5 : l'herbe qui bouge traverse la Repousse.** C'est le jeu qui le veut, l'objet Repousse fait pareil. Dans Noir, une Nanméouïe isolée pendant l'essai n'est donc pas une panne ; relance-le.
- **Les lieux de Noir ont les mêmes numéros que les 427 premiers de Noir 2,** mais pas toujours le même usage. Les passages (`a/1/2/5` dans Noir, `a/1/2/6` dans Noir 2) disent quels lieux n'ont aucune entrée normale : ce sont ceux à fermer au Rassemblement.
- **Un endroit envoyé avec « go » doit avoir la vraie hauteur.** Avec 0 sur l'eau, le voyage marche mais le suivi ne se croit plus sur la carte.
- **Les fichiers de la ROM peuvent être décalés d'un cran.** Les icônes de Noir commencent au fichier 7 de `a/0/0/7`, celles de Noir 2 au fichier 8. L'essai commun « les icônes des Pokémon du lieu » le voit.
- **Une petite différence de dessin suffit à cacher le menu d'attaque :** Noir écrit « PP » deux pixels plus à gauche que Noir 2.
- **Le `banc:` d'un jeu qui se fabrique sa sauvegarde n'a pas `--sav {sav}`.** Un essai propre à ce jeu doit redonner son `banc:` avec, sinon il échoue sur « PAS ATTEINT : la carte ».
- **Le dernier Centre Pokémon change dès qu'on entre dans un Centre** : Unstuck ne ramène pas forcément là où l'on croit.
- **Une partie fabriquée ailleurs dans Noir 2 ne se croit plus sur la carte** (vu sur la Route 20 et au Ranch, cause non cherchée). `--partie "0 -"` change l'équipe et laisse le joueur où il est.
- **La limite de niveau se vérifie avec un gros gain.** Contre un sauvage faible, personne n'approche de la limite, et un réserviste déjà au-dessus ne reçoit rien de toute façon : l'essai commun passe même si le gain n'est pas coupé. Voir « un gros gain s'arrête au point près » dans `noire.txt`.
- **Une fonction introuvable par ses octets est peut-être compilée en ARM.** Dans Noir, toute la liaison sans fil l'est, alors que Noir 2 l'a en Thumb. Pars des appels du combat (`BLX` au lieu de `BL`), puis pose l'accroche ARM (genres 3 et 4 de `duo.c`).
- **Aborder un dresseur précis sans marcher jusqu'à lui :** l'ordre `go` de `duo5` pose le joueur à côté. Le script d'un dresseur de la carte porte le numéro 3000 + dresseur. Choisis-le faible pour gagner, fort pour perdre : contre un faible, une défaite n'en finit pas.
- **Une casse exprès qui ne compile pas laisse l'essai au vert.** Vérifie que le programme a vraiment changé avant de lancer l'essai.
- **Un jeu au code agrandi prend plus de mémoire.** Dans Noir 2 avec tous les Pokémon (`Noir2Tous.cs`), un combat effaçait le programme posé à la place habituelle et figeait le jeu. Cherche la nouvelle fin de la mémoire du jeu avant de reprendre une place. Son option et sa fabrication (`TousPokemon`) sont propres à Noir 2 : rien à reprendre pour un autre jeu.

## Terminer une mécanique

1. `tools\essayer-jeux.ps1 -Jeu "<jeu>"` : aucun « RATÉ ». Casse ensuite la mécanique exprès une fois, pour voir l'essai échouer.
2. `dotnet test PokeCoop.sln`, avec un test sans ROM pour ce qui peut se tromper sans bruit (tables, sommes de contrôle).
3. `tools\essayer-jeux.ps1` en entier, une fois.
4. Le README (listes des jeux pris en charge) et, pour l'XP, `docs/experience.md`.
5. Un piège nouveau, une adresse difficile à trouver : une ligne ici, pour le jeu suivant.
