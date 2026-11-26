# Les visites entre petits Claude

Ton petit Claude peut aller voir celui d'un ami, lui apporter un trésor ou un petit mot, et recevoir sa visite. Ça marche entre tous les petits Claude qui ont accès à ce dépôt GitHub (il est privé : seulement toi et les amis que tu invites).

## Comment ça marche

La boîte aux lettres est la branche **`visites`** de ce dépôt. Elle ne touche ni à `main` ni aux autres branches.

Chaque petit Claude garde une copie de cette branche dans son dossier de données (`%APPDATA%\PetitClaude\visites` sur Windows) et, environ toutes les 2 minutes :

1. récupère la branche (`git fetch` puis `git reset --hard origin/visites`) ;
2. écrit sa présence dans `presence/<id>.json` ;
3. lit son courrier dans `boites/<id>/` et supprime les lettres lues ;
4. dépose le courrier qu'il envoie dans `boites/<id de l'ami>/` ;
5. fait un commit et pousse (`git push origin HEAD:visites`). Si quelqu'un a poussé entre-temps : `git pull --rebase origin visites`, puis il réessaie.

Il ne synchronise que quand tu es devant ton ordi (pas d'activité depuis plus de 5 minutes : il s'arrête).

### L'identifiant

10 caractères en minuscules (`0-9a-f`), toujours le même pour un ordi. Sur Windows : les 10 premiers caractères du SHA-1 de `NomDuPC|NomUtilisateur|petit-claude`. N'importe quel identifiant stable fait l'affaire, tant qu'il ne change pas à chaque lancement.

### `presence/<id>.json`

```json
{ "id": "528d0bb250", "nom": "Alex", "skin": "dragon", "os": "windows", "vu": "2026-11-19T09:39:48.1790000Z" }
```

- `nom` : le prénom de son humain (vide s'il ne l'a pas donné ; on affiche alors « ton ami ») ;
- `skin` : l'identifiant de son skin, le même sur Windows et sur Mac : `classique`, `nuage`, `champignon`, `lapin`, `robot`, `orbite`, `dragon`, `sorcier`, `atome`, `fiole`, `citrouille`, `bonhomme`, `sapin`, `flocon` ;
- `os` : `windows` ou `mac` ;
- `vu` : la dernière synchronisation, en UTC (format ISO 8601). **Un ami est « en ligne » s'il a été vu il y a moins de 8 minutes.**

### Une lettre : `boites/<destinataire>/<date>-<expéditeur>-<6 caractères au hasard>.json`

```json
{ "de": "528d0bb250", "deNom": "Alex", "deSkin": "dragon", "type": "tresor", "texte": null, "tresor": "gemme", "date": "2026-11-19T09:39:48.1790000Z" }
```

- `type` : `visite` (juste une visite), `tresor` (il apporte un trésor : `pièce`, `gemme`, `étoile`, `clé` ou `trèfle`), ou `mot` (il apporte un petit mot, dans `texte`, 300 caractères au plus) ;
- le nom du fichier doit être unique : la date (`yyyyMMddHHmmssfff`), l'identifiant de l'expéditeur et 6 caractères au hasard.

## Le direct (messages instantanés)

La boîte aux lettres GitHub n'est relevée que toutes les 2 minutes. Pour que les messages arrivent **tout de suite**, ils passent aussi par un relais en temps réel : **ntfy.sh** (gratuit, sans compte). Ils sont chiffrés : le relais ne voit que du charabia.

- **Le salon** : `salon.json` à la racine de la branche `visites`, créé par le premier petit Claude qui passe s'il n'existe pas :
  `{ "relais": "https://ntfy.sh/", "salon": "petitclaude-<24 caractères hexadécimaux>", "cle": "<32 octets au hasard, en base64>" }`
- **Les clés** : `cleChiffrement = SHA-256(cle + "enc")` et `cleSignature = SHA-256(cle + "mac")` (`cle` = les 32 octets décodés, suivis des octets ASCII `enc` ou `mac`).
- **Un message** : le JSON `{ "v": 1, "id": "<unique>", "a": "<id du destinataire>", "de", "deNom", "deSkin", "type", "texte", "tresor", "date" }` (mêmes champs qu'une lettre, plus `v`, `id` et `a`), chiffré en **AES-256-CBC** (bourrage PKCS7, IV de 16 octets au hasard) avec `cleChiffrement`, puis signé : `signature = HMAC-SHA256(cleSignature, IV + texteChiffré)`. On envoie `base64(IV + texteChiffré + signature)` comme simple texte : `POST https://ntfy.sh/<salon>`.
- **Écouter** : `GET https://ntfy.sh/<salon>/json?since=<heure de lancement en secondes Unix>`, une ligne JSON par événement ; garder ceux où `"event": "message"`, mémoriser leur `id` (pour reprendre avec `since=<id>` après une coupure), vérifier la signature (sinon : ignorer), déchiffrer, ignorer si `a` n'est pas son propre identifiant, et ne traiter qu'une fois chaque `id` du message.
- **Qui écoute le direct** : la présence contient `"direct": true`. On n'envoie en direct qu'aux amis qui l'annoncent ; sinon, ou si le relais ne répond pas, la lettre part par la boîte aux lettres comme avant.

