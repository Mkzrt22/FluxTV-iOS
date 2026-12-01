# Audit complet — FluxTV Player pour Xbox 1.4.0.0

Code audité : branche `xbox` (commit `e14973b`, 22/11/2026). Build, captures, kit de certification : branche `ci-xbox`.
Méthode : 7 audits en parallèle (lecteur, navigation/focus, pages de contenu, premier lancement/réglages/QR,
cœur de données, revue visuelle des 45 captures, Store/conformité/parité iOS), puis vérification des points
majeurs dans le code. Les tests du cœur (41) passent aussi sous Linux/.NET 8 ; plusieurs bugs du cœur ont été
**reproduits en exécutant le code** (mention « reproduit »).

Effort : S = moins d'une heure · M = quelques heures · L = une journée ou plus.
Chemins relatifs à la racine de la branche `xbox`.

---

## 1. Bugs qui touchent les utilisateurs aujourd'hui (priorité 1)

### Données et fiabilité

| # | Problème | Où | Correctif | Effort |
|---|---|---|---|---|
| 1.1 | **Perte totale des favoris, reprises et « vus »** si l'app est tuée ou le courant coupé pendant l'enregistrement : écriture `tmp` → `Delete` → `Move`, sans vidage disque ; un fichier tronqué ou un `.tmp` seul donne une bibliothèque vide, qui écrase ensuite tout (reproduit) | `Core/Library.cs:253-270` | `Flush(true)` + `File.Replace(tmp, path, .bak)` ; au chargement essayer `path`, `.tmp`, `.bak` ; garder un `.corrupt` au lieu d'écraser | S |
| 1.2 | **Une page d'erreur du serveur Xtream (HTML 200) ou un JSON tronqué remplace la liste valide pendant 12 h** → 0 chaîne, même aux lancements suivants (reproduit) | `Core/Repository.cs:675` (`text.Length > 2`) | analyser d'abord, n'écrire que si l'analyse est complète et non vide ; sinon garder l'ancien et réessayer dans 30 min | S/M |
| 1.3 | **« Actualiser les listes » et l'interrupteur « adultes » vident le cache avant de retélécharger** : serveur en panne = plus aucune chaîne ; l'interrupteur adulte retélécharge des dizaines de Mo pour rien | `Services/AppState.cs:191-195`, `Views/SettingsPage.xaml.cs:265,268` | ne plus vider : `force=true` (le cache n'est remplacé qu'en cas de succès) ; pour l'interrupteur, seulement `SourceChanged` | S |
| 1.4 | **Le guide XMLTV disparaît après « Actualiser » jusqu'au redémarrage** (`xmltvTask` jamais remis à zéro), un échec initial fige un guide vide, et le guide en mémoire n'expire jamais (reproduit) | `Core/Repository.cs:291, 594-599, 636` | `xmltvTask = null` dans `ClearCache` et après chaque chargement ; expiration à 6 h ; réessai 30 min après un échec | S |
| 1.5 | **Le zapping vide « Continuer à regarder »** : chaque chaîne traversée entre dans un historique de 60 places partagé avec films/épisodes (reproduit : 60 zaps → 0 reprise) ; et l'Accueil, caché sous le lecteur, reconstruit ses 8 rangées à chaque zap | `Core/Library.cs:26,63-72`, `Views/PlayerView.xaml.cs:716` | plafonds séparés (20 chaînes / 60 contenus) ; n'ajouter la chaîne qu'après ~10 s de visionnage, sans notifier | S |
| 1.6 | **Délai total au lieu d'un délai d'inactivité** : une playlist de 60 Mo exige > 4 Mbit/s, un guide de 200 Mo > 9 Mbit/s, sinon échec (reproduit) | `Core/Http.cs:85,118,128` | relancer `CancelAfter(30 s)` à chaque bloc reçu, plafond global ~20 min (comme iOS) | S |
| 1.7 | **XMLTV : programmes sans `stop` ignorés** (attribut facultatif) → guide vide (reproduit) ; **M3U Latin-1 illisible, XMLTV windows-1252 vide** (reproduit) | `Core/XmlTv.cs:75-76,62`, `Core/Http.cs:170-176` | `Stop` = `Start` suivant ; `CodePagesEncodingProvider` + détection UTF-8 invalide → 1252 | S |
| 1.8 | **Identifiants M3U calculés avec le jeton de l'URL** (`?token=…`) → favoris et reprises perdus à chaque rafraîchissement (reproduit) ; favoris mélangés si on change de fournisseur ; l'ancienne URL (ancien mot de passe) est rejouée | `Core/Models.cs:374, 98, 143`, `Core/Repository.cs:131` | retirer les paramètres volatils avant l'empreinte (+ migration) ; mémoriser l'origine ; résoudre par Id dans le catalogue courant avant l'URL enregistrée | S/M |
| 1.9 | **Écran figé** à l'ouverture de « Tous les films » / à la première recherche : lecture, décodage (> 100 Mo) et écriture du cache sur le fil de l'interface ; chaque frappe de recherche peut relancer le téléchargement complet | `Core/Repository.cs:661-688, 441-456`, `Views/SearchPage.xaml.cs:128-145` | `Task.Run` autour de `Read/Decode/Write` ; garder la `Task` en cours (dédoublonnage) | M |
| 1.10 | **Mémoire** : grosses listes Xtream 3 fois en mémoire (mesuré : 200 000 films = 360 Mo au pic), guide XMLTV entier avec descriptions (mesuré : 404 Mo → 152 Mo retenus), 6 pages gardées en cache, rien sur `EnteredBackground` → risque que la Xbox ferme l'app en arrière-plan, relance complète avec l'intro | `Core/Json.cs:35-47`, `Core/XmlTv.cs:47,107`, `App.xaml.cs` | découpage JSON par objet (comme iOS), fenêtre EPG −1 h/+12 h, descriptions tronquées ; libérer les listes non affichées en arrière-plan ; relance sans intro si `PreviousExecutionState == Terminated` | M/L |
| 1.11 | Le cache disque est écrit en place (fichier tronqué jugé frais 12 h) ; fiche série vide mise en cache 6 h ; un seul élément JSON mal formé arrête toute la liste (reproduit) | `Core/Repository.cs:231, 523-542`, `Core/Json.cs:11` | écriture `.tmp` + remplacement ; ne pas cacher une série sans saisons ; sauter l'élément cassé | S/M |

