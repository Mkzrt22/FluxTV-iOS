# FluxTV Player pour Xbox — mémoire du projet (lue automatiquement par Claude Code)

> Vue d'ensemble de TOUT FluxTV (site, Android, FluxTV Home, iPhone, Apple TV, Xbox, PC) :
> `Documentation/FluxTV-Projet.md` (copie du `CLAUDE.md` de la branche `main`, à garder identique).

Le propriétaire (Kevin, « Kevin22 » sur le Store) parle français et n'est pas développeur : réponds en
français, simplement, sans jargon, et va au bout des tâches. Il travaille avec plusieurs comptes Claude en
parallèle : respecte toujours la liste de fichiers qu'on te confie et ne touche pas au reste.

## Le produit
- Lecteur IPTV (comptes Xtream, playlists M3U + guide XMLTV, mode Démonstration), piloté à la manette, en
  français, en anglais et, depuis la 1.6, en portugais du Brésil (1er pays). **Il ne fournit aucun contenu.** Même produit sur Android, iPhone/Apple TV
  (branche `main` du même dépôt : n'y touche pas) et site (branche `pages`).
- App UWP, C# 9 / XAML, .NET Native, Windows 10 1809 (17763) minimum, x64. Identité Store
  `Kevin22.FluxTVPlayer`, éditeur `CN=05FD659D-6D1F-4B5B-ADB5-C9C3AED73597`. Version **1.7.1.0**
  (`Package.appxmanifest` + `Core/Version.cs`).
- Design : nuit profonde, indigo/violet, polices Sora (titres) et Manrope (texte), anneau de focus blanc,
  thème Or optionnel (Pack Soutien, achat intégré).

## Branches et CI
- Travail sur **`xbox`**. Chaque envoi sur `xbox` lance `.github/workflows/xbox.yml` (serveur Windows) :
  compilation .NET Native, installation, captures d'écran FR/EN/PT, kit de certification (WACK), copie perso,
  tests du cœur, paquet Store. Résultats publiés sur la branche **`ci-xbox`** (`resultat.txt`, `tests.log`,
  `wack/`, `captures/*.jpg`, `store/`) et la release `xbox-test`. Un nouvel envoi annule le build en cours.
- Une session qui travaille en parallèle envoie sur SA branche (`xbox-…`), jamais sur `xbox` ; la session
  coordinatrice fusionne, vérifie, puis envoie sur `xbox`. Une branche de travail peut lancer la CI elle-même
  (« Run workflow », `workflow_dispatch`) : les résultats remplacent alors ceux de `ci-xbox` et de `xbox-test`.
- Signature : jamais de clé dans le dépôt. `.github/certificat.ps1` prend les secrets `XBOX_PFX_BASE64` /
  `XBOX_PFX_PASSWORD`, sinon fabrique un certificat temporaire.

## Vérifier sans Windows (obligatoire avant tout envoi)
```
apt-get install -y dotnet-sdk-8.0                 # si besoin
bash Outils/verification/verifier.sh              # XAML, {StaticResource}, x:Name, Click="On…", x:Bind, tout le C#
cd Tests && dotnet run -c Release && rm -rf bin obj   # tests du cœur (127 à ce jour)
```
Le contrôle ne voit pas une propriété XAML inexistante : relis chaque attribut ajouté. Ensuite, regarde les
captures de `ci-xbox` (`git fetch origin ci-xbox && git archive origin/ci-xbox | tar -x -C dossier`).

## Organisation du code
- `Core/` : cœur sans UWP (compilé aussi par les tests .NET 8 → API .NET Standard 2.0 seulement) :
  `Repository` (cache disque atomique, listes périmées rendues tout de suite + `ListsUpdated`, annulation,
  `RequestRefresh`, guide `GuideAsync`, replay `CanReplay`/`ReplayItem`), `Http` (délai d'inactivité 30 s),
  `Json` (lecture élément par élément), `Xtream`, `M3U`, `XmlTv`, `Library` (favoris, reprises, historique
  20 chaînes / 60 contenus, « épisode suivant », écriture atomique + `.bak`), `Text` (noms nettoyés,
  `SearchRank`), `Languages`, `Parental` (`ParentalPin` PBKDF2, `HiddenCategories`), `Demo` (12 films libres
  Blender, 2 séries, 10 chaînes, mire hors ligne `Assets/Demo/DemoMire.mp4`), `PhoneLink` (source envoyée
  depuis le téléphone par QR code). Depuis la 1.7 : `Catchup` (replay M3U), `GuideDays` (guide sur plusieurs jours), `Reminders`,
  `Countries` et `Choices` (« Mes pays et catégories »), `Backup` (sauvegarde, même format qu'Android), `FormatFallback` (chaînes
  relues par FFmpeg), `MediaInfo` (infos techniques), `Assistance`, `Ambience`.
- `Services/` : `AppState` (état global, lecture `Play…`/`PlayReplay`, filtres adultes + catégories masquées
  `Visible`/`IsHidden`), `Stores` (réglages `SettingsStore`, bibliothèque, source chiffrée), `Support`
  (Pack Soutien), `Rating`, `DisplayRate` (fréquence HDMI), `PhoneLinkServer`, `Notices` (rappels).
- `UI/` : `Theme.xaml` (styles, modèles avec `x:Bind`/`x:Phase`), `Items.cs`, `CardRow`, `RemoteImage`,
  `Hint` (aides manette), `PinPad` (code parental), `Tv.cs` (touches, focus, `TvScroll`), `Modal` (panneaux par-dessus l'écran : `Reader`, `ProgrammeSheet`,
  `ChoicesPanel`, `BackupScreen`, `AssistanceScreen`, `AmbientScreen`, `DayGuide`, `PhoneScreen`).
- `Views/` : `ShellPage` (menu latéral, navigation, écrans de test `StartTest` « test:… » utilisés par la CI),
  `HomePage`, `LivePage`, `GuidePage`, `CatalogView` (Films/Séries), fiches, `SearchPage`, `SettingsPage`,
  `SetupPage`, `PlayerView`, `IntroView`, `LanguagePage`. Le csproj inclut tous les `*.cs`/`*.xaml` de ces
  dossiers automatiquement.
- `Outils/demo/` : scripts qui fabriquent les images et la mire de la démo. `Outils/store/slogan_langue.py` : affiche
  et illustration Xbox du Store avec le slogan dans une autre langue (`Store/Images/*-pt.png`).
- `LISEZMOI.txt` : notice d'installation et touches de la manette (à tenir à jour). `Store/` : guide de
  soumission, notes de certification, confidentialité. `Documentation/Audit-Xbox-1.4.md` : audit complet de
  départ (tous les problèmes trouvés et les idées).

## Règles de qualité (télé, manette)
- Textes visibles toujours bilingues : `Tr.T("français", "English")` ou `{ui:T Fr='…', En='…'}` ; tutoiement ;
  apostrophe ’ ; espace insécable avant « : ; ! ? » et dans « » ; textes courts.
- Portugais du Brésil (1.6) : chaque texte français a sa traduction dans la table `Core/Portugues.cs` (clé =
  texte français exact ; « você », guillemets “ ”, pas d'espace avant « : ; ! ? »). Un texte construit avec un
  nombre, un nom ou une date s'écrit `Tr.T(fr, en, pt)`. Le test `TestPortugueseComplete` relit tout le C# et le
  XAML : il échoue si une phrase n'a pas de portugais ou si une entrée de la table ne sert plus. Glossaire et
  choix de mots : en tête de `Core/Portugues.cs`. Images de la démo qui portent du texte : variantes `…Pt.png`
  (`Outils/demo`).
- Zone de sécurité télé : 48 epx sur les côtés, 27 epx en haut et en bas (1 epx = 2 px en 1080p). Barre
  d'aides manette en bas à gauche (`ui:Hint`) qui suit le focus ; les zones qui défilent s'arrêtent 58 epx
  au-dessus du bas (jamais de texte sous les aides), avec un léger fondu.
- Focus toujours visible, jamais sur un élément masqué, restauré au retour ; Ⓑ remonte d'un niveau, deux
  fois sur l'accueil pour quitter ; Ⓨ = favori ; ☰ = actions (retirer, masquer, déplacer) ou catégories
  (guide TV, liste des chaînes du lecteur) ; Ⓧ = programme
  ou « depuis le début ».
- Tailles minimales : texte secondaire 13 epx, courant 15 ; contrastes forts (thème Or compris).
- Tout ce qui est asynchrone revient sur le fil de l'interface et vérifie que la source/page est toujours
  la même ; une annulation (`OperationCanceledException`) n'affiche jamais d'erreur.
- Rien de sensible dans le journal (adresses masquées), mot de passe et code parental jamais en clair.
- Commentaires en français ; commits en français dans le style de l'historique
  (« Xbox 1.5 - lot N : … », « Xbox 1.6 : … »).

## Où en est le travail (décembre 2026)
Audit de la 1.4 puis 5 lots, tous envoyés et validés par la CI :
1. Fiabilité (données jamais perdues, zapping propre, reconnexions, parcours sans piège, sécurité).
2. Visuel (lisible à 3 m, menu, aides manette, contrastes, zone de sécurité).
3. Confort (chaîne précédente, numéros, langues mémorisées, épisode suivant, minuterie, recherche,
   réglages, listes à jour en arrière-plan, Narrateur).
4. Grandes fonctions (guide TV en grille, programme du jour, replay, contrôle parental, catégories
   masquées, démo enrichie et captures Store).
5. Version 1.5.1 (lot 5, 3 décembre, branche `claude/quirky-pascal-kp3lf0`) : films et épisodes lus par FFmpeg
   (FFmpegInteropX, LGPL, bibliothèques séparées ; lecteur de la console en secours), manette toujours active
   pendant la lecture (touches rattrapées par la fenêtre si le focus se perd), textes du Store et notes de
   certification à jour (adresses getfluxtv.com).
La 1.5 a été soumise au Store le 2 décembre 2026, puis la 1.5.1 (vue dans l'Espace partenaires par le propriétaire le
16 décembre 2026).

**1.6 (décembre 2026, en ligne sur le Microsoft Store depuis le 21 décembre 2026)** : toute la 1.5.1, plus
toute l'app en portugais du Brésil (choix de la langue à 3 boutons, dates, noms des langues audio, page du
téléphone, démo et ses images, captures Store `*-pt`), noms des listes brésiliennes nettoyés (préfixes
BR/BRASIL/PT-BR, rubriques CANAIS/FILMES, étiquettes DUB/LEG/DUAL), correction de la pause des films (défaut
signalé le 14 décembre : une pause tient jusqu'à Lecture, même si le serveur coupe la connexion ; Ⓐ ne relance
plus la lecture au relâchement). Fiche du Store en portugais et nouveautés FR/EN/PT : `Store/Fiche-Store-Bresil.md`.
Le film MKV d'essai de la CI (Sintel, écrans `play-mkv…`) vient de l'Internet Archive (copie identique) :
download.blender.org ne le propose plus qu'en zip.

**1.7 (décembre 2026, pas encore soumise au Store, contient la 1.6.1 jamais envoyée)** : replay des playlists M3U et sur plusieurs jours,
programme d'une chaîne jour par jour, rappels, « Mes pays et catégories », sauvegarde (téléphone, ou fichier sur PC), taille et fond
des sous-titres, vitesse, infos techniques, chaînes lues par FFmpeg en secours, écran de la radio, assistance, écran d'ambiance.
Envoi : `Store/Guide-Soumission.md`, section 1.7, après l'essai du propriétaire sur sa console.

**1.7.1 (30 décembre 2026, branche `xbox-pause-manette`, remplace la 1.7.0 jamais soumise)** : pause signalée impossible par le
propriétaire sur sa console avec la 1.7.0. Clic sur l'image = Ⓐ ; répétition de Ⓐ reconnue par le lecteur ; premiers appuis,
ouverture et contexte des erreurs notés au journal. Confirmé par le propriétaire sur sa console avec la 1.7.1 (pause et reprise ;
le journal note Ⓐ sous le nom « Space », la touche convertie par le système : `e.Key`, pas `e.OriginalKey`). Cause la plus
probable, non prouvée : `RequiresPointerMode` posé seulement dans App.xaml laissait un curseur ; il est maintenant aussi dans le
constructeur. À surveiller : deux erreurs imprévues sans origine connue dans le paquet d'essai 1.7.0.1, aucune vue en 1.7.1.

Restes possibles (non faits ; pas de « plusieurs sources », le propriétaire n'en veut pas) : User-Agent pour les flux non HLS,
contraste élevé, son en arrière-plan, test sur une vraie console Retail du lien téléphone avant soumission au Store, captures 4K,
texte portugais sur la mire de la démo (`Assets/Demo/DemoMire.mp4`, en français et en anglais seulement).
