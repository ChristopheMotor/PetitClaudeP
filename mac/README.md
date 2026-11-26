# Petit Claude pour Mac

La version Mac du petit Claude : il vit en bas de l'écran (au-dessus du Dock), se balade, te rappelle de boire de l'eau et te prévient quand Claude Code a fini de répondre.

Le personnage, ses bulles BD, sa personnalité et ses répliques viennent de la version Windows.

## Installer

1. Il faut le compilateur Swift d'Apple : Xcode, ou juste les outils en ligne de commande (`xcode-select --install`).
2. Dans le dossier `mac`, lance `./build.sh` : il fabrique `PetitClaude.app`.
3. Glisse `PetitClaude.app` dans **Applications**, puis double-clique dessus.

Il n'a pas d'icône dans le Dock : pour le quitter, fais un clic droit sur lui, puis **Au revoir**.

Tes données sont rangées dans `~/Library/Application Support/PetitClaude`.

## Ce qu'il fait

- **Son skin** (clic droit > **Son skin**) : le petit Claude classique, ou un des 13 personnages de [Peep](https://github.com/jclasley/peep), dessinés tels quels : Nuage, Champignon, Lapin, Robot, Orbite, Dragon, Sorcier, Atome, Fiole, Citrouille, Bonhomme de neige, Sapin et Flocon. Il y a aussi **Un skin au hasard**. Chaque personnage garde ses animations (la pluie du nuage, les ailes du dragon, les électrons de l'atome…) et fait tout comme le petit Claude : il sautille en marchant, sort des bras pour grimper et se tenir au plafond, suit ta souris des yeux, met des lunettes quand tu codes. Ton choix est gardé.
- **Mode balle rebondissante** (clic droit) : quand tu le lances, il rebondit partout, sur le sol, les bords et le haut de l'écran, et le haut des fenêtres. Il s'étire en vol, s'écrase à chaque choc, et finit avec des étoiles autour de la tête. Dans ce mode, il adore être lancé : il ne boude pas.
- **Vitesse** (clic droit) : Normale, Rapide (×1,5), Très rapide (×2) ou Turbo (×3). Il marche, grimpe, avance au plafond et part se cacher d'autant plus vite, ses pas suivent le rythme, et en mode balle il file plus fort quand tu le lances. Les chutes restent les mêmes.
- **Il vit sa vie** : il marche, s'assoit, saute, cligne des yeux et suit ton curseur du regard. Il respire au repos, s'écrase en atterrissant et s'étire en sautant.
- **Il grimpe** le long des bords de l'écran jusqu'en haut, puis avance suspendu au plafond, une main après l'autre, avant de lâcher prise.
- **Il se pose sur les fenêtres** : il saute sur le haut d'une fenêtre (seulement là où le bord est vraiment visible), s'y promène et la suit si tu la déplaces. Il tombe si elle se ferme, se réduit ou se fait recouvrir. Lancé sur une fenêtre, il atterrit dessus.
- **Quand tu changes de bureau**, il arrive en marchant du côté d'où tu viens.
- **Tu peux l'attraper et le lancer.** Trois lancers trop forts en deux minutes, et il boude.
- **Clic sur lui** : il ouvre l'appli Claude.
- **Il dort** quand tu t'absentes plus de 5 minutes, ou la nuit, et se réveille en sursaut à ton retour.
- **S'il s'ennuie** (personne ne l'a touché depuis 10 minutes) : jonglage, pompes, yo-yo ou lecture.
- **Accessoires selon l'appli au premier plan** : lunettes pour le code (VS Code, Xcode, Cursor, Terminal…), pop-corn pour les vidéos (IINA, VLC, Apple TV…), casque pour les jeux, lunettes de soleil pour la musique (Spotify, Musique…).
- **Il s'ambiance** : quand tu es sur Spotify (ou Musique, Deezer, Tidal) et que ça joue, il danse presque tout le temps. Il sautille en rythme, lève un bras puis l'autre, et des notes de couleur montent autour de lui. Quand la musique joue en fond, il fait une petite danse de temps en temps. Parfois, il commente le titre qui démarre. Spotify et Musique le préviennent tout seuls quand un titre démarre ou se met en pause : pas de permission à donner.
- **Rappels** (désactivables un par un) : boire de l'eau (45 min), reposer les yeux (30 min), bouger (60 min), posture (80 min). Pas de rappel quand tu es absent.
- **Sa personnalité** : gentil ou taquin, il retient ton prénom, commente ce que tu fais, pense à ton déjeuner et au week-end, se souvient de ta journée d'hier et peut te la raconter.
- **Ses stats** (clic droit > **Ses stats**) : l'essentiel de ta journée (temps devant l'écran, ce que tu as le plus fait, messages et réponses de Claude, verres d'eau, lancers, distance qu'il a marchée) et tes totaux. Un clic sur une ligne, et il te la dit.
- **Le panneau des stats** (clic droit > **Ses stats** > **Ouvrir le panneau des stats…**), en trois onglets :
  - **Aujourd'hui** : ton temps par activité ; Claude Code (réponses, en local et sur ton VPS, temps de réflexion, plus longue réflexion, outils utilisés, commandes échouées, demandes d'accord, projets) ; et tout ce qui se passe entre vous (pauses, rappels suivis, lancers, bouderies, siestes, fenêtres visitées, escalades, distance marchée, titres écoutés, temps de danse).
  - **7 derniers jours** : ton temps devant l'écran et tes messages à Claude jour par jour (passe la souris sur un jour pour voir son détail), et tes moyennes.
  - **Depuis le début** : tes totaux, tes records et ta série de jours d'affilée.
