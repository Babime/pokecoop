# MultiXP et plafond de niveau

| Jeu et mode | MultiXP | Plafond |
|---|---|---|
| Pokémon Émeraude, édition française (BPEF v0), randomisée ou non, et édition anglaise USA/Europe d'origine (BPEE v0), en solo ou en monde partagé | Off ou 50 à 100 %, par joueur et par jeu | XP de combat et Super Bonbons |
| Pokémon Noir 2, édition anglaise USA/Europe, IREO v0, randomisée ou non, en solo ou en monde partagé | Off ou 50 à 100 %, par joueur et par jeu | XP de combat et Super Bonbons |
| Pokémon Noir, édition française, IRBF v0, randomisée ou non, en solo ou en monde partagé | Off ou 50 à 100 %, par joueur et par jeu | XP de combat et Super Bonbons |
| Pokémon Rouge Feu et Vert Feuille, éditions françaises (BPRF et BPGF v0), randomisés ou non, en solo ou en monde partagé | Off ou 50 à 100 %, par joueur et par jeu | XP de combat et Super Bonbons |
| Pokémon Radical Red, la version connue de PokeCoop (reconnue à son empreinte), en solo ou en monde partagé | Off ou 50 à 100 %, par joueur et par jeu | XP de combat et Super Bonbons |
| Émeraude anglaise mélangée ou modifiée, autres éditions d'Émeraude, jeux reconstruits à partir de son code et autres jeux | Indisponible | Indicatif si le suivi du jeu le permet |
| Partie partagée synchrone | Indisponible | Indisponible |

En monde partagé, l'hôte peut fixer un réglage commun (Off ou 50 à 100 %). Il remplace le réglage personnel de chaque joueur tant qu'il est en place, et ce réglage personnel revient quand l'hôte le retire.

La révision BPEF v0 est reconnue par la taille, le code et la révision de l'en-tête, puis par une routine du jeu à sa place exacte (`EmeraldRom`). Une ROM randomisée garde tout cela ; un hack reconstruit a d'autres adresses et est refusé. Les points d'accroche et l'espace d'injection sont vérifiés avant de charger une copie temporaire dans mGBA ou gpSP. Le menu indique quand le réglage est indisponible.

L'édition anglaise garde le programme de la version 0.5.0 (`EnglishEmeraldExperience`) : elle est reconnue par le SHA-1 de l'image complète `f3ae088181bf583e55daf962a92bb46f4f1d07b7`. Son nouveau programme existe mais n'a pas été essayé sur une vraie cartouche. [Empreinte de référence](https://github.com/pret/pokeemerald/blob/master/README.md)

## Attribution en combat

- À chaque adversaire K.O. qui donne normalement de l'XP, Émeraude détermine les participants et leurs gains. Le pourcentage s'applique à la part d'un participant calculée pour le bénéficiaire avec ses bonus natifs, arrondie à l'entier inférieur et à 1 minimum si le gain de référence est positif. Les œufs, Pokémon K.O. et Pokémon de niveau 100 sont exclus du MultiXP.
- Un réserviste qui tient le Multi Exp reçoit le plus grand de ses deux montants, celui de l'objet ou celui de PokeCoop. Chaque place n'a qu'une attribution. Les bénéficiaires suivent les règles natives du jeu pour les EV. Le réglage reprend la distinction entre combattants et réservistes du guide LinkCable. [Guide LinkCable](https://linkcable.app/news)
- Le gain est borné à l'XP nécessaire pour atteindre le plafond. Un Pokémon à ce niveau ou au-dessus reçoit zéro XP et conserve son niveau. Les montées successives, stats, attaques apprises et évolutions suivent le circuit natif. Le défi utilise les badges locaux en solo et le plus petit nombre de badges connu en salon, selon les règles de présence du défi. Le plafond s'applique aussi quand MultiXP est sur Off.
- Les combats simples et doubles ordinaires sont couverts. Les emplacements du partenaire contrôlé par le jeu gardent leur traitement natif. Les affrontements entre joueurs par câble gardent le comportement natif sans XP. En combat à deux, les trois Pokémon engagés par chaque joueur sont concernés, avec les réglages de ce joueur ; ceux restés hors du combat ne reçoivent rien.

## Super Bonbons, pension et reprise