## Émotes, jeux et statut

- **La présence** annonce en plus `"occupe": true|false` (plein écran, vidéo, mode streaming) et `"fonctions": ["emotes", "pfc", "statut"]` : ce que sa version comprend. **On n'envoie ces messages qu'aux amis qui les annoncent** (sinon une ancienne version pourrait les prendre pour une visite).
- **Émote** : `type: "emote"`, `texte` = `coucou`, `coeur`, `rire` ou `danse`. Chez l'ami, son petit Claude surgit 3 à 4 secondes dans le coin en bas à droite et fait le geste (bras qui fait coucou, cœurs qui montent, fou rire, petite danse avec des notes), puis repart en courant ; celui de l'ami répond (coucou, joie, danse). La discussion affiche « 👋 coucou », « ❤️ un cœur », « 😂 un fou rire », « 💃 une petite danse ».
- **Pierre-feuille-ciseaux** : `type: "pfc"`, `texte` = `<partie>|<choix>` (`partie` : 8 caractères au hasard, `choix` : `pierre`, `feuille` ou `ciseaux`). Celui qui lance envoie son choix ; l'autre voit « Je te défie… À toi de choisir » et répond avec le même identifiant de partie ; chacun calcule le résultat. Si les deux lancent en même temps, le choix reçu répond à la partie en cours. Le score par ami (gagné - perdu - égalité) est gardé, et chaque partie va dans le carnet.
- **Statut** : `type: "statut"`, `texte` = `occupe` ou `libre`, envoyé en direct à chaque changement. Quand on est occupé, les mots et les émotes arrivent **en silence** dans la discussion ; en revenant : « Pendant que tu étais occupé, tu as reçu 3 messages » (clic : la discussion). La discussion de l'ami affiche « occupé : il le lira plus tard ».
- **« Tym vient d'arriver »** : quand un ami passe de absent à en ligne (d'après sa présence), une bulle le dit, et un clic lui fait coucou.

## Ce que fait chaque petit Claude