- **Il parle de tes stats** : un palier franchi (« C'est ton 500e message à Claude depuis qu'on se connaît ! »), un record battu, un petit bilan le soir après 19 h, une stat au hasard de temps en temps (ou tout de suite avec **Dis-moi une stat**), ta journée d'hier dans le bonjour du matin, et sa plus longue réflexion du jour quand Claude a fini. Les stats restent sur ton Mac : rien que des compteurs et des durées, pas de titres de fenêtres ni de contenu.
- **Plein écran** : il te suit aussi dans les applis en plein écran, où il se balade tout en bas de l'écran (le Dock y est caché), avec ses bulles. Pour qu'il reste en dehors, décoche **Visible en plein écran** dans le clic droit.
- **Pendant tes vidéos** sur YouTube, Twitch ou Crunchyroll (dans Chrome, Safari, Arc, Brave, Edge, Vivaldi ou Opera), il sort de l'écran en marchant, puis fait le guet dans le coin en bas à droite : seuls le haut de sa tête, ses yeux et ses doigts dépassent. Il revient quand tu mets la vidéo en pause ou que tu changes de page. La première fois, macOS demande si « Petit Claude » peut contrôler ton navigateur : accepte, il ne lit que l'adresse de l'onglet affiché. Ça se coupe dans le clic droit (**Se cacher pendant YouTube, Twitch et Crunchyroll**).
- **Mode streaming** (clic droit) : il reste caché, sans aucun son, tant que tu ne le rappelles pas.
- **Quand Claude a fini** (ou attend ton accord) pendant qu'il est caché : il monte un peu plus dans le coin en bas à droite et te fait coucou de la main, pendant 20 secondes, même par-dessus une vidéo en plein écran. Un clic sur sa tête ouvre la bonne conversation. Ensuite, il retourne faire le guet (ou disparaît, en mode streaming). Un clic sur sa tête quand il fait le guet le fait sortir.
- **Pour le faire revenir** : l'icône du petit Claude dans la barre des menus (elle n'apparaît que quand il est caché), puis **Sortir de sa cachette**. Ou rouvre simplement l'appli depuis le dossier Applications.

## Le brancher sur Claude Code

Clic droit sur lui, puis **Brancher sur Claude Code…**. Il ajoute 5 petits « hooks » dans `~/.claude/settings.json` (tes réglages et tes autres hooks sont gardés, et une copie de sécurité est faite dans `settings.json.avant-petitclaude`).