- Sur la révision couverte, un Super Bonbon peut faire atteindre le plafond. Dès que la cible est au niveau limite ou au-dessus, le jeu refuse l'utilisation et conserve l'objet. La pension, les Pokémon reçus par échange ou par événement et les codes de triche sont hors du contrôle de niveau.
- Les sauvegardes de cartouche restent au format du jeu. Avant la prochaine image, une reprise ou un état rapide retrouve les réglages de la séance. Un gain déjà préparé par le contrôleur est borné s'il est encore en attente. Un niveau acquis avant la sauvegarde est conservé.
- En partie partagée synchrone, le programme est posé dans la copie mais aucune accroche n'est active : chaque joueur exécute exactement le jeu d'origine. Sur l'édition anglaise, l'accroche reste chargée sans bonus ni plafond, et le protocole d'état vérifie que tous les participants utilisent la même variante du programme.

## Implémentation et vérification

Le code ARM/Thumb de PokeCoop est dans `tools/experience-gba`. `tools\experience-gba\compiler.ps1` régénère `bpee.bin` et `bpef.bin` avec GNU Arm Embedded ; `anglais.bin` est celui de la 0.5.0, gardé tel quel ; les adresses de chaque édition sont dans `jeux/*.ld`. `dotnet test PokeCoop.sln` couvre notamment la détection stricte, la sélection du plafond et les gains déjà transmis à un état rapide. Pour simuler les callbacks du jeu et tester l'attribution unique, le plafond et les Super Bonbons, compile `tests/experience-gba/native.c` avec un compilateur C99 et exécute le programme.

[Symboles BPEE](https://github.com/pret/pokeemerald/tree/symbols)

## Noir 2 (IREO v0) et Noir en français (IRBF v0)

Les deux jeux partagent la même source et le même comportement ; seules les adresses changent (`tools/experience-nds/jeux`, `Gen5Experience.Edition`).

- **Reconnaissance.** Le code du jeu et sa révision sont lus en mémoire, puis une somme de contrôle couvre toutes les routines utilisées : programme principal, combat (overlay 167 de Noir 2, 93 de Noir) et menu d'équipe (overlay 165 de Noir 2, 91 de Noir). Le randomiseur de PokeCoop ne change pas ces routines, une partie mélangée est donc prise en charge. Au moindre écart, rien n'est écrit et le menu indique « INDISPONIBLE ».
- **Mise en place.** La cartouche n'est jamais modifiée. Le programme (`tools/experience-nds`, 440 octets) est posé en RAM à `0x023D8000`, juste après la zone du combat à deux. Quatre appels du jeu y sont redirigés à chaque chargement des overlays : la division de l'XP entre participants, le dernier multiplicateur du gain et les deux lectures de niveau du Super Bonbon.
- **MultiXP.** Le pourcentage s'applique à la part de base d'un participant. Le jeu ajoute ensuite ses propres facteurs pour chaque bénéficiaire : écart de niveau, échange, Œuf Chance, Exp'Pouvoir. Le gain affiché peut donc s'écarter d'un point du pourcentage exact. Un porteur de Multi Exp resté en réserve garde le meilleur des deux montants. Œufs, Pokémon K.O. et niveaux 100 sont exclus.
- **Plafond.** Le gain est borné avant que le jeu l'ajoute, MultiXP sur Off compris. À gain nul, le jeu saute le Pokémon : ni message, ni EV. Montées de niveau, attaques et évolutions restent celles du jeu, et aucun niveau acquis n'est retiré.
- **Super Bonbon.** À partir du plafond, le jeu répond comme au niveau 100 (« It won't have any effect. », « Ça n'aura aucun effet. ») et garde l'objet.
- **Niveaux des champions.** La liste de chaque jeu est dans `LevelCaps.cs`. Celle de Noir (14, 20, 23, 27, 31, 35, 39, 43, puis 54) a été comparée aux dresseurs de la ROM d'origine. Une partie dont le mélange change ces niveaux garde cette liste.
- **Noir 2 avec les Pokémon de tous les jeux.** La copie reprend les routines d'XP de Noir 2, avec ses propres sommes de contrôle (`Gen5Experience.Black2All`). Changer la copie dans ces routines oblige à les refaire avec `lab cherche --somme`, sinon le menu indique « INDISPONIBLE ».
- **Combat à deux.** Les trois Pokémon engagés par chaque joueur sont concernés, avec les réglages de ce joueur ; ceux restés hors du combat ne reçoivent rien.
- **Partie partagée synchrone.** Rien n'est posé en mémoire, et un réglage apporté par un état local est neutralisé.

`sh tools/experience-nds/build.sh irbf` régénère le binaire d'un jeu ; sans nom, ceux des deux jeux. `tests/experience-nds/native.c` se compile avec un compilateur C et simule les fonctions du jeu. `lab duo5` propose `xp`, `exp`, `solo` et `saveblock` pour les essais sur une vraie cartouche. [Symboles de Blanc 2](https://github.com/fuddlesworth/pokebw2)