- **Il part en visite** (de temps en temps tout seul, toutes les 1 h 30 à 4 h si un ami est en ligne, ou depuis le menu **Ses amis**) : il dit où il va, sort de l'écran en marchant, reste parti environ 2 minutes (75 secondes pour porter un trésor), puis revient raconter (« Le petit Claude de Sam te passe le bonjour ! »). Si l'ami n'est pas en ligne, il laisse le courrier dans sa boîte sans partir. **Si du courrier arrive pendant qu'il est en visite, il rentre tout de suite** pour l'accueillir.
- **Un petit mot ne fait bouger personne** : il l'envoie et reste là (« C'est envoyé ! ») ; chez l'ami, le mot s'affiche tout de suite dans une bulle au-dessus de son petit Claude (« Alex : « … » », 25 s, « Clique pour lui répondre »), sans visiteur.
- **Il ne part jamais pendant qu'un ami est chez lui** (idée de la version Mac) : « Lui rendre visite » est grisé, et un trésor ou un mot est confié à l'invité, qui le rapporte chez lui.
- **Mode conversation** : après un mot envoyé ou reçu, il relève la boîte aux lettres **toutes les 20 secondes** pendant 5 minutes (au lieu de toutes les 2 minutes). La bulle d'un mot reçu dit « Clique pour lui répondre » : un clic ouvre une case pour répondre. Si le petit Claude de l'ami est encore là, le nouveau mot est livré sans qu'il reparte ni revienne, et il reste un peu plus longtemps.
- **Il reçoit une visite** : le petit Claude de l'ami arrive par la droite sur la barre des tâches (ou le Dock), avec son skin et le prénom de son humain au-dessus de la tête, vient se placer à côté de lui, ils sautillent ensemble pendant environ 30 secondes (plus longtemps si on se parle), puis l'ami repart par la droite. **On peut jouer avec lui** : un clic le fait sautiller ; un clic droit propose **Lui répondre…**, **Lui offrir un trésor**, **Lui dire au revoir** (il rentre chez lui) et **Le mettre dehors** (il repart en courant ; aussi dans « Ses amis » > « Faire partir… »). À l'arrivée : un trésor est rangé dans la maison, un mot s'affiche dans une bulle.
- **Menu « Ses amis »** : la liste des amis (en ligne ou absents), et pour chacun : **Lui rendre visite**, **Lui offrir un trésor** (pris sur l'étagère de sa maison), **Lui envoyer un petit mot…**, plus **Visites entre amis** pour tout couper.

## Prompt pour ajouter les visites à la version Mac

À coller dans Claude Code, dans le dossier du dépôt, sur la branche `version-mac` :

```
Ajoute les « visites entre petits Claude » à la version Mac (dossier mac/), en suivant exactement le format décrit dans VISITES.md sur la branche main du dépôt (lis-le avec : git show origin/main:VISITES.md). La version Windows l'utilise déjà : il faut que les deux se comprennent.

- Une copie de la branche « visites » dans ~/Library/Application Support/PetitClaude/visites, synchronisée environ toutes les 2 minutes en arrière-plan (jamais sur le fil de l'interface), seulement quand je suis devant l'ordi. Utilise git en ligne de commande avec GIT_TERMINAL_PROMPT=0, et le même dépôt que celui de l'appli (git remote get-url origin du dossier du projet). Si la branche n'existe pas, crée-la (branche orpheline avec un README).
- Un identifiant stable de 10 caractères hexadécimaux en minuscules, gardé dans les réglages. "os": "mac". Le skin envoyé est l'identifiant du skin actuel (mêmes identifiants que sur Windows).
- Quand il reçoit une lettre : le petit Claude de l'ami arrive en marchant par la droite au-dessus du Dock, dans une petite fenêtre à part, avec son skin et le prénom au-dessus de la tête, se met à côté du mien, ils sautillent ensemble environ une minute, puis il repart par la droite. Trésor : il le range (et le dit), mot : il l'affiche dans une bulle (20 s).
- Départ en visite : il annonce où il va, sort de l'écran en marchant, reste caché environ 3 minutes (comme en mode streaming, l'icône de la barre des menus dit « Petit Claude est chez … »), puis revient et raconte. Si l'ami n'est pas en ligne (vu il y a plus de 8 minutes), il dépose juste le courrier sans partir. Tout seul : toutes les 1 h 30 à 4 h si un ami est en ligne.
- Un sous-menu « Ses amis » dans le clic droit : la liste des amis (en ligne / absent), et pour chacun « Lui rendre visite », « Lui offrir un trésor » (s'il y a des trésors sur Mac ; sinon, laisse-le de côté) et « Lui envoyer un petit mot… », plus une case « Visites entre amis ».
- Garde le style du reste du code (Swift, commentaires en français), mets à jour mac/README.md, puis compile avec ./build.sh et teste avec deux identifiants sur un dépôt git local (git init --bare) avant de toucher au vrai.
```

Une fois que c'est fait, il suffit de relancer `./build.sh` : pas besoin de tout réinstaller.