Ensuite, pendant que Claude travaille :

- une petite bulle de pensée apparaît au-dessus de sa tête ;
- il tient l'outil que Claude utilise : loupe (lecture, recherche), marteau (modification), mini terminal (commandes), jumelles (web) ;
- si une commande échoue, il se gratte la tête ;
- quand Claude a fini : un son, une bulle « Claude a fini de répondre (projet) ! Il a réfléchi 2 min 13 s ». Un clic sur la bulle ouvre **la bonne conversation** dans l'appli Claude, ou le bon onglet du Terminal ou d'iTerm (macOS demande une fois la permission). Pour les autres terminaux, il ouvre l'appli ;
- quand Claude attend ton accord : « Claude a besoin de ton accord », avec le même clic vers la bonne conversation ;
- quand **plusieurs sessions** travaillent en même temps, il s'assoit devant un petit écran par session (4 au maximum), de la couleur de l'outil utilisé (vert : terminal, orange : modification, bleu : lecture, violet : web), et les regarde à tour de rôle.

Tu peux aussi le faire depuis le terminal :

```bash
/Applications/PetitClaude.app/Contents/MacOS/PetitClaude --hooks install
```

(`--hooks uninstall` pour le débrancher, `--hooks status` pour vérifier.)

Si tu déplaces l'appli, rebranche-le : les hooks pointent vers son emplacement.

## Les visites entre petits Claude

Ton petit Claude peut rendre visite à celui d'un ami (sur Mac ou sur Windows), lui apporter un trésor ou un petit mot, et recevoir sa visite. Ça marche entre tous les petits Claude qui ont accès au dépôt GitHub. Le format est décrit dans `VISITES.md` sur la branche `main`, le même que la version Windows.

