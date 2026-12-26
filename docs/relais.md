# Héberger un relais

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
