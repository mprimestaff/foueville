# Foueville

Un SMP dans Terraria en 3D : village commun, factions, guerres annoncées, boss en event.

## Jouer

1. Installe Terraria et tModLoader sur Steam.
2. Télécharge [MiniCorpLauncher.exe](https://github.com/mprimestaff/foueville/raw/main/MiniCorpLauncher.exe) et ouvre-le.
3. Clique sur Jouer : le launcher télécharge tous les mods. HD Reshade demande un bon PC, tu peux le couper dans l'onglet Mods.

## Mettre à jour le serveur ou les mods

Le launcher lit `foueville.json` à chaque ouverture.

- **Adresse du serveur** : `serveur.adresse` et `serveur.port`.
- **Nouvelle version du mod** : change `version`, `url` (en https) et `sha256` du mod, puis `version` tout en haut.
- **Nouveau launcher** : remplace `MiniCorpLauncher.exe` et change `launcher.version` et `launcher.sha256`. Chez les joueurs, il se remplace et redémarre tout seul. `Foueville.exe` est le même fichier, gardé pour les anciens liens.

Le launcher refuse un fichier dont l'empreinte `sha256` ne correspond pas.

## En jeu

| Touche | Effet |
|---|---|
| P | menu de Foueville : voyager, joueurs, repères, aide |
| G | factions et guerres |
| J | carte en relief |
| E | inventaire et recettes |
| Tab | joueurs connectés |
| X | zoom |
| F4 | menu admin |

Pour nommer un admin, tape `admin <joueur>` dans la console du serveur.

Projet non commercial. Crédits dans `sources/mod/CREDITS.txt`.