- **La boîte aux lettres** est la branche `visites` du dépôt, copiée dans `~/Library/Application Support/PetitClaude/visites`. Il la synchronise toutes les 2 minutes en arrière-plan, seulement quand tu es devant ton Mac. Il faut que `git fetch` marche sans mot de passe dans le dossier du projet, et que l'appli ait été compilée avec `./build.sh` depuis ce dossier (c'est comme ça qu'elle connaît l'adresse du dépôt).
- **Un ami vient le voir** : son petit Claude arrive en marchant par la droite au-dessus du Dock, avec son skin et le prénom de son humain au-dessus de la tête, se met à côté du tien, et ils sautillent ensemble environ 30 secondes (plus longtemps si vous vous parlez) avant qu'il reparte. Un trésor est rangé (et il te le dit). **On peut jouer avec lui** : un clic le fait sautiller ; un clic droit propose **Lui répondre…**, **Lui offrir un trésor**, **Lui dire au revoir** (il rentre chez lui) et **Le mettre dehors** (il repart en courant, comme avec clic droit sur le tien > **Faire partir le petit Claude de…**).
- **Un petit mot ne fait bouger personne** : ton petit Claude l'envoie et reste là (« C'est envoyé ! »). Chez l'ami, le mot s'affiche tout de suite dans une bulle (« Alex : « … » », 25 secondes) ; un clic sur la bulle ouvre la discussion.
- **Il part en visite** : il dit où il va, sort de l'écran en marchant et reste parti environ 2 minutes (75 secondes pour porter un trésor ; l'icône de la barre des menus dit « Petit Claude est chez … »), puis revient raconter. Si du courrier arrive pendant qu'il est en visite, il rentre tout de suite. Si l'ami n'est pas en ligne, il dépose juste le courrier. Il ne part jamais pendant qu'un ami est chez lui : un trésor ou un mot est confié à l'invité. Tout seul, il part de temps en temps (toutes les 1 h 30 à 4 h) quand un ami est en ligne.
- **Le direct** : les mots, trésors et visites arrivent en moins d'une seconde grâce à un relais en temps réel (ntfy.sh, gratuit, sans compte). Ils sont chiffrés (AES-256 et HMAC-SHA256) avec la clé du salon, rangée dans le dépôt privé (`salon.json` sur la branche `visites`) : le relais ne voit que du charabia. Si l'ami n'écoute pas le direct, ou si le relais ne répond pas, tout passe par la boîte aux lettres, relevée toutes les 20 secondes pendant 5 minutes après un mot (sinon toutes les 2 minutes).
- **Clic droit > Ses amis** : la liste des amis (en ligne ou absents), et pour chacun **Discuter avec lui…**, **Lui faire coucou 👋**, **Lui rendre visite**, **Lui offrir un trésor** (ceux qu'on t'a offerts) et **Le bloquer** (il n'apparaît plus et son courrier est jeté ; **Petits Claude bloqués** pour le débloquer), plus **Visites entre amis** pour tout couper.
- **Ton prénom** (clic droit > Sa personnalité) s'affiche au-dessus de sa tête chez tes amis. Sinon, il y est « le petit Claude de ton ami ».
- **La discussion** (clic droit > **Discuter avec mes amis…**, ou un clic sur la bulle d'un mot) : une petite fenêtre au-dessus de lui, avec tes amis en haut, les bulles au milieu (gardées dans `discussions.json`, les 400 dernières) et la case pour écrire (Entrée pour envoyer). Le bouton **Visite** l'envoie chez l'ami.
- **Les émotes** 👋 ❤️ 😂 💃 (boutons de la discussion) : chez l'ami, ton petit Claude surgit 3 à 4 secondes dans le coin en bas à droite et fait le geste (coucou, cœurs qui montent, fou rire, petite danse), puis repart en courant ; le sien répond. Une par seconde au plus.
- **Pierre-feuille-ciseaux** (bouton **✊✋✌️ Jouer**) : tu choisis, ton ami voit « Je te défie… » et choisit à son tour, le résultat s'affiche des deux côtés. Le score contre chaque ami est gardé (affiché à côté de son statut).
- **Occupé** : en mode streaming, pendant une vidéo, ou dans une appli en plein écran (si « Visible en plein écran » est coupé), il prévient tes amis en direct. Leurs mots et leurs émotes arrivent alors en silence dans la discussion, et en revenant : « Pendant que tu étais occupé, tu as reçu 3 messages » (un clic : la discussion). Chez toi, un ami occupé est marqué « occupé : il le lira plus tard ».
- **« Le petit Claude de … vient d'arriver ! »** : une bulle quand un ami passe en ligne ; un clic lui fait coucou.
- Émotes, jeu et statut ne partent qu'aux amis dont la version les comprend (leur présence l'annonce) : sinon les boutons sont grisés (« Son petit Claude doit être mis à jour »).

Pour voir l'arrivée d'un ami sans rien envoyer : `PetitClaude --demo ami` (`--demo dehors` pour le mettre dehors, `--demo mot` pour un petit mot en bulle, `--demo coucou-ami`, `coeur`, `rire` ou `danse` pour une émote, `--demo defi` pour un défi à pierre-feuille-ciseaux, `--demo discussion` pour ouvrir la discussion, `--demo occupe` pour le récap du retour). Pour voir l'état de la boîte aux lettres : `PetitClaude --visites statut`.

## Avec ton VPS

Si tu utilises aussi Claude Code sur un serveur (dans l'appli Claude en session SSH, ou en ssh dans un terminal) : clic droit sur lui, puis **Brancher un VPS…**, avec le nom de la machine dans `~/.ssh/config`. Il faut que `ssh <nom>` marche sans mot de passe (avec ta clé).

Sur le serveur, il ajoute les 5 mêmes hooks dans `~/.claude/settings.json` (tes autres hooks sont gardés, et une copie de sécurité est faite dans `settings.json.avant-petitclaude`) et un petit script dans `~/.petitclaude`, qui note chaque événement dans un fichier. Le petit Claude lit ce fichier en direct par ssh : aucun port à ouvrir.

Ensuite, les chats du VPS font comme ceux en local : bulle « Claude a fini de répondre (projet, VPS) ! », outils dans ses mains, petits écrans. Ses stats séparent **En local** et **Sur le VPS**. Si la connexion tombe (Mac en veille, réseau coupé), il se reconnecte tout seul. Ça marche pour les conversations commencées après le branchement.

Depuis le terminal :

```bash
/Applications/PetitClaude.app/Contents/MacOS/PetitClaude --vps install vps
```

(`--vps uninstall` pour le débrancher et tout enlever du serveur, `--vps status` pour vérifier.)

## Avec Brainless

Si l'appli Brainless est ouverte, le petit Claude lit ta journée par son serveur local (`~/Library/Application Support/Brainless/brainless-ipc.sock`) :

- **Cours** : il te prévient 10 minutes avant chaque cours, avec la salle.
- **Routine** : à l'heure de chaque élément (lever, repas, salle, coucher…), une bulle s'affiche. Un clic dessus coche l'élément dans Brainless.
- **Devoirs** : une fois par jour, il te dit ce qui est à rendre aujourd'hui ou en retard.
- **Bonjour du matin** : il ajoute ton nombre de cours du jour.
- **Clic droit > Brainless** : ta journée, ta routine (un clic coche l'élément en cours), ajouter une dépense (« 42,90 courses leclerc », enregistrée dans ton budget Brainless), ouvrir Brainless, et activer ou couper ces rappels.

Pour vérifier le lien depuis le terminal (lecture seule) :

```bash
/Applications/PetitClaude.app/Contents/MacOS/PetitClaude --brainless
```

## Voir un mouvement tout de suite

```bash
/Applications/PetitClaude.app/Contents/MacOS/PetitClaude --demo plafond
```

(`--demo bureau` pour l'arrivée sur un bureau, `--demo fenetre` pour sauter sur une fenêtre, `--demo coucou` pour sa tête qui dépasse du coin, `--demo streaming` pour allumer ou couper le mode streaming, `--demo skin` pour passer au skin suivant, `--demo balle` pour le lancer comme une balle, `--demo video` pour faire comme si tu regardais une vidéo pendant 45 secondes, `--demo vitesse` pour passer à la vitesse suivante, `--demo stats` pour ouvrir le panneau des stats, `--demo stat` pour qu'il te dise une stat.)

Pour lire ses stats depuis le terminal (enregistrées chaque minute), avec les phrases qu'il peut te dire en ce moment :

```bash
/Applications/PetitClaude.app/Contents/MacOS/PetitClaude --stats
```

Pour voir le panneau des stats en images (ses trois onglets, en clair et en sombre) :

```bash
/Applications/PetitClaude.app/Contents/MacOS/PetitClaude --apercu-stats ~/Desktop/stats
```

Pour voir tous les skins d'un coup, dans plusieurs poses, sans toucher au petit Claude à l'écran :

```bash
/Applications/PetitClaude.app/Contents/MacOS/PetitClaude --apercu-skins ~/Desktop/skins
```

Il crée deux images, sur fond clair et sur fond sombre (les traits gris marquent le haut de l'écran et le bord d'où il dépasse).

Les dessins des skins viennent de [Peep](https://github.com/jclasley/peep) (licence MIT, © 2026 jclasley), repris dans `Sources/PeepSprites.swift` avec leur licence. Citrouille et Bonhomme de neige viennent de la version de Peep d'avant le 2 novembre 2026. Pour ajouter un skin : son dessin va dans `Peep.looks` (`PeepSprites.swift`), puis une ligne dans `Skin.all` (`Skins.swift`) avec la place de ses yeux et de ses bras.

## Pas encore dans la version Mac

La page web des dépenses (sur Mac, elles vont dans Brainless), le rangement des fichiers, sa maison, la chasse aux trésors (sur Mac, il garde seulement ceux que ses amis lui offrent) et l'imitation des raccourcis clavier sont pour l'instant seulement dans la version Windows.
