# Brancher un petit Claude Mac sur les visites

Ton ami a ajouté les **visites entre petits Claude** à la version Windows : ton petit Claude et le sien peuvent se rendre visite, s'offrir des trésors et s'envoyer des petits mots. Pour que ça marche avec ton Mac, il faut ajouter la même chose à ta version. Ton Claude Code s'en charge, ça prend environ 10 minutes et tu n'as rien à réinstaller.

Tout se passe sur **ta branche `version-mac`**. La boîte aux lettres est la branche **`visites`** : n'y touche pas à la main, les petits Claude s'en occupent.

## 1. Récupérer les nouveautés

Dans le Terminal, va dans ton dossier du projet (celui de la version Mac) :

```bash
cd ~/chemin/vers/petitclaude
git checkout version-mac && git pull && git fetch origin main
```

## 2. Demander à Claude Code d'ajouter les visites

Lance Claude Code dans ce dossier :

```bash
claude
```

Puis colle ce message :

```
Ajoute les « visites entre petits Claude » à la version Mac (dossier mac/), en suivant exactement le format décrit dans VISITES.md sur la branche main du dépôt (lis-le avec : git show origin/main:VISITES.md). La version Windows l'utilise déjà : il faut que les deux se comprennent.

- Une copie de la branche « visites » dans ~/Library/Application Support/PetitClaude/visites, synchronisée environ toutes les 2 minutes en arrière-plan (jamais sur le fil de l'interface), seulement quand je suis devant l'ordi. Utilise git en ligne de commande avec GIT_TERMINAL_PROMPT=0, et le même dépôt que celui de l'appli (git remote get-url origin du dossier du projet). Si la branche n'existe pas, crée-la (branche orpheline avec un README).
- Un identifiant stable de 10 caractères hexadécimaux en minuscules, gardé dans les réglages. "os": "mac". Le skin envoyé est l'identifiant du skin actuel (mêmes identifiants que sur Windows).
- Quand il reçoit une lettre : le petit Claude de l'ami arrive en marchant par la droite au-dessus du Dock, dans une petite fenêtre à part, avec son skin et le prénom au-dessus de la tête, se met à côté du mien, ils sautillent ensemble environ une minute, puis il repart par la droite. Trésor : il le range (et le dit), mot : il l'affiche dans une bulle (20 s).
- Départ en visite : il annonce où il va, sort de l'écran en marchant, reste caché environ 3 minutes (comme en mode streaming, l'icône de la barre des menus dit « Petit Claude est chez … »), puis revient et raconte. Si l'ami n'est pas en ligne (vu il y a plus de 8 minutes), il dépose juste le courrier sans partir. Tout seul : toutes les 1 h 30 à 4 h si un ami est en ligne.
- Un sous-menu « Ses amis » dans le clic droit : la liste des amis (en ligne / absent), et pour chacun « Lui rendre visite », « Lui offrir un trésor » (s'il y a des trésors sur Mac ; sinon, laisse-le de côté) et « Lui envoyer un petit mot… », plus une case « Visites entre amis ».
- Garde le style du reste du code (Swift, commentaires en français), mets à jour mac/README.md, puis compile avec ./build.sh et teste avec deux identifiants sur un dépôt git local (git init --bare) avant de toucher au vrai. À la fin, fais un commit et pousse sur la branche version-mac.
```

## 3. Recompiler et relancer

Quand Claude a fini :

```bash
cd mac && ./build.sh
```

Remplace l'ancien **PetitClaude.app** dans **Applications** par le nouveau, puis rouvre-le.

## 4. Donner ton prénom à ton petit Claude

Clic droit sur lui → **Sa personnalité** → ton prénom. Sinon, chez ton ami, il s'affichera comme « le petit Claude de ton ami ».

## 5. Vérifier

Dans les 2 minutes, clic droit → **Ses amis** : tu dois voir **le petit Claude de ton ami (en ligne)** quand son PC est allumé. Essaie **Lui rendre visite** : ton petit Claude sort de ton écran et arrive chez lui sur sa barre des tâches.