### Lecteur

| # | Problème | Où | Correctif | Effort |
|---|---|---|---|---|
| 1.12 | **En zappant, l'ancienne chaîne continue (image et son)** pendant le chargement, et même **derrière « Impossible de lire cette chaîne »** ; un `HttpClient` et une `MediaSource` fuient à chaque zap ; chez un fournisseur limité à 1 connexion, la nouvelle chaîne est refusée (vérifié) | `Views/PlayerView.xaml.cs:148-174, 203-207, 359-368` | au début de `Start` : `Pause`, `Source = null`, `Dispose` de l'ancien ; `ShowError` coupe la lecture ; 1 réessai à 1,5 s sur 401/403 après un zap | S |
| 1.13 | **La reconnexion du direct change de format dès la 1re coupure et n'y revient jamais** (et mémorise ce format pour toute la session) | `Views/PlayerView.xaml.cs:329-334, 32, 257` | alterner même format / autre format ; ne mémoriser que si l'ouverture initiale a échoué | S |
| 1.14 | Après « Autre chaîne » puis Ⓑ, **le message d'erreur disparaît et le focus part sur un bouton invisible** (manette inerte, écran noir) | `Views/PlayerView.xaml.cs:809, 862-868` | dans `ClosePanel`, réafficher le panneau d'erreur si `failedShown` | S |
| 1.15 | **User-Agent des playlists (`#EXTVLCOPT`, `|User-Agent=`) appliqué seulement au HLS** : les chaînes `.ts` et les films qui l'exigent échouent avec « format non pris en charge » | `Views/PlayerView.xaml.cs:192, 212, 217` | flux HTTP maison avec en-têtes (`CreateFromStream`) pour le non-HLS | L |
| 1.16 | Pas de délai maximal d'ouverture ni de surveillance de la mise en mémoire tampon ; aucun réessai pour films/séries ; rien quand le réseau revient | `Views/PlayerView.xaml.cs:318-339` | chien de garde 15 s ; 2 réessais silencieux en VOD ; `NetworkStatusChanged` → `OnRetry` | M |

