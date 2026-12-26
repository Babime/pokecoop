# MultiXP et plafond de niveau

| Jeu et mode | MultiXP | Plafond |
|---|---|---|
| Pokémon Émeraude, édition anglaise USA/Europe, BPEE v0, en solo ou en monde partagé | Off ou 50 à 100 %, par joueur et par jeu | XP de combat et Super Bonbons |
| Émeraude française, ROM mélangées ou modifiées, Noir 2 anglais IREO et autres jeux | Indisponible | Indicatif si le suivi du jeu le permet |
| Partie partagée synchrone | Indisponible | Indisponible |

La révision BPEE v0 est reconnue par la taille, le code, la révision de l'en-tête et le SHA-1 de l'image complète `f3ae088181bf583e55daf962a92bb46f4f1d07b7`. Les points d'accroche et l'espace d'injection sont vérifiés avant de charger une copie temporaire dans mGBA ou gpSP. Le menu indique quand le réglage est indisponible. [Empreinte de référence](https://github.com/pret/pokeemerald/blob/master/README.md)

## Attribution en combat

- À chaque adversaire K.O. qui donne normalement de l'XP, Émeraude détermine les participants et leurs gains. Le pourcentage s'applique à la part d'un participant calculée pour le bénéficiaire avec ses bonus natifs, arrondie à l'entier inférieur et à 1 minimum si le gain de référence est positif. Les œufs, Pokémon K.O. et Pokémon de niveau 100 sont exclus du MultiXP.
- Un réserviste qui tient le Multi Exp reçoit le plus grand de ses deux montants, celui de l'objet ou celui de PokeCoop. Chaque place n'a qu'une attribution. Les bénéficiaires suivent les règles natives du jeu pour les EV. Le réglage reprend la distinction entre combattants et réservistes du guide LinkCable. [Guide LinkCable](https://linkcable.app/news)
- Le gain est borné à l'XP nécessaire pour atteindre le plafond. Un Pokémon à ce niveau ou au-dessus reçoit zéro XP et conserve son niveau. Les montées successives, stats, attaques apprises et évolutions suivent le circuit natif. Le défi utilise les badges locaux en solo et le plus petit nombre de badges connu en salon, selon les règles de présence du défi. Le plafond s'applique aussi quand MultiXP est sur Off.
- Les combats simples et doubles ordinaires sont couverts. Les emplacements du partenaire contrôlé par le jeu gardent leur traitement natif. Les affrontements entre joueurs par câble gardent le comportement natif sans XP. Le combat duo PokeCoop utilise d'autres révisions, notamment BPEF et IREO, qui gardent leur gestion existante de l'XP.

## Super Bonbons, pension et reprise

- Sur la révision couverte, un Super Bonbon peut faire atteindre le plafond. Dès que la cible est au niveau limite ou au-dessus, le jeu refuse l'utilisation et conserve l'objet. La pension, les Pokémon reçus par échange ou par événement et les codes de triche sont hors du contrôle de niveau.
- Les sauvegardes de cartouche restent au format du jeu. Avant la prochaine image, une reprise ou un état rapide retrouve les réglages de la séance. Un gain déjà préparé par le contrôleur est borné s'il est encore en attente. Un niveau acquis avant la sauvegarde est conservé.
- En partie partagée synchrone, l'accroche BPEE reste chargée sans bonus ni plafond pour permettre la reprise d'un état local. Le protocole d'état vérifie que tous les participants utilisent la même variante du programme.

## Implémentation et vérification

Le code ARM/Thumb de PokeCoop est dans `tools/experience-gba`. `sh tools/experience-gba/build.sh` régénère le binaire embarqué avec GNU Arm Embedded. `dotnet test PokeCoop.sln` couvre notamment la détection stricte, la sélection du plafond et les gains déjà transmis à un état rapide. Pour simuler les callbacks du jeu et tester l'attribution unique, le plafond et les Super Bonbons, compile `tests/experience-gba/native.c` avec un compilateur C99 et exécute le programme.

Pour Noir 2 IREO, le menu, la persistance du réglage et le calcul du plafond sont réutilisables via `IGameExperience`. Le chargement NDS, les adresses de l'XP et des objets, la participation et la coordination avec le duo exigent une intégration propre à cette révision. [Symboles BPEE](https://github.com/pret/pokeemerald/tree/symbols)
