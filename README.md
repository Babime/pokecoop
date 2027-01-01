<img src="src/PokeCoop.App/Assets/pokecoop.ico" width="64" height="64" alt="">

# PokeCoop

Jouer à ses jeux Pokémon GBA, Game Boy et Nintendo DS à plusieurs, à distance, dans un programme léger pour Windows et Ubuntu.
**Aucun jeu n'est fourni** : chaque joueur ajoute ses propres ROM.

## Démarrer

1. Télécharge `PokeCoopApp-win-Setup.exe` sur la [page des versions](https://github.com/Babime/pokecoop/releases/latest) et lance-le (Windows 10 ou 11, 64 bits). Windows peut afficher un avertissement, car le programme n'est pas signé : **Informations complémentaires → Exécuter quand même**. Sous Linux, voir [Installer sur Ubuntu](#installer-sur-ubuntu).
2. Choisis le dossier où sont tes ROM (`.gba`, `.gb`, `.gbc`, `.nds` ou `.zip`) : chaque jeu trouvé a sa carte. Tu peux aussi glisser une ROM dans la fenêtre. Un patch (`.ips`, `.bps`, `.ups`, `.xdelta`) ou une sauvegarde (`.sav`, `.dsv`) se glisse pareil.
3. Clique sur un jeu, puis sur **Jouer**. Pour jouer ensemble, choisis **Monde partagé** ou **Partie partagée** sur la même fiche : envoie le code à tes amis, ils le collent dans **Rejoindre un ami**, sur le premier écran.

Tout le monde doit avoir le même fichier de ROM. PokeCoop vérifie l'empreinte et n'envoie jamais la ROM.

## Installer sur Ubuntu

Il faut Ubuntu 24.04 ou plus récent, sur un PC 64 bits (Intel ou AMD). C'est le même programme que sous Windows, lancé avec **Wine**. Les joueurs Linux et Windows peuvent jouer ensemble, avec la même version de PokeCoop.

1. Télécharge le fichier `pokecoop_…_amd64.deb` sur la [page des versions](https://github.com/Babime/pokecoop/releases/latest).
2. Ouvre un terminal dans le dossier du téléchargement (clic droit → **Ouvrir dans un terminal**) et tape :
   ```bash
   sudo apt install ./pokecoop_*_amd64.deb
   ```
   Wine s'installe tout seul s'il manque. Prévois environ 130 Mo pour PokeCoop, 150 à 250 Mo de plus pour Wine et ses dépendances, et 2 Go de place.
3. Ouvre **PokeCoop** depuis le menu des applications. Le premier lancement prend jusqu'à une demi-minute.

- **Trouver tes ROM** : dans la fenêtre qui s'ouvre, clique sur **My Computer**, puis sur **H:**. C'est ton dossier personnel.
- **Mettre à jour** : sous Linux, PokeCoop n'annonce pas les nouvelles versions. Regarde la page des versions de temps en temps, ou si un ami a une « version différente ». Télécharge le nouveau `.deb`, supprime l'ancien fichier, puis refais l'étape 2.
- **Tes parties** sont dans `~/.local/share/PokeCoop`.
- **Désinstaller** : `sudo apt remove pokecoop`. Tes parties restent. Le dossier `~/.local/share/PokeCoop-wine` ne sert plus : tu peux l'effacer.
- **Si PokeCoop ne s'ouvre plus** : ferme-le, efface `~/.local/share/PokeCoop-wine` et relance. Ce dossier se refait tout seul, sans toucher à tes parties.

Essayé sur des Ubuntu 24.04 et 26.04 neufs, dans une machine virtuelle. Pas encore vérifié : les salons par Internet, les manettes, une vraie carte graphique et le son sur de vrais haut-parleurs. Détails dans [docs/linux.md](docs/linux.md).

## Mises à jour

Sous Windows, PokeCoop cherche une nouvelle version à chaque lancement et l'annonce en haut de **Mes jeux**. **Installer et redémarrer** la télécharge, vérifie son empreinte, ferme PokeCoop et le rouvre. Rien ne s'installe sans ton accord, ni pendant une partie. Tes parties et tes réglages ne bougent pas.

- **Chercher tout de suite** : **Réglages → À propos → Mise à jour**.
- **Coupure en plein téléchargement** : ta version reste en place, il suffit de réessayer.
- **Copie venant d'un ancien zip** : elle ne sait pas se mettre à jour. Installe une fois la dernière version, tes parties seront reprises. Si tu avais créé `portable.txt`, tes parties sont dans le dossier `Données` de l'ancienne copie : prends la version portable et déplace-les comme indiqué dans [Où sont mes parties ?](#où-sont-mes-parties-).
- **Version différente de celle de l'hôte** : PokeCoop le dit avant d'entrer dans le salon.

## Mes jeux

PokeCoop s'ouvre sur ta bibliothèque : une carte par jeu, avec son affiche, sa console, sa langue, ta dernière partie, tes badges et ton temps de jeu. **Continuer**, en haut, relance la dernière partie. À côté, tu colles le code d'un ami.

- **Dossier de ROM** : il se choisit au premier lancement, puis dans **Réglages → Bibliothèque**. Il est relu à l'ouverture et dès qu'il change : un jeu ajouté apparaît, un jeu retiré disparaît. PokeCoop lit ce dossier, il n'y change jamais rien.
- **Un jeu retiré** garde ses mondes et ses sauvegardes : ils reviennent avec son fichier. Si le dossier est débranché ou introuvable, la bibliothèque reste affichée et PokeCoop le dit.
- **Même fichier en double** : une seule carte. Les fichiers que PokeCoop ne lit pas (`.3ds`…) sont laissés de côté, avec la raison.
- **Affiches** : PokeCoop les dessine, avec un Pokémon lu dans ta ROM quand il sait la lire. Aucune image officielle n'est fournie.
- **Hacks** : Radical Red et Emerald Imperium portent leur nom. Un autre hack prend celui de son fichier ; **Plus d'options → Renommer** le change.

**La fiche d'un jeu** réunit tout ce qu'on peut faire avec lui : le gros bouton **Jouer** ou **Continuer**, puis nouvelle partie, défi, jeu mélangé, monde partagé, partie partagée et rejoindre un ami. En dessous, tes parties et **Ce que PokeCoop ajoute** : chaque ligne dit si la fonction marche avec ce jeu, et pourquoi quand on clique dessus. À gauche : équipe, sauvegardes, banque, codes de triche et moteur.

**À la manette** : la croix déplace la sélection, A valide, B revient en arrière, L et R changent d'onglet.

## Mondes

Un **monde** est une aventure avec ses règles, son équipe et sa sauvegarde. Tu peux en avoir plusieurs sur le même jeu. Ils sont tous dans l'onglet **Mondes**, et ceux d'un jeu sur sa fiche.

- **Nouveau monde** : quatre étapes (jeu et nom, genre de partie, réglages, récapitulatif). Depuis la fiche d'un jeu, celles qui sont déjà choisies sont sautées. **Comme la dernière fois** ou un preset mène droit au récapitulatif.
- **Fiche d'un monde** : jouer, l'ouvrir à des amis, voir ses règles, le garder comme preset, refaire le même avec une nouvelle graine, gérer ses sauvegardes, le renommer.
- **Supprimer** : le monde part avec sa sauvegarde, après confirmation. **Mondes supprimés** le remet en place. Rien n'est effacé tout seul : les fichiers restent dans `Mondes supprimés`, dans le dossier du jeu.
- **Jeu mélangé** : il appartient à son monde et n'apparaît pas dans **Mes jeux**. Sa ROM est effacée quand elle ne sert plus, puis refabriquée à l'identique (même graine) quand tu rejoues. Il faut donc garder le jeu d'origine. Les sauvegardes ne sont jamais effacées avec elle. **Réglages → Bibliothèque** permet de libérer la place tout de suite.
- Tes parties d'avant apparaissent comme des mondes, sans rien changer à leurs fichiers. Un ancien salon joué sur la partie habituelle partage sa sauvegarde : supprimer la partie retire aussi ce monde, et PokeCoop le dit avant.

## Noir 2 avec les Pokémon de tous les jeux

À la création d'une partie sur **Pokémon Noir 2 en anglais** (IREO v0), l'option **Pokémon de tous les jeux + type Fée** ajoute les 1025 espèces, leurs formes régionales, le type Fée et les attaques et talents récents. Elle est coupée au départ : sans elle, Noir 2 ne change pas.

- **Il te faut seulement ta ROM de Noir 2**, celle d'origine, sans modification. PokeCoop ne la fournit pas. Il la lit, fabrique une copie dans ses propres données et ne la modifie pas.
- **D'où viennent les nouveaux Pokémon** : du hack **Pokémon Boundless Black 2**, avec l'accord de son auteur, magickappy. PokeCoop livre ce que ce hack ajoute ou change pour les Pokémon (images, cris, textes, code), dans le fichier `noir2-tous.paquet` (36 Mo). Ta ROM de Boundless n'est pas nécessaire.
- **Où les croiser** : Pokémon sauvages, starters et dresseurs. La même graine redonne la même répartition. L'option se combine avec le randomizer et se garde dans un preset.
- **Partie neuve obligatoire** : une sauvegarde de Noir 2 ordinaire n'y marche pas, et le choix est définitif pour ce monde. Ces parties tournent toujours avec DeSmuME.
- **En salon** : l'hôte choisit pour tout le monde. Chaque joueur a besoin de sa ROM de Noir 2 et fabrique sa copie.
- **Banque fermée** dans ces parties : ni dépôt, ni retrait, ni envoi, ni réception. Elle reste normale dans tes autres parties.
- Suivi, efficacité des attaques, Repousse, Rassemblement, Unstuck, MultiXP, limite de niveau et combats de dresseur à deux marchent comme dans Noir 2.
- **Attaques** : 22 attaques récentes manquent et 68 ont un effet simplifié (par exemple Prise de Bec frappe sans doubler sa puissance). Les attaques qui ne s'apprennent que par CT dans les jeux récents ne sont apprises par personne.
- **Talents** : tous sont là sauf Commandant, sans effet. Une partie seulement a été essayée en combat.
- **Autres différences avec Noir 2** : les règles de combat viennent de Boundless (coups critiques, paralysie et confusion des jeux récents, anciens Pokémon mis à jour). Les évolutions qui demandent un objet absent de Noir 2 utilisent une pierre du jeu. L'habitat du Pokédex et le tournoi PWT gardent les Pokémon d'origine. Ni Méga-Évolution, ni Gigamax, ni Téracristal.

## Presets

Un **preset** garde toute la configuration d'une partie : défi, mélange complet, graine (imposée ou nouvelle à chaque fois), vitesse du salon. **Mondes → Mes presets** permet de les créer, modifier, dupliquer, importer et exporter. Ils servent aussi dans le randomizer et à l'ouverture d'un salon.

- **Fichier `.pokepreset`** : du texte, sans ROM, sauvegarde, chemin ni nom de joueur. Le nom et la description que tu écris partent avec.
- **Import** : un `.pokepreset`, ou un `.rnqs` d'Universal Pokémon Randomizer FVX. Un fichier abîmé, incomplet ou d'une version plus récente est refusé avec une explication, et rien n'est ajouté.
- Les codes de triche n'y sont pas : ils dépendent d'une ROM précise.

## Deux façons de jouer ensemble

| | Monde partagé | Partie partagée |
|---|---|---|
| Principe | Chacun sa partie et sa sauvegarde ; on se voit sur la carte | Une seule partie, plusieurs manettes |
| Jeux | Se voir demande un jeu reconnu. Câble link : GBA et Game Boy. En DS, on s'échange des Pokémon par la banque | N'importe quelle ROM |
| Défis | Nuzlocke, Soul Link, vies, limite de niveau ; tableau partagé | – |
| Joueurs | 8 (câble : 4 en GBA, 2 en Game Boy) | 8 |

## Mondes à plusieurs et défis

Un salon en monde partagé avec un défi, ou une partie à part, devient un **monde** : il est gardé d'une séance à l'autre chez chaque joueur.

- **Reprendre** : **Mondes → Jouer avec des amis**, ou **À plusieurs → Monde**. N'importe quel participant peut rouvrir le salon ; le tableau et les règles sont gardés. **Jouer** avance le même monde sans les autres : les pertes sont transmises à la prochaine rencontre.
- **Sauvegarde** : ta partie habituelle (une copie de secours est faite à la première entrée), ou une partie neuve réservée à ce monde.
- **Modèles** : Nuzlocke simple, Nuzlocke, Nuzlocke difficile, Hardlocke, Soul Link, Duallocke, Randomlocke, Légendlocke, Monolocke. Chaque règle reste modifiable.
- **Vies** : chaque Pokémon perdu en coûte une, par joueur ou pour toute l'équipe. En Soul Link, une perte ne compte qu'une fois, chez celui dont le Pokémon est tombé ; ses Pokémon liés tombent aussi, sans coûter de vie aux autres. À zéro, le joueur est éliminé ; le défi finit quand tout le monde l'est. Sans vies, un joueur est éliminé quand tous ses Pokémon sont tombés, et un Pokémon reçu d'un ami le ramène.
- **Tableau des liens** : une ligne par zone, avec l'icône et le vrai nom de chaque Pokémon. L'hôte est à gauche, puis chacun dans l'ordre de sa première arrivée ; cet ordre ne change plus. Clique sur un nom pour ouvrir sa page Poképédia, sur une icône pour corriger la ligne. Un lien brisé nomme le joueur par qui c'est arrivé. **Cacher les liens non actifs** retire les liens tombés, ratés ou bloqués.
- **Rencontre ratée** : seul le joueur qui rate est noté « Raté ». Les autres peuvent encore faire leur rencontre dans cette zone, mais le Pokémon obtenu ne peut pas être joué.
- **Voir les Pokémon** : une fois ta rencontre faite ou ratée, ce lien à côté de la zone montre tous ses Pokémon sauvages. Sur Noir, Blanc, Noir 2, Blanc 2, Émeraude, Rouge Feu et Vert Feuille en français, et Radical Red, la liste est lue dans ta ROM, mélangée ou non, avec niveaux et chances. Sur les autres jeux, elle vient du journal du mélange ou de la version d'origine, sans les chances.
- **Limite de niveau** : le niveau de l'as du prochain champion, ou ta propre liste. En salon, elle suit le joueur qui a le moins de badges.

## Décider ensemble

- **Accéléré** : au vote (réglage de départ), décidé par n'importe qui, chacun la sienne, ou coupé. Au vote, un seul « non », un silence de 20 secondes ou un départ garde la vitesse ; revenir à ×1 ne demande l'avis de personne. L'hôte peut changer la règle en jeu. Avec une vitesse commune, le câble link se joue toujours à ×1.
- **Même vitesse pour tous** : avec une vitesse commune, le salon peut se caler sur le PC le plus lent, pour que personne ne prenne d'avance. Coupé au départ : chacun va alors aussi vite que son PC le permet.
- **Vitesse réelle** : en accéléré, le bas de l'écran montre la vitesse visée et, si ton PC ne suit pas, celle qu'il tient vraiment (« ×3 · réel ×2,4 »). L'onglet **Joueurs** montre celle de chacun.
- **Petit PC, jeux DS** : si l'accéléré ne tient pas, PokeCoop dessine moins d'images pour garder la vitesse. L'image est un peu moins fluide, puis redevient normale quand le PC suit. Rien ne change en vitesse normale, en partie partagée, ni quand un autre joueur est à l'écran.
- **Rassemblement** (F4) : propose de se retrouver là où tu es. Quand tout le monde est prêt, les autres arrivent sur ta case, où qu'elle soit : ville, route, grotte, intérieur, sur l'eau.

### Rassemblement et Unstuck

Ces déplacements existent sur **Pokémon Noir 2 en anglais** (IREO v0), **Pokémon Noir, Émeraude, Rouge Feu et Vert Feuille en français** (IRBF, BPEF, BPRF et BPGF v0), randomisés ou non, et **Pokémon Radical Red** (la version connue de PokeCoop), seul ou en monde partagé. Ailleurs, le Rassemblement reste un simple vote et le menu explique pourquoi Unstuck est indisponible.

- **Départ** : ta position est prise au moment du départ, quand tu ne bouges plus. Chacun part dès qu'il est libre : un combat, un dialogue ou un menu en cours se termine d'abord. Après cinq minutes d'attente, le départ est abandonné et PokeCoop le dit.
- **Accord** : seuls les joueurs qui ont répondu « prêt » sont déplacés.
- **Histoire** : arriver dans un lieu jamais visité est possible. Un joueur en retard peut donc sauter une partie de l'histoire, ou déclencher une scène plus tôt que prévu.
- **Unstuck** (**Échap → Unstuck**) : ramène au dernier Centre Pokémon utilisé, comme après un K.O., mais sans soin et sans argent perdu (sur Émeraude, on arrive devant la porte). PokeCoop demande confirmation. Refusé en combat, et tant qu'un dialogue, un menu ou une scène est ouvert.
- **Tunnel et Corde Sortie** ramènent ensuite à la ville du dernier Centre Pokémon.
- **Lieux exclus** : ceux qui n'existent que le temps d'une activité (Métro de Combat, Entralink, Salle Union, Ruines Abyssales, Pokéwood, Trouées Cachées, étages de la Tour Noire et de l'Arbre Blanc ; dans Noir, aussi le Palais de N et le Panthéon ; sur Émeraude, bases secrètes, Zone de Combat, Parc Safari, plongée, bateau, salles de câble…). On n'y arrive pas et on n'en part pas de cette façon.
- La ROM n'est jamais modifiée. Une copie de secours de la dernière sauvegarde faite dans le jeu précède chaque déplacement.

## Partenaires

En Monde partagé, l'icône aux épées sur la ligne d'un joueur propose de faire équipe ; il répond par oui ou non. Tant que le duo tient, un combat de dresseur lancé par l'un se joue à deux, chacun dans son jeu avec ses trois premiers Pokémon valides. La victoire compte dans les deux parties.

- **Jeux pris en charge** : Pokémon Émeraude et Pokémon Noir en français, Pokémon Noir 2 en anglais, randomisés ou non. Les deux joueurs ont le même jeu. Ailleurs, l'icône n'apparaît pas.
- **Menu → Partenaire** : distance (écran, zone, partout), dresseurs, champions, rejoindre (auto ou demander). Les réglages sont communs aux deux.
- **Restent en solo** : partenaire trop loin ou occupé, adversaire avec un seul Pokémon, combat avec un allié du jeu, installations de combat, Pokémon sauvages.
- **Champions** : l'histoire avance chez le partenaire s'il est dans la même arène et ne l'a pas déjà battu. Pour le Maître de la Ligue, le partenaire aide seulement.
- Pendant le combat : pas de fuite, vitesse ×1, états rapides bloqués. Le sac marche ; sur Émeraude, chacun soigne ses propres Pokémon. Si la liaison coupe, le meneur finit avec l'ordinateur (Émeraude) ou recommence seul (Noir et Noir 2), et l'autre retrouve sa carte, équipe intacte.
- La ROM n'est jamais modifiée : PokeCoop ajoute son programme à une copie temporaire (Émeraude) ou en mémoire (Noir et Noir 2). Une copie de secours de la sauvegarde est faite avant le premier combat à deux de la séance.

## MultiXP et limite de niveau

Dans le menu de jeu (**Échap**), **MultiXP** propose **Off** ou une part de 50 à 100 %. Le réglage est personnel et enregistré pour ce jeu. En monde partagé, l'hôte peut aussi le fixer pour tout le salon, à la création (**À plusieurs → MultiXP**) ou en cours de partie. Les Pokémon ayant participé au K.O. gardent leur gain normal. Les équipiers valides en réserve reçoivent la part choisie, avec un seul gain par adversaire K.O.

Sur **Pokémon Émeraude, Rouge Feu et Vert Feuille en français (BPEF, BPRF et BPGF v0)**, **Pokémon Noir en français (IRBF v0)** et **Pokémon Noir 2 (USA/Europe, IREO v0)**, randomisés ou non, sur **Pokémon Émeraude d'origine en anglais (BPEE v0)** et sur **Pokémon Radical Red** (la version connue de PokeCoop), la limite de niveau du défi borne l'XP native et le MultiXP en solo et en monde partagé. Le plus petit nombre de badges détermine le plafond en salon. Les Super Bonbons sont refusés à partir du plafond et restent dans le sac. Le réglage et le détail des restrictions figurent dans [la documentation d'expérience](docs/experience.md).

## Catégories modernes

Sur **Pokémon Émeraude en français (BPEF v0)**, randomisé ou non, chaque attaque peut être physique ou spéciale comme depuis Diamant et Perle, au lieu de suivre son type. 54 attaques changent de camp : Morsure, Cascade et Poing-Feu deviennent physiques, Ball'Ombre et Bombe Beurk spéciales. Coupé au départ, le réglage se trouve sur la fiche du jeu (**Ce que PokeCoop ajoute → Catégories modernes**) et dans le menu de jeu (**Échap**).

- Riposte, Voile Miroir, Protection, Mur Lumière, la brûlure, les objets et l'ordinateur suivent la nouvelle catégorie. Les puissances, les statistiques et les talents restent ceux d'Émeraude.
- En combat, **PHY** ou **SPÉ** s'écrit à côté de l'efficacité de chaque attaque.
- En monde partagé, l'hôte choisit pour tout le salon, à la création ou en cours de partie. En partie partagée, le jeu garde sa règle d'origine.
- Radical Red et les jeux DS fonctionnent déjà ainsi. Rouge Feu et Vert Feuille n'ont pas encore ce réglage.

## Banque et échanges

**Banque** déplace tes Pokémon entre tes parties et une réserve commune. Rien n'est écrit avant « Enregistrer », et **Historique** permet de revenir en arrière.
Pour donner un Pokémon à un ami, même loin et sur DS : prends-le dans la banque, clique sur **Envoyer** et colle-lui le code. Il clique sur **Recevoir**. Le Pokémon quitte ta banque ; recevoir ton propre code annule l'envoi.
La banque est fermée pour les parties de Noir 2 avec les Pokémon de tous les jeux.

## Accès au salon

- **Internet** : accès chiffré temporaire par Cloudflare (`cloudflared`, téléchargé une fois avec ton accord). Rien à régler sur la box. Le salon se ferme avec l'hôte. L'ouverture prend de 15 secondes à une minute et demie, le temps que Cloudflare active l'adresse. Après beaucoup de salons ouverts d'affilée, Cloudflare refuse pendant quelques minutes.
- **Même réseau** : maison ou VPN. Windows demandera d'autoriser PokeCoop dans le pare-feu.
- **Mon relais** : une adresse fixe, sur Cloudflare Workers (gratuit, plafonné à 100 000 requêtes par jour) ou sur ton serveur avec `PokeCoop.Relay`. Le salon s'ouvre sans attendre. Seul mode qui propose des salons publics. Voir [docs/relais.md](docs/relais.md).

## Touches

| Touche | Action | Touche | Action |
|---|---|---|---|
| Échap | Menu | F5 / F8 | Enregistrer / recharger l'état rapide |
| `,` et `.` | Vitesse ×0,5 à ×5 | F11 | Plein écran |
| Espace | Accéléré tant qu'on appuie (vitesse dans **Réglages → Jeu**). En vitesse commune, demande la vitesse maximale du salon | F12 | Capture d'écran |
| F9 | Accélérer de façon persistante, ou demander la vitesse maximale du salon | F10 | Revenir à ×1 et annuler une éventuelle demande de vitesse |
| F2 | Choisir le bouton du jeu à maintenir | F3 | Relâcher le bouton maintenu |
| 1 à 0 | Émotes | Tab | Panneau des joueurs |
| T | Discuter | M | Couper le son |
| F4 | Rassemblement : faire venir les autres ici | F6 / F7 | Répondre oui / non au salon |

À la manette, clique sur un stick pour le menu, maintiens R2 pour accélérer ou appuie sur L2 pour le panneau. En vitesse commune, R2 demande la vitesse maximale du salon. Quand le salon pose une question, R2 répond oui et L2 non. Le menu **Accéléré** donne accès aux mêmes actions que F9 et F10. Dans les menus, A valide et B revient.

Le menu **Commande maintenue** permet de choisir ou de relâcher un bouton émulé. Le maintien se suspend dans les menus et pendant la saisie du chat. Il prend fin si la fenêtre perd le premier plan, si la manette ou le salon se déconnecte, ou si tu quittes la partie.
Les touches du jeu et de la manette se changent dans **Réglages → Commandes**.
Clique sur une commande, puis appuie sur la touche ou le bouton voulu.

**Auto-clic** : au même endroit, choisis une touche ou un bouton pour **A en rafale** ou **B en rafale**. Tant que tu le tiens, PokeCoop appuie environ sept fois par seconde (plus vite en accéléré). En jeu, cette touche ne sert plus qu'à cela. L2 et R2 perdent leur raccourci si tu leur donnes un rôle.

**Efficacité des attaques** : en combat, PokeCoop affiche l'effet de chaque attaque sur l'adversaire (×2, ×0,5, ×0…). Dans Noir 2 en anglais, dans Noir, Émeraude, Rouge Feu et Vert Feuille en français et dans Radical Red, il est écrit dans le menu des attaques du jeu ; ailleurs, dans un panneau à côté. Le calcul suit la table des types ; il ignore les talents, les objets et la météo. Rien ne s'affiche si la ROM change le type d'une espèce ou d'une attaque, ou une règle de la table. Se coupe dans **Réglages → Jeu**.

**Fiche de l'adversaire** : types, faiblesses et résistances, stats de base, évolutions. Chaque information s'active à part dans **Réglages → Jeu**. PokeCoop ne montre que ce qui est public pour l'espèce, jamais l'objet, le talent, les attaques ou les stats exactes de ce Pokémon. Une information changée par le mélange est cachée.

**Noms en français ou en anglais** : **Réglages → Jeu** choisit la langue des Pokémon, des types et des lieux. Le reste de PokeCoop reste en français.

## Où sont mes parties ?

Dans `%LOCALAPPDATA%\PokeCoop` sous Windows, et dans `~/.local/share/PokeCoop` sous Ubuntu. Les sauvegardes sont des `.sav` standard, avec 12 copies de secours par monde. Les presets sont dans `Presets`.
Désinstaller PokeCoop ne les efface pas.

Pour une version portable, télécharge `PokeCoopApp-win-Portable.zip`, extrais-le et crée un fichier vide `portable.txt` à côté de `Update.exe`. Tout est alors gardé dans le dossier `Données`, au même endroit.

## Limites connues

- **Musique à vitesse normale** (**Réglages → Son**, activé au départ) : marche sur DS avec DeSmuME et sur les jeux GBA qui utilisent le lecteur de musique habituel de Pokémon. Avec melonDS, sur Game Boy et en partie partagée, le son suit la vitesse du jeu. Sur DS, un passage qui attend la fin d'un jingle est moins accéléré. Sur GBA, le son est un peu moins net et les bruitages restent rapides.
- L'efficacité des attaques n'existe pas sur Game Boy et Game Boy Color.
- Hors de la couverture décrite ci-dessus, la limite de niveau reste indicative. Les règles sur les objets en combat et les duels donnent des indications. Pour afficher une limite sur un hack, écris la liste des niveaux.
- Tous les joueurs, et le relais dédié s'il y en a un, doivent avoir la même version de PokeCoop : une ancienne version ignore les mondes à plusieurs, la vitesse commune, le MultiXP et les catégories modernes choisis par l'hôte et les déplacements du Rassemblement, et compte autrement les pertes et les ratés.
- Unstuck ne peut pas interrompre une scène bloquée : si le jeu ne rend plus la main, recharge un état ou ta dernière sauvegarde.
- Émeraude en anglais : seulement MultiXP et limite de niveau, et sur la version d'origine. Les programmes anglais du reste sont écrits mais n'ont pas été essayés sur une vraie cartouche : ils ne sont pas proposés (`EmeraldRom.Offered`).
- Combats à deux : Pokémon Émeraude et Pokémon Noir en français, Pokémon Noir 2 en anglais seulement. Chaque jeu demande un travail propre. Les Pokémon sauvages et les raids à deux n'existent pas.
- Les hacks qui déplacent beaucoup de données peuvent n'être reconnus qu'en partie. Le jeu et la partie partagée marchent quand même.
- Le randomizer (Universal Pokémon Randomizer FVX) lit surtout les ROM d'origine ; beaucoup de hacks, dont Radical Red, sont refusés.
- Radical Red : les échanges par câble marchent. Un combat entre joueurs se joue jusqu'au dernier K.O., mais se bloque ensuite : il faut redémarrer le jeu (la sauvegarde d'avant le combat reste bonne). Son « Minimal Grinding Mode » cache les hôtesses du club, donc empêche échanges et combats.
- Câble GBA : une coupure réseau de 3 secondes fait échouer l'échange en cours. Avec un ping de 250 ms, l'échange passe mais les joueurs peuvent rester bloqués dans la salle.
- Sans fil DS (combats et salle Union) : expérimental. Il faut choisir le moteur melonDS DS dans la fiche du jeu. Les deux consoles se trouvent, mais la liaison est très lente (5 à 15 images/s mesurées sur un même PC) et ne convient pas à distance.
- Hors de Noir 2 en anglais, de Noir, Émeraude, Rouge Feu et Vert Feuille en français, de Radical Red et d'Émeraude d'origine en anglais, les personnages des amis sont dessinés par-dessus le jeu, donc aussi par-dessus les bulles de texte.

## Pour les développeurs

Pour donner les fonctions de PokeCoop à un nouveau jeu : [docs/ajouter-un-jeu.md](docs/ajouter-un-jeu.md).

.NET 8 SDK. `dotnet test` lance les tests ; `tools\publier.ps1` fabrique `dist\PokeCoop`. GitHub relance les tests à chaque pull request et à chaque changement de `master` (`.github/workflows/tests.yml`).

`tools\essayer-jeux.ps1` essaie PokeCoop dans les vrais jeux, sur ton PC : il lance chaque jeu, rejoue des parties de test et vérifie seul le suivi, les déplacements, la Repousse, le MultiXP, la limite de niveau, un salon à deux et, sur Noir et Noir 2, les combats de dresseur à deux. Il répond « OK » ou montre ce qui a raté. Il lui faut tes ROM (dossier `ROMs` du Bureau, `-Roms` ou `POKECOOP_TEST_ROMS`), les moteurs dans `moteurs` et, pour Noir 2, Platine et Radical Red, une sauvegarde dans `sauvegardes-essais`. Ce dossier reste sur ton PC. `-Jeu "Noir 2"` n'essaie qu'un jeu. Les essais sont décrits dans `tools/PokeCoop.Lab/essais`, un fichier par jeu.

Pour sortir une version : change `<Version>` dans `Directory.Build.props`, écris les nouveautés dans `docs/versions/<version>.md`, puis lance `tools\livrer.ps1`. Il teste et fabrique l'installeur dans `dist\Livraison`. Avec `-Publier`, depuis `master`, il le met en ligne : tous les joueurs reçoivent la proposition. La variable `POKECOOP_MAJ` fait chercher les mises à jour dans un dossier ou à une adresse d'essai.

`noir2-tous.paquet` ne se refait que si sa liste de fichiers change : `PokeCoop.Lab paquet <ROM Noir 2> <ROM Boundless Black 2> src\PokeCoop.Pokemon\TousPokemon\noir2-tous.paquet`.

| Dossier | Rôle |
|---|---|
| `src/PokeCoop.Core` | Moteurs libretro, relais, salon, partie partagée, câble |
| `src/PokeCoop.Pokemon` | Lecture de la partie en cours, Nuzlocke et Soul Link |
| `src/PokeCoop.Randomizer` | Réglages et lancement du randomizer, patchs |
| `src/PokeCoop.Bank` | Banque Pokémon (PKHeX.Core) |
| `src/PokeCoop.App` | Interface WPF |
| `src/PokeCoop.Relay` | Relais dédié |
| `tools/duo-gba` | Programme GBA du combat à deux (`compiler.ps1`, avec arm-none-eabi-gcc) |
| `tools/experience-gba` | Programme GBA du MultiXP et de la limite de niveau (`compiler.ps1`) |
| `tools/terrain-gba` | Programme GBA des déplacements et de la Repousse (`compiler.ps1`) |
| `tools/categories-gba` | Programme GBA des catégories modernes (`compiler.ps1`) |
| `tools/voyage-nds` | Programme DS des déplacements : Rassemblement et Unstuck (`compiler.ps1`) |
| `tools/experience-nds` | Programme DS du MultiXP et de la limite de niveau (`build.sh`) |
| `tools/duo-nds` | Programme DS du combat à deux (`compiler.ps1`) |
| `tools/PokeCoop.Lab`, `tools/PokeCoop.UiLab` | Bancs d'essai sans écran, et de l'interface |

Licence GPL-3.0. Voir [LICENSE](LICENSE) et [docs/LICENCES-TIERCES.txt](docs/LICENCES-TIERCES.txt).
Projet de fans, sans lien avec Nintendo, The Pokémon Company, LinkCable.

Created in [T3 Code](https://t3.codes).