### Parcours et réglages

| # | Problème | Où | Correctif | Effort |
|---|---|---|---|---|
| 1.17 | **« Changer de source » efface la source avant d'en avoir une nouvelle** ; sur l'écran de choix, Ⓑ quitte l'app : changer d'avis = tout retaper à la manette | `Views/SettingsPage.xaml.cs:288-299`, `Services/AppState.cs:165` | ouvrir l'écran en mode « ajout » annulable ; remplacer seulement en cas de succès ; bouton séparé « Supprimer la source » | M |
| 1.18 | **Abonnement expiré ou suspendu jamais signalé** : l'erreur est juste écrite au journal, les chaînes en cache ne se lisent plus sans explication ; ailleurs le message affiche « Compte Expired » (statut brut en anglais) | `Services/AppState.cs:173-188`, `Core/Http.cs:45` | garder `AccountProblem` → bandeau « Ton abonnement a expiré le 3 novembre » + « Changer de source » ; traduire chaque statut | M |
| 1.19 | **Chaînes adultes visibles malgré « Masquer »** via Favoris, Dernières chaînes, le bandeau de l'Accueil et « Continuer » ; le champ Xtream `is_adult` est ignoré | `Services/AppState.cs:262-266`, `Core/Xtream.cs:184-201` | filtrer par catégories masquées dans ces listes ; lire `is_adult` | S |
| 1.20 | **Rangées Films et Séries de l'Accueil jamais rechargées après un échec réseau** (ex. retour de veille) ; « Réessayer » ne relance que les chaînes | `Views/HomePage.xaml.cs:471-509` | `rowsLoadedFor = null` dans les `catch` ; « Réessayer » relance tout | S |
| 1.21 | **Page téléphone : `type="url"` refuse « 192.168.1.10:8080 » ou « line.fournisseur.tv »** (sans http://) alors que l'app les accepte ; si le champ fautif est dans l'onglet masqué, Chrome bloque l'envoi sans rien dire | `Core/PhoneLink.cs:432-453` | `novalidate` + `type="text" inputmode="url"` | S |
| 1.22 | Adresse du guide sans `http://` → guide vide à jamais, sans message ; « guide TV ajouté » affiché même s'il ne marche pas | `Views/SetupPage.xaml.cs:129`, `Core/PhoneLink.cs:301`, `Core/Repository.cs:628` | compléter l'adresse ; essai rapide à l'ajout ; afficher la dernière erreur du guide dans les réglages | M |
| 1.23 | Épisode suivant faux : la **saison 0 (spéciaux) passe en premier** (« Lecture S00E01 ») ; une vieille reprise l'emporte sur un épisode fini après ; « épisode suivant » pendant le générique laisse une reprise à 93 % (reproduit) | `Core/Models.cs:250`, `Core/Library.cs:141-153`, `Views/PlayerView.xaml.cs:734` | saisons 1..n puis 0 ; ignorer les reprises antérieures au dernier vu ; « vu » si reste ≤ min(180 s, 8 %) | S |
| 1.24 | Une série **disparaît de « Continuer à regarder » dès l'épisode fini** (pas d'entrée « Épisode suivant ») | `Core/Library.cs:88-99, 115-116` | dictionnaire `UpNext` rempli à la fin d'un épisode | M |
| 1.25 | **Ⓨ sur « Continuer à regarder » efface la reprise sans confirmation** (partout ailleurs Ⓨ = favori) ; Ⓨ maintenu peut en effacer plusieurs | `Views/HomePage.xaml.cs:449-452`, `UI/CardRow.xaml.cs:59-67` | Ⓨ = favori ; retrait par ☰ avec confirmation ; `if (e.KeyStatus.WasKeyDown) return;` partout | S |
| 1.26 | Catégorie « Favoris » des Films/Séries pas à jour (affiche retirée toujours là, grille vide figée) | `Views/CatalogView.xaml.cs:250-258, 329-362` | `RefreshFavoritesCategory()` dans `OnLibraryChanged` | S |
| 1.27 | Fiche série : en cas d'erreur, pas de bouton Réessayer (iOS en a un) | `Views/SeriesDetailPage.xaml.cs:68-82` | bouton Réessayer focalisé | S |
| 1.28 | Reprise d'épisode depuis l'Accueil : jusqu'à 4 s sans rien, et un 2e appui relance l'épisode | `Services/AppState.cs:400-435` | ouvrir le lecteur tout de suite ; jeton anti-double appui | S/M |

