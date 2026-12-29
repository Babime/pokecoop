# Héberger un relais

Deux possibilités : [Cloudflare Workers](#sur-cloudflare-workers), sans serveur ni domaine, ou [ton propre serveur](#sur-ton-serveur).

## Sur Cloudflare Workers

Il faut un compte Cloudflare (l'offre gratuite suffit) et Node.js. De préférence un compte réservé au relais : il peut consommer presque tout le quota gratuit du jour. Dans `relais-cloudflare` :

1. `npm ci`, puis `npx wrangler login`.
2. `npx wrangler deploy` affiche l'adresse, par exemple `pokecoop-relais.compte.workers.dev`.
3. `npx wrangler secret put CLE` : choisis une longue clé au hasard. Sans elle, le relais refuse de créer un salon.
4. Dans PokeCoop : **Réglages → Multijoueur → Relais** : `pokecoop-relais.compte.workers.dev#clé`. Tes amis n'ont besoin que du code d'invitation, qui ne contient pas la clé.

### Plafond de 100 000 requêtes par jour

Le relais compte lui-même et s'arrête avant : avertissement à 80 000, plus de nouveau salon à 90 000, fermeture des salons à 96 000. Il repart à minuit UTC. Les parties des joueurs sont enregistrées ; en monde partagé, chacun peut continuer seul.

- Le compte additionne les requêtes du Worker et celles de l'objet durable, alors que Cloudflare a un quota séparé pour chacun. Il compte donc trop plutôt que pas assez.
- 20 messages reçus comptent pour une requête. Une connexion en compte deux.
- Un redémarrage du relais ne fait rien oublier : les dépenses sont réservées d'avance.
- `PLAFOND` dans `wrangler.jsonc` (`"vars": { "PLAFOND": "20000" }`) peut baisser ce maximum, jamais l'augmenter.
- **Limite connue** : Cloudflare compte aussi les requêtes que le Worker refuse. Si quelqu'un bombarde l'adresse `workers.dev`, le relais ne peut pas l'empêcher de consommer le quota Workers du compte. Seule une règle de pare-feu sur un domaine à toi bloque avant le Worker.

Mesuré sur Noir 2 en partie partagée à deux : environ 11 500 requêtes par heure, en ×1 comme en ×3, soit environ 8 h par jour. En monde partagé, au plus 2 800 par heure et par joueur, câble link non compris.

Essais : `npm test` pour le compteur, `powershell -ExecutionPolicy Bypass -File essais.ps1` pour le relais complet, lancé en local.

## Sur ton serveur

Facultatif : entre amis, le code d'invitation suffit. Un relais dédié garde les salons ouverts sans l'hôte et permet les salons publics.

1. `powershell -ExecutionPolicy Bypass -File tools\publier.ps1 -Relais` crée `dist\Relais-linux-x64` et `dist\Relais-win-x64`.
2. Copie le fichier `PokeCoop.Relay` sur le serveur et lance `./PokeCoop.Relay 41800 127.0.0.1` derrière un proxy HTTPS qui accepte les WebSockets. Avec Caddy :

   ```
   relais.exemple.fr {
       reverse_proxy 127.0.0.1:41800
   }
   ```
3. Dans PokeCoop : **Réglages → Multijoueur → Relais** : `relais.exemple.fr`.

Sans proxy (`./PokeCoop.Relay 41800`), l'adresse est `serveur:41800` et les échanges ne sont pas chiffrés.

Le relais ne reçoit jamais de ROM. Il transmet sans les lire ni les garder les positions, messages, images en direct et, en partie partagée, l'état du jeu.
Chaque salon accepte 8 joueurs. Un salon vide disparaît au bout de 2 minutes (1 heure si l'entrée est fermée).
