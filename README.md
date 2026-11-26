# Petit Claude

Un petit Claude en pixel art qui vit sur la barre des tâches de Windows 11 : il se balade, te rappelle de boire de l'eau, tient tes dépenses, range tes fichiers et te prévient quand Claude Code a fini de répondre.

## Installer

1. Télécharge ce dépôt (bouton **Code**, puis **Download ZIP**) et décompresse-le où tu veux.
2. Double-clique sur `build.cmd` : il fabrique `PetitClaude.exe` avec le compilateur déjà présent dans Windows, rien à installer.
3. Double-clique sur `PetitClaude.exe`.

Tes données sont rangées dans `%APPDATA%\PetitClaude`.

## Les visites entre amis

Ton petit Claude peut rendre visite à celui d'un ami (clic droit > **Ses amis**) : il sort de ton écran, arrive chez ton ami avec son skin et ton prénom au-dessus de la tête, puis revient te raconter. Il peut apporter un trésor de sa maison ou un petit mot, et il reçoit aussi des visites. Tout passe par la branche `visites` de ce dépôt : voir [VISITES.md](VISITES.md) (avec le prompt pour l'ajouter à la version Mac).

**Tu as un Mac ?** La version Mac est dans le dossier [mac](mac) ; [POUR-LA-VERSION-MAC.md](POUR-LA-VERSION-MAC.md) explique comment la brancher sur les visites.

## Venu de la version Mac

Ces fonctions ont été inventées pour la version Mac (dossier `mac`), puis reprises ici :

- **Son skin** (clic droit > **Son skin**) : il garde toujours sa forme de petit Claude, change de couleurs (avec un contour pour se voir sur fond clair) et enfile un costume inspiré d'un des personnages de [Peep](https://github.com/jclasley/peep) (de jclasley) : Nuage (un petit nuage qui lui pleut dessus), Champignon, Lapin, Robot, Orbite, Dragon, Sorcier, Atome, Fiole, Citrouille, Bonhomme de neige, Sapin et Flocon, ou **un skin au hasard**.
- **Mode balle rebondissante** : lancé, il rebondit sur le sol, les bords, le haut de l'écran et le haut des fenêtres, puis finit avec des étoiles autour de la tête.
- **Vitesse** : Normale, ×1,5, ×2 ou Turbo ×3.
- **Le plafond** : il grimpe le long d'un bord jusqu'en haut, puis avance suspendu, une main après l'autre.
- **Pendant tes vidéos** (YouTube, Twitch, Crunchyroll) : il sort de l'écran et fait le guet dans le coin en bas à droite. Quand Claude a fini, il monte et te fait coucou (un clic sur sa tête ouvre Claude).
- **Mode streaming** : il reste caché sans un bruit ; une icône près de l'horloge permet de le rappeler.
- **Plusieurs sessions de Claude au travail** : il s'assoit devant un petit écran par session.
- **Claude Code** (clic droit) : le brancher ou le débrancher en un clic (copie de sécurité de tes réglages avant).

## Le refaire avec Claude Code

Le fichier [PROMPT-POUR-UN-AMI.md](PROMPT-POUR-UN-AMI.md) contient un prompt à coller dans Claude Code pour le reconstruire de zéro.

## Il s'améliore tout seul

Chaque soir à 23 h, une nouvelle amélioration est publiée ici (voir [AMELIORATIONS.md](AMELIORATIONS.md)). Quand ton ordi est allumé, le petit Claude la récupère, vérifie qu'elle fonctionne et redémarre tout seul avec. Tu peux couper ça dans son menu : clic droit, **Mises à jour**.