### Navigation et focus

| # | Problème | Où | Correctif | Effort |
|---|---|---|---|---|
| 1.29 | **Ⓑ depuis l'Accueil quitte l'app sans prévenir** (vérifié) | `Views/ShellPage.xaml.cs:383-394` | « Appuie encore sur Ⓑ pour quitter » (2 s) | S |
| 1.30 | **L'intro ne se passe pas et se rejoue à chaque lancement** : ≈ 3,8 s minimum, jusqu'à ≈ 9,8 s ; Ⓑ est avalé ; au 1er lancement elle s'intercale entre la langue et la bienvenue | `Views/IntroView.xaml.cs:170-217`, `Views/ShellPage.xaml.cs:364` | Ⓐ/Ⓑ passent à la sortie ; version longue au 1er lancement seulement, ~1,2 s ensuite | S/M |
| 1.31 | **Focus mal restauré en revenant sur l'Accueil** (après une fiche ou une lecture) : les rangées sont reconstruites (`ItemsSource` remplacé), on retombe sur une autre carte ou en haut ; revenir sur un onglet par le menu renvoie en haut de la grille | `UI/CardRow.xaml.cs:40-46`, `Views/TvPage.cs:25-51` | mémoriser (rangée, Id) ; ne pas remplacer `ItemsSource` si les Id sont identiques ; restaurer le dernier focus de la page | M |
| 1.32 | `Resuming` traité hors du fil de l'interface (doc Microsoft) → risque de plantage à la reprise d'une chaîne | `App.xaml.cs:24` | passer par `CoreApplication.MainView.CoreWindow.Dispatcher.RunAsync` | S |
| 1.33 | Filets de sécurité : gestionnaire d'erreurs lui-même non protégé, pas d'`UnobservedTaskException`, rien ne redonne le focus s'il est perdu | `App.xaml.cs:119-125` | try/catch, `UnobservedTaskException`, re-focus si `GetFocusedElement() == null` | S |

### Sécurité

| # | Problème | Où | Correctif | Effort |
|---|---|---|---|---|
| 1.34 | **Le certificat de signature (.pfx) et son mot de passe « fluxtv » sont dans le dépôt public** (branche `xbox`) ; son sujet est l'éditeur Store (CN=05FD659D…), valable jusqu'en 2036. Quiconque l'a peut signer des paquets « FluxTV » que les PC ayant installé `FluxTV-certificat.cer` accepteront | `Signature/FluxTV-test.pfx`, `FluxTV.Xbox.csproj:25-27` | générer un nouveau certificat, le mettre dans un secret GitHub, retirer du dépôt (il reste dans l'historique : d'où la rotation) | S |
| 1.35 | Identifiants écrits **en clair** si le coffre-fort Windows échoue (URL M3U longue…), alors que l'app promet « chiffrés » ; la source est même supprimée avant l'écriture | `Services/Stores.cs:163-177` | chiffrer le repli avec `DataProtectionProvider("LOCAL=user")` ; écrire avant de supprimer | S |
| 1.36 | Lien téléphone : compteur d'erreurs global (n'importe quel appareil peut fermer la page), connexions simultanées non plafonnées | `Core/PhoneLink.cs:156, 250-277` | compter par adresse distante ; plafond ~8 connexions | S |

---

## 2. Visuel (revue des 45 captures : note 7/10)

Points forts : charte très cohérente, focus blanc très visible, FR/EN sans débordement, QR code géant bien pensé.

