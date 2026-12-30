# PokeCoop sur Ubuntu

PokeCoop pour Linux est un paquet `.deb` qui contient **le programme Windows tel quel** et le lance avec Wine, celui des dépôts d'Ubuntu. Tout est dans `tools/PokeCoop.Linux`. Rien n'a changé dans `src/` ni dans les scripts de publication Windows.

| | Wine (retenu) | Portage natif (Avalonia) |
|---|---|---|
| Interface | Celle de Windows, inchangée | Environ 2 800 lignes WPF à réécrire |
| Nouveautés suivantes | Présentes d'office | À développer deux fois |
| Effet sur Windows | Aucun : mêmes fichiers, seulement emballés | Des fichiers partagés de `PokeCoop.Core` et `PokeCoop.Randomizer` à modifier |
| Prix à payer | Wine à installer, plus de mémoire et de processeur | Plusieurs parties système à refaire : son, manettes, fenêtres, heure, musique |

## Fabriquer et publier le paquet

Depuis Windows, sans Linux ni compilateur. `livrer.ps1` laisse dans `dist\PokeCoop` le programme qu'il vient de publier ; le paquet reprend ces fichiers-là.

```powershell
powershell -ExecutionPolicy Bypass -File tools\livrer.ps1 -Publier   # la version Windows, comme d'habitude
dotnet run -c Release --project tools\PokeCoop.Linux                 # dist\Linux\pokecoop_<version>_amd64.deb
gh release upload v<version> dist\Linux\pokecoop_<version>_amd64.deb
```

L'outil refuse de continuer si `dist\PokeCoop` n'a pas la version de `Directory.Build.props`, si un moteur n'a pas l'empreinte prévue, ou si un fichier personnel s'y trouve.

## Règles à ne pas casser

- **Toujours après Windows, sur la même release.** Une copie Windows cherche ses mises à jour dans le fichier `releases.win.json` des 10 dernières releases. Un `.deb` posé à côté n'est jamais lu, mais une release sans fichiers Windows prendrait une place pour rien.
- **Même numéro que Windows.** Le jeu en salon compare les numéros : un numéro propre à Linux afficherait « Version différente ».
- **Pas d'`Update.exe` dans le `.deb`.** PokeCoop sait alors qu'il ne peut pas se remplacer seul. Il n'annonce donc pas les nouvelles versions ; **Réglages → Mise à jour** propose la page de téléchargement, avec un texte écrit pour Windows. L'annoncer sous Linux demanderait de modifier `src/`.
- `tools/PokeCoop.Linux` reste hors de `PokeCoop.sln` : la compilation et les tests Windows ne le voient pas.

## Ce que contient le paquet

| Où | Quoi |
|---|---|
| `/opt/pokecoop` | Le programme Windows, et le randomizer avec son Java pour Linux |
| `/usr/bin/pokecoop` | Le lanceur (`paquet/pokecoop`) |
| `~/.local/share/PokeCoop` | Les parties. Jamais touché par l'installation ni la désinstallation |
| `~/.local/share/PokeCoop-wine` | Le Windows simulé, réservé à PokeCoop. Se refait tout seul si on l'efface |

Le lanceur règle aussi trois points :

- **Tunnel Internet** en mode `http2`, car le mode rapide (QUIC) échoue sous Wine.
- **Police** : les flèches et étoiles de Segoe UI Symbol viennent de DejaVu Sans, sinon ce sont des carrés.
- **Lecteur H:** : le dossier personnel, dans les fenêtres « ouvrir ».

## Le randomizer

Chaque joueur fabrique son mélange chez lui : deux ROM différentes dans un salon faussent la partie.

