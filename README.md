# Foueville

Un SMP dans Terraria en 3D : village commun, factions, guerres annoncées, boss en event.

## Jouer

1. Installe Terraria et tModLoader sur Steam.
2. Télécharge [Foueville.exe](https://github.com/mprimestaff/foueville/raw/main/Foueville.exe) et ouvre-le.
3. Clique sur Jouer : le launcher télécharge tous les mods. HD Reshade demande un bon PC, tu peux le couper dans l'onglet Mods.

## Mettre à jour le serveur ou les mods

Le launcher lit `foueville.json` à chaque ouverture.

- **Adresse du serveur** : `serveur.adresse` et `serveur.port`.
- **Nouvelle version du mod** : change `version`, `url` (en https) et `sha256` du mod, puis `version` tout en haut.

Le launcher refuse un fichier dont l'empreinte `sha256` ne correspond pas.

## Commandes

| Commande | Effet |
|---|---|
| `/spawn` `/home` `/sethome` `/back` | se déplacer |
| `/tpa` `/tpahere` | rejoindre un joueur ou le faire venir |
| `/repere <nom>` | marquer un endroit sur la carte |
| `/msg <joueur> <texte>` `/r <texte>` | messages privés |
| `/aide` | toutes les touches et commandes |
| `/f` ou touche G | factions |
| `/f claim` `/f guerre <nom>` `/f assaut` | territoire et guerre |
| `/f delai <minutes> <durée>` | réglage des guerres (admin) |
| `/foue event` `/foue fin` | ouvrir et fermer un event de boss (admin) |
| F4 ou `/admin` | menu admin |
| `/annonce <texte>` | message à tout le monde (admin) |
| `admin <joueur>` | dans la console du serveur |

Projet non commercial. Crédits dans `sources/mod/CREDITS.txt`.