| # | Problème | Où | Correctif | Effort |
|---|---|---|---|---|
| 2.1 | **Bandeau de l'Accueil : grosse tache brune floue** (affiche verticale étirée en fond à 40 %), la première chose qu'on voit | `Views/HomePage.xaml.cs:230-236` | pas d'affiche en fond si elle est verticale ; dégradé d'accent ; ou image de fond du film (`backdrop_path`) | M |
| 2.2 | **Menu latéral ouvert : les libellés recouvrent le contenu** (« Films » sur « Voir la fiche », « Accueil » coupe le titre) | `Views/ShellPage.xaml:105, 26-34`, `UI/Theme.xaml:65-69` | voile de 460 epx, dégradé plus opaque, contenu à 30 % pendant l'ouverture | S |
| 2.3 | **Textes secondaires trop petits pour 3 m** (18 à 26 px en 1080p) ; échelle de texte de la Xbox désactivée | `UI/Theme.xaml:117,148-180,699`, `UI/Hint.cs:22,41`, `Views/PlayerView.xaml:106` | Eyebrow 11→12, CardTitle 13→15, CardSub/Faint 12→13, Dim/Label 14→15, badges 9→11, aides 12→14 | M |
| 2.4 | **Bouton du thème Or illisible** : blanc sur or = 2,6:1, et ce sont les utilisateurs qui ont payé qui le voient | `UI/Accent.cs:29` | dégradé #B45309 → #92400E (5 à 7:1) ou texte sombre | S |
| 2.5 | Fiche film : résumé lavande sur le soleil orange de l'image de fond ≈ 3,6:1 ; lecteur : « 2008 » / sous-titre sur image claire ≈ 2,8:1 | `UI/Theme.xaml:51-55`, `Views/PlayerView.xaml:65-87` | voiles plus couvrants (valeurs dans le rapport visuel) | S |
| 2.6 | Page en cours du menu signalée seulement par la teinte de l'icône (contraste 1,17:1, invisible à 3 m) | `Views/ShellPage.xaml.cs:266-270`, `UI/Theme.xaml:389-441` | barre d'accent 4×22 epx ou icône active en blanc | S |
| 2.7 | **« ➡ » affiché en emoji (carré bleu)** dans l'aide manette des réglages ; l'aide oublie LT/RT, Ⓨ favori | `Views/SettingsPage.xaml:148` | flèches ← → ↑ ↓ ou glyphes MDL2 ; compléter l'aide | S |
| 2.8 | Focus incohérent : liseré lavande sur la recherche, rectangle système carré (doré en thème Or) sur les interrupteurs ; liseré des pastilles de saison qui dépasse | `UI/Theme.xaml:85, 627-656` | anneau blanc partout ; réglages en lignes-boutons avec interrupteur à droite | M |
| 2.9 | Zone de sécurité télé : aides du Direct à 42 px du bas (min 54) ; anneau des cartes qui dépasse en bas ; pastille du menu à 40 epx | `Views/LivePage.xaml:9`, `Views/PlayerView.xaml:92,180`, `UI/CardRow.xaml:19`, `Views/ShellPage.xaml:116` | marges 22→32, `TvScroll.Margins="24,62,72,44"` | S |
| 2.10 | Troncatures : catégories coupées (« Demo · Open movi… ») dans 186 epx, titres d'affiche sur 1 ligne (~14 caractères), résumés d'épisode coupés en plein mot ; rien pour lire un résumé long | `Views/CatalogView.xaml:14`, `Views/LivePage.xaml:16`, `UI/Theme.xaml:702,730,738,789` | colonne 220, 2 lignes max, en-tête « élément focalisé » dans les grilles, Ⓧ « Lire la suite » | S/M |
| 2.11 | Logos de chaînes minuscules (46×28 epx utiles) : illisibles | `UI/Theme.xaml:748-757` | cadre 84×50 | S |
| 2.12 | Aides manette placées différemment sur chaque écran, absentes sur l'Accueil et la fiche film | `Views/CatalogView.xaml:26`, `Views/SeriesDetailPage.xaml:135` | une barre unique en bas à gauche partout | M |
| 2.13 | Accueil en erreur : seulement « Réessayer », panneau placé tout en bas (hors écran si des rangées sont affichées), pas de « Changer de source » | `Views/HomePage.xaml:65-79` | panneau sous l'en-tête + bouton « Changer de source » + icône | S |
| 2.14 | Liste des chaînes du lecteur : la chaîne en cours n'est pas signalée ; le programme en cours ne s'affiche jamais avec un vrai guide | `UI/Theme.xaml:745`, `Views/PlayerView.xaml.cs:595-598` | propriété `IsPlaying` ; mettre à jour les lignes dans `OnProgrammes` | S |
| 2.15 | Espacement des cartes focalisées : ~4 px entre l'anneau et la voisine | `UI/Theme.xaml:496,546,521-572` | marges 14→22 ou zoom 1,07→1,05 | S |
| 2.16 | Bandeau « En direct » : logo de chaîne grisé par le voile ; « Voir la fiche » avec l'icône Lecture | `Views/HomePage.xaml.cs:272-274`, `Views/HomePage.xaml:47` | logo au-dessus du voile ; icône Info (E946) | S |
| 2.17 | Intro : ondes qui traversent « LECTEUR IPTV » en boucle ; éclair lavande à 70 % plein écran à la sortie (éblouissant dans le noir) ; « MADE BY KEVIN G » non traduit | `Views/IntroView.xaml.cs:202, 414-430`, `Views/IntroView.xaml:146` | onde 0,45→0,2, éclair 0,7→0,35 | S |
| 2.18 | Typographie : mots seuls en fin de ligne (« Player », « téléphone »), apostrophes droites et courbes mélangées, espaces insécables manquantes | `Views/SetupPage.xaml:33,147`, `Views/LanguagePage.xaml:29`, nombreux `Tr.T` | `&#160;`, remplacer ' par ’ | S |
| 2.19 | Détails : fiche série (« Saison 1 » collé aux boutons, affiche plus petite que la fiche film), largeur des réglages qui saute selon la langue, crédits collés au bas, choix de langue signalé par une coche de 12 epx, fond noir uni sur l'écran de langue, 7 rayons de coins différents | voir rapport visuel | harmoniser | S |
| 2.20 | **Captures du Store peu vendeuses** : grille de 2 films, recherche à 1 résultat, 3 chaînes et moitié d'écran vide, l'écran d'intro parmi les 10, FR et EN pas dans le même état, « Démo · » partout, légendes au « vous » alors que l'app tutoie | `captures/store`, `Core/Demo.cs` | enrichir la démo (≈ 12 films libres Blender : Sintel, Elephants Dream, Spring, Agent 327, Sprite Fright…, 8-10 chaînes, 4-6 catégories), remettre l'historique à zéro avant les captures | L |