- **Le problème** : l'outil range les types selon l'identité des objets Java. Cette suite de nombres ne commence pas au même endroit selon le système et la façon de lancer Java.
- **La solution** : sous Wine, PokeCoop trouve un petit `java.exe` à nous (`randomizer/java.c`). Il lance le Java **Linux**, et `Boot.java` avance la suite de 16 crans avant l'outil.
- **16 ne vaut que pour** UPR-FVX 1.6.3, son Java 25.0.2 et les arguments de `RandomizerService`. L'outil refuse de fabriquer le paquet si la version d'UPR-FVX change.
- **Remesurer** : sur un vrai Windows, noter l'empreinte des ROM de 8 graines avec « starters en triangle de types ». Sous Linux, essayer `crans` de 0 à 40 dans `randomizer/lancer` et garder celui qui donne les mêmes 8. Une seule graine peut tomber juste par hasard. Donner à Java le **chemin complet** du jar, comme PokeCoop : un chemin relatif change le résultat, même sous Windows.
- Après un changement de `java.c` ou `Boot.java` : relancer `randomizer/compiler.sh` sous Linux (mingw-w64 et JDK 21).

## Essais du 30 décembre 2026

Vrai paquet, fabriqué sur la 0.4.0, installé sur des Ubuntu 24.04 et 26.04 neufs (WSL, écran virtuel, sans carte graphique).

| Essai | Résultat |
|---|---|
| Installation avec Wine, lancement par la commande | Marche. Premier lancement : 15 à 28 s |
| Désinstallation puis réinstallation | Parties intactes, à l'octet près |
| Lancement avec `sudo`, ou sans Wine | Refus avec un message clair |
| DS (Platine) : import, jeu, sauvegarde, fermeture, reprise par état et à froid | Marche (24.04) |
| GBA (Émeraude) : jeu, accéléré, sauvegarde, reprise à froid | Marche (26.04) |
| Son GBA et DS | Mesuré : présent, sans coupure sur 5 s |
| Randomizer comparé à un vrai Windows | Identique : 208 variantes d'options, et 9 graines sur 2 jeux |
| Annulation du randomizer | Java s'arrête en 4 s environ, rien ne traîne |
| Salon « même réseau », hôte Linux, invité Windows, monde partagé GBA | Marche |
| Salon par relais fixe, hôte Windows, invité Linux, partie partagée GBA et DS | Marche, même état des deux côtés |
| Dossier des parties, lien vers le navigateur, plein écran, clavier AZERTY, code copié-collé | Marche |
| Mémoire et processeur en DS | Environ 800 Mo et 1,5 cœur, sans carte graphique |

**Pas validé**

- [ ] Salon par Internet : le tunnel s'ouvre sous Linux, mais ses adresses ne répondaient pas cette nuit-là. Même échec avec le programme de Cloudflare lancé sur le vrai Windows
- [ ] Un vrai PC Ubuntu, avec son bureau, sa carte graphique et Wayland
- [ ] Manettes Xbox, PlayStation et Switch
- [ ] Son à l'oreille, retard compris
- [ ] Échange par câble GBA entre Linux et Windows (le câble se branche, l'échange n'a pas été fait)
- [ ] Banque : la page s'ouvre, aucun Pokémon déplacé
- [ ] Glisser-déposer, écran à forte densité
- [ ] Ubuntu plus ancien que 24.04, autres distributions

## Si un portage natif devient utile

Prototype jetable essayé : fenêtre Avalonia, son PulseAudio et vrais moteurs Linux. Il fonctionne, et un état DS enregistré sous Windows continue sous Linux à l'octet près sur 9 000 images. Sur gpSP, un relevé sur 40 différait, sans suite : cause non cherchée. À prévoir :

- **Heure commune** (`VirtualClock`) : inactive hors Windows. Il faut remplacer `time`, `localtime`, `mktime`, `gettimeofday` et `clock_gettime` dans la table du moteur `.so`. Pour mGBA, garder l'heure locale : sinon la partie partagée se désynchronise d'avec Windows.
- **Musique DS** (`LibretroCore.Pe`) : lit le format des DLL Windows. Sous Linux, elle ne trouve rien et lit une adresse sans rapport.
- **Tunnel** : adresse et empreinte du fichier Linux, et `/dev/null` au lieu de `NUL`.
- **Randomizer** : zip Linux, `java` au lieu de `java.exe`, droit d'exécution absent du zip, recalage de 16 crans (voir plus haut).
- **Emballage** : Velopack fabrique un AppImage avec son propre `releases.linux.json`.