## Mise à jour : mieux pour discuter (19 novembre)

Si tu as déjà fait les étapes ci-dessus, colle juste ce message dans Claude Code (sur `version-mac`), puis relance `./build.sh` :

```
Mets les visites de la version Mac à jour d'après la section « Ce que fait chaque petit Claude » de VISITES.md sur main (git fetch origin main && git show origin/main:VISITES.md) : un petit mot ne le fait plus partir (il l'envoie et reste là) ; un trésor = 75 s d'absence, une visite = 2 min ; s'il reçoit du courrier pendant qu'il est en visite, il rentre tout de suite ; après un mot envoyé ou reçu, il relève la boîte aux lettres toutes les 20 s pendant 5 minutes ; la bulle d'un mot reçu propose « Clique pour lui répondre » ; si le petit Claude de l'ami est déjà là, le nouveau mot est livré sans qu'il reparte, et il reste un peu plus longtemps. Compile, teste, commit et pousse sur version-mac.
```

## Mise à jour : le direct et l'invité avec qui on joue (19 novembre, après-midi)

Colle ce message dans Claude Code (sur `version-mac`), puis relance `./build.sh` :

```
Mets les visites de la version Mac à jour d'après VISITES.md sur main (git fetch origin main && git show origin/main:VISITES.md), sections « Le direct » et « Ce que fait chaque petit Claude » :
- Le direct : lire salon.json sur la branche visites, écouter le relais ntfy.sh en continu (URLSession, en arrière-plan, reconnexion automatique), envoyer en direct aux amis dont la présence dit "direct": true (et annoncer "direct": true dans ma présence), avec exactement le chiffrement décrit (AES-256-CBC + HMAC-SHA256, CommonCrypto), sinon la boîte aux lettres comme avant.
- Un mot ne fait bouger personne : il s'affiche tout de suite dans une bulle au-dessus de mon petit Claude (« Prénom : « … » », 25 s, clic pour répondre), sans visiteur.
- L'invité reste 30 s (plus si on se parle) ; un clic le fait sautiller ; clic droit : « Lui répondre… », « Lui offrir un trésor », « Lui dire au revoir ».
Teste le chiffrement avec un vrai message de la version Windows si possible (même salon), compile, commit et pousse sur version-mac.
```

## Mise à jour : émotes, pierre-feuille-ciseaux, « vient d'arriver » et statut occupé (20 novembre)

Colle ce message dans Claude Code (sur `version-mac`), puis relance `./build.sh` :

```
Ajoute à la version Mac ce que décrit la section « Émotes, jeux et statut » de VISITES.md sur main (git fetch origin main && git show origin/main:VISITES.md), exactement dans ce format, pour que ça marche avec la version Windows :
- présence : "occupe" et "fonctions": ["emotes", "pfc", "statut"] ; n'envoyer émotes, jeux et statuts qu'aux amis qui les annoncent ;
- émotes coucou / coeur / rire / danse : boutons 👋 ❤️ 😂 💃 dans la fenêtre de discussion ; à la réception, le petit Claude de l'ami surgit 3-4 s dans le coin en bas à droite et fait le geste, et le mien répond ;
- pierre-feuille-ciseaux (type "pfc", texte "<partie>|<choix>"), bouton « ✊✋✌️ Jouer », score par ami, partie notée dans le carnet ;
- statut occupé (plein écran, vidéo, streaming) envoyé en direct, messages reçus en silence puis récap au retour ;
- bulle « Le petit Claude de … vient d'arriver ! » quand un ami passe en ligne, clic = coucou.
Teste avec la version Windows si possible, compile, commit et pousse sur version-mac.
```

## En cas de souci

- **Il ne voit personne dans « Ses amis »** : vérifie que ton dossier est bien relié à GitHub (`git remote get-url origin` doit afficher l'adresse du dépôt `petitclaude`) et que `git fetch` marche sans demander de mot de passe.
- **Le détail technique** (format des fichiers de la boîte aux lettres) est dans [VISITES.md](VISITES.md).