---

## 3. Fonctions à ajouter (classées valeur / effort)

| # | Fonction | Détail | Effort |
|---|---|---|---|
| 3.1 | **Retour à la chaîne précédente** + saisie du numéro de chaîne | touche Vue ⧉ (ou appui long Ⓑ) ; chiffres de la télécommande → « Ch. 12_ » | S |
| 3.2 | **Démarrer sur la dernière chaîne regardée** (réglage) | `LastLiveId` existe déjà | S |
| 3.3 | **Langues audio et sous-titres préférées, mémorisées** | aujourd'hui tout revient par défaut à chaque épisode | M |
| 3.4 | **Carte « Épisode suivant » dès le générique** (95 % ou fin −40 s), « Lire maintenant / Regarder le générique » ; carte sans compte à rebours si l'enchaînement est désactivé | | M |
| 3.5 | **Guide TV et replay** : étape 1, Ⓧ sur une chaîne → programme du jour, programmes passés rejouables (badge ↺) ; bouton « Depuis le début » en direct ; étape 2, grille chaînes × heures | le cœur sait déjà le faire : `TimeshiftUrl`, `ArchiveDays`, `FullProgrammesAsync`, jamais appelés | M puis L |
| 3.6 | **Contrôle parental à code** (4 chiffres) + **masquer / réordonner les catégories** (préfixes pays « FR| ») + favoris réordonnables | aujourd'hui un enfant désactive le filtre en un appui | M |
| 3.7 | Avance/recul groupés : maintenir ⬅➡ déplace une cible affichée (« → 1:02:30 ») et ne lance qu'**un** saut à la fin (aujourd'hui une requête par répétition) | `Views/PlayerView.xaml.cs:651-672` | M |
| 3.8 | Reprise qui démarre directement à la bonne position (aujourd'hui on voit le début puis un saut) | `new MediaPlaybackItem(source, start)` | S |
| 3.9 | Fréquence de la télé : changer **avant** de lancer la lecture, réglage séparé (désactivé) pour le direct, restaurer si on quitte pendant le changement | `Services/DisplayRate.cs` | S/M |
| 3.10 | « Retour au direct » après une pause en direct ; résumé du programme dans les commandes du direct | | S |
| 3.11 | Saisie de la source : « Afficher le mot de passe », Entrée = champ suivant, erreur effacée en tapant, **bouton Annuler** pendant la connexion (jusqu'à 2 min aujourd'hui) | `Views/SetupPage.xaml(.cs)` | S/M |
| 3.12 | Infos d'abonnement complètes : identifiant, « 1 connexion utilisée sur 2 », expiration « dans 5 j », bouton « Vérifier le compte » | `ActiveConnections` déjà lu | S |
| 3.13 | Rafraîchir en arrière-plan au retour de veille (> 12 h) et afficher le cache périmé tout de suite au lieu de bloquer le lancement | | M |
| 3.14 | Recherche : tri par pertinence (exact > début > mot), « 60+ », dernières recherches | `Views/SearchPage.xaml.cs` | S |
| 3.15 | Minuterie de mise en veille (30/60/90 min, fin du programme) | | S/M |
| 3.16 | Parité iOS : effacer l'historique/reprises/favoris, mémoire tampon du direct (`DesiredLiveOffset`), tri « Ordre du fournisseur » (et tri mémorisé), catégorie « Récentes » au Direct, « Lire depuis le début » sur un épisode, « Saison vue » | | S chacun |
| 3.17 | Plusieurs sources (liste « Mes sources ») | une seule entrée de coffre-fort aujourd'hui | L |
| 3.18 | Accessibilité : noms pour le Narrateur (`AutomationProperties`, `ToString()` des éléments de liste), annonce des toasts, mode contraste élevé | 0 occurrence aujourd'hui | M |
| 3.19 | Pistes audio plus lisibles (« Français · Dolby Digital 5.1 », noms de langue complets) ; format d'image mémorisé | | S |
| 3.20 | Fiche film : Ⓨ favori (sans effet aujourd'hui), bande-annonce | `MovieInfo.Trailer` lu mais jamais affiché | S |
| 3.21 | Moteur de secours (FFmpegInteropX / LibVLC) pour les formats refusés par le lecteur Windows (iOS lit tout avec VLC) | à décider après relevé des formats qui échouent | L |
| 3.22 | Son en arrière-plan (radios), transfert des favoris entre appareils par le téléphone, avis de nouvelle version pour la copie Mode développeur | | M |

---

## 4. Microsoft Store et certification

| # | Point | Où | Proposition | Effort |
|---|---|---|---|---|
| 4.1 | **« Depuis mon téléphone » (nouveauté phare de la 1.4, 1er choix, capture n°3) jamais testé sur une console en mode Retail** : si celle-ci bloque les connexions entrantes du réseau local, le testeur constate une fonction annoncée qui ne marche pas | `Store/Guide-Soumission.md:461-465` | soumission privée / vol de paquet pour tester sur console Retail ; à défaut retirer la mise en avant | S |
| 4.2 | La démo (seul parcours sans compte pour le testeur) dépend de 3 serveurs tiers | `Core/Demo.cs:29-41` | un court clip MP4 embarqué en secours ; vérifier les URL avant chaque soumission | S |
| 4.3 | Aucun avertissement « l'app ne fournit aucun contenu » sur l'écran de configuration (seulement dans À propos) | `Views/SetupPage.xaml:35-39` | une ligne sous le titre | S |
| 4.4 | `Windows.Universal` = aussi publiable sur PC, alors que tout parle de « console » et de boutons A/B/Y | `Package.appxmanifest:20` | Xbox seulement, ou textes adaptés à `Device.IsXbox` + touches clavier dans les notes | S |
| 4.5 | Le « PASS » du kit de certification porte sur le paquet de test, sur Windows Server : il ne couvre ni la Xbox ni le paquet Store | `ci-xbox/wack` | check-list Xbox dans le guide + essai sur console | S |
| 4.6 | Les arguments `test:*` (dont `test:home-or` = thème Or sans achat) restent actifs dans la version Store | `App.xaml.cs:39-49` | ignorer si `SignatureKind == Store` | S |
| 4.7 | Pas de symboles dans le .msixupload (plantages illisibles dans l'Espace partenaires) ; 3 numéros de version divergents (1.1 / 1.4.0.0 / « 1.4 ») ; tuile large « FluxTV » au lieu de « FluxTV Player » ; « pour Xbox » affiché aussi sur PC | `store.ps1`, `Properties/AssemblyInfo.cs`, `Core/Version.cs`, `Assets/Wide310x150Logo*` | `/p:AppxSymbolPackageEnabled=true` ; `Package.Current.Id.Version` ; régénérer la tuile | S |
| 4.8 | Invitation à noter : le focus est d'emblée sur « Noter » 900 ms après la fin d'une vidéo (note par accident) ; formulation « Si oui… » qui filtre les avis | `Views/ShellPage.xaml.cs:454-476`, `Views/ShellPage.xaml:177` | boutons inactifs 700 ms ou focus sur « Non merci » ; formulation neutre | S |

Vérifié conforme : capacités minimales et toutes utilisées, aucun avertissement de compilation, .NET Native
sans réflexion risquée, pas de pointeur, Ⓑ hiérarchique, sauvegarde à la suspension et toutes les 15 s,
`DisplayRequest`, achat « Pack Soutien » restauré automatiquement, invitation à noter unique, politique de
confidentialité FR/EN en ligne, aucun identifiant dans le journal ni dans le cloud.

---

## 5. Tests du cœur à ajouter (41 verts, mais aucun sur ces cas)

Page HTML 200 / JSON tronqué sur l'API Xtream · élément invalide au milieu d'une liste · `ClearCache` puis
guide · XMLTV sans `stop` · XMLTV windows-1252 · M3U Latin-1 · bibliothèque tronquée / `.tmp` seul ·
60 zaps puis « Continuer » · épisode suivant avec saison 0 · identifiants avec jeton · téléchargement lent
mais continu · deux fournisseurs avec la même bibliothèque · budget mémoire 200 000 films / guide 400 Mo.

## 6. Corrections déjà faites sur iOS à reporter sur Xbox

- `xmltvTask` remis à zéro après chaque chargement (cause du 1.4) ;
- découpage JSON objet par objet, élément cassé sauté, sans copie UTF-16 de toute la réponse (1.10, 1.11) ;
- délai d'inactivité 30 s + plafond 300 s, erreurs reconnues par code dont « hors ligne » (1.6) ;
- écritures disque atomiques (`.atomic`) pour le cache et la bibliothèque (1.1, 1.11).

Inversement, à porter sur Apple TV : ajout de la source par QR code, adaptation de la fréquence de la télé.

## 7. Points forts à garder

- Coquille télé propre (pas de pointeur, marges 48×27, Ⓑ hiérarchique, focus restauré dans la plupart des cas,
  listes virtualisées), lecteur au cycle de vie soigné (génération anti-réponses périmées, `Close()` complet).
- Playlist et guide téléchargés en `.part`, vérifiés avant de remplacer le cache, secours hors ligne.
- Lien téléphone bien borné (code aléatoire, 15 min, 30 essais, réseau local, contenus échappés).
- CI exemplaire : build .NET Native, installation, 41 tests, WACK, captures FR/EN, paquet Store contrôlé.
