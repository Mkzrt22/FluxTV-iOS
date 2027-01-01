# FluxTV — mémoire de TOUT le projet (lue automatiquement par Claude Code)

Le propriétaire (Kevin, « Kevin G » / « Kevin22 » sur le Microsoft Store) parle français et n'est pas
développeur : réponds en français, simplement, et va au bout des tâches. Il travaille avec plusieurs comptes
Claude : ce fichier est la mémoire commune. Mets-le à jour (et pousse-le) quand tu apprends ou changes
quelque chose d'important. Contact public : fluxtv.support@gmail.com.

## Le produit
**FluxTV** : lecteur IPTV gratuit, sans pub, sans compte FluxTV, sans aucune collecte. Il **ne fournit aucun
contenu** : l'utilisateur ajoute son compte **Xtream**, une **playlist M3U** (+ guide **XMLTV**), ou essaie le
**mode Démonstration** (films libres de la Blender Foundation, mires publiques). Fonctions communes : direct
avec programme en cours/suivant, guide, replay (Xtream), films et séries avec reprise à la minute, épisode
suivant, favoris, recherche, audio/sous-titres, noms IPTV nettoyés (« FR| TF1 FHD » → « TF1 » + badge FHD),
ajout de la source depuis le téléphone par QR code, français, anglais et portugais du Brésil (langue demandée au 1er lancement).
Design commun : nuit profonde, indigo et violet, polices **Sora** (titres) et **Manrope** (texte), interface
« 10 pieds » pilotée à la manette / télécommande.

## Les plateformes et où elles vivent
Dépôt GitHub principal : **Mkzrt22/FluxTV-iOS** (public). Branches :

| Branche | Contenu |
|---|---|
| `main` | **iPhone, iPad, Apple TV** (Swift/SwiftUI, moteur VLCKit) — version **1.3** |
| `xbox` | **Xbox et PC Windows** (une seule app UWP C#/XAML, « FluxTV Player ») — version **1.6** ; la **1.7** est prête sur `claude/dreamy-galileo-njn67n` |
| `pages` | **site internet** (GitHub Pages) + fichiers à télécharger (APK, IPA) + JSON de mise à jour Android |
| `appstore` | copie de `main` pour l'envoi App Store |
| `ci`, `ci-appstore`, `ci-simulateurs`, `simulateur` | résultats des compilations iOS (journaux, captures) |
| `ci-xbox` | résultats de la compilation Xbox (résumé, captures d'écran, kit de certification, paquet Store) |

Autres dépôts : **Mkzrt22/mkzrt22.github.io** = adresses courtes (`/apk`, `/tiktok`, `/support`, `/soutenir`,
`/qr`…, statistiques par réseau `?s=…`, `soutenir/dons.json` = moyens de don affichés en QR par l'app Android).

**Android (Android TV, Google TV, Fire TV, téléphones et tablettes 7.1+) et FluxTV Home** : le code source est
dans le dépôt **privé Mkzrt22/FluxTV-Android** (depuis le 1er décembre 2026), avec les **sources du site**
(`site/`) et les outils de publication : lis son `CLAUDE.md`. Les secrets (clé de signature, compte perso) n'y
sont pas : le propriétaire les garde à part. En bref :
- version **8.5.0** (versionCode 49, publiée le 15 décembre 2026 : lot 4 tours A et B, et correction de l'accueil
  de la 8.4.0 dont les tuiles ne s'ouvraient plus ; la 8.4.1, versionCode 48, n'a jamais été publiée) ; APK publics
  `pages:fluxtv.apk` (≈ 4,4 Mo, aussi `apk/fluxtv-49.apk`) et `pages:fluxtv-home.apk` (assistant 1.4) ;
  installation par l'appli Downloader avec le **code 1373510** (raccourci AFTVnews créé le 2 décembre 2026,
  vers `mkzrt22.github.io/apk`) ou l'adresse courte `mkzrt22.github.io/apk` ;
- mise à jour automatique : `pages:maj/update-publique.json` (`versionCode`, `versionName`, `apkUrl`,
  `sha256`, `notes`, `notes_en`, `force`) — à mettre à jour à chaque nouvel APK (empreinte SHA-256 exacte) ;
- **FluxTV Home** remplace l'écran d'accueil de la box : télé en fond sans le son, films/séries, « Continuer à
  regarder », applis de la box, numéro de chaîne à la télécommande, mode ambiance après 4 min ; il existe aussi
  un **Assistant FluxTV Home** (Fire TV, Google TV) pour l'installer ;
- particularités Android : téléchargement de films/épisodes hors ligne, compte intégré possible dans une APK
  privée, QR codes de dons ; « bientôt sur Google Play ».
- **mise à niveau des cinq apps** (23 au 25 décembre 2026) : tout est dans `Documentation/Audit-Complet-2026-12.md` (niveaux avant et
  après, ce qui manque encore, comment publier). Version prête : **8.6.0** (versionCode 51), branche `mise-a-niveau`, à fabriquer sur
  le PC du propriétaire (`Documentation/Publier-8.6.md`). **Décisions du propriétaire le 25 décembre** : présentation verticale sur
  téléphone Android (F26) et Pack Soutien sur iPhone acceptés ; rubriques de FluxTV Home gardées juste sous les chaînes ;
- **avant cela** : branche `android-lots` du dépôt Android. Faits : lots 1 à 3 des audits 8.3 et 8.4, vague 1
  de corrections de l'audit 8.4, lot 4 tour A (guide en grille, noms nettoyés, contrôle parental, « Mes pays et
  catégories », démo enrichie), et **lot 4 tour B le 13 décembre, publié dans la 8.5.0** (catégories dans le lecteur,
  sous-titres réglables, image dans l'image, autre lecteur, saison entière, emplacement des téléchargements, TEL-1,
  replay des playlists, rappels, recherche à la voix). **Pas de « plusieurs sources » : le propriétaire n'en veut pas.** Toute
  nouvelle version se publie seulement avec son accord (signature sur son PC). Tout est noté dans
  `Documentation/Reprise-Android.md` ; audit : `Documentation/Audit-Android-8.4-app.md`. Toujours pousser au fur et
  à mesure, et pas plus de 3 assistants à la fois (12 en parallèle épuisent la limite de 5 h en quelques minutes).
- L'audit demandé dans `Documentation/Prompt-Audit-Complet-GPT.md` (15 décembre 2026) est fait : c'est la mise à niveau
  ci-dessus. Le défaut Xbox « pas de pause sur les films » est corrigé depuis la 1.6.
Si on te demande de travailler sur Android ou sur le site : ajoute Mkzrt22/FluxTV-Android à la session
(outil add_repo) ou demande-le au propriétaire.

**PC Windows** : c'est la même app que Xbox (famille `Windows.Universal`), au clavier/souris/manette, publiée
sur le Microsoft Store (« Signée par Microsoft »).

## Site internet (branche `pages`, **https://getfluxtv.com/** depuis le 2 décembre 2026)
Sources : `site/` du dépôt Mkzrt22/FluxTV-Android (`site/construire-site.sh` reconstruit `pages`) ; une page
changée directement sur `pages` doit y être reportée, sinon la construction suivante l'efface.
Pages : accueil (FR) et `en/`, `assistance/` + `en/help/`, `confidentialite/` + `en/privacy/`,
`mentions-legales/` + `en/legal/`, une page par appareil pour Google (`xbox/`, `pc/`, `android/`, `iphone/` +
`en/…`, depuis le 2 décembre 2026), `stats/` (compteur Abacus `abacus.jasoncameron.dev` ; total = somme des
plateformes), `maj/`. Contenu :
téléchargements par plateforme (Xbox et PC : Microsoft Store ; Android : APK 8.5.0 ; iPhone/iPad/Apple TV :
IPA 1.2 avec Sideloadly en attendant l'App Store), FluxTV Home, FAQ, dons (Ko-fi, Ethereum, Solana), réseaux
(TikTok, Instagram, YouTube). Toujours FR + EN. Les politiques de confidentialité des stores pointent ici :
les garder à jour quand une app change ce qu'elle contacte.
- **Domaines** (IONOS, renouvellement automatique, échéance 01/12/2027) : `getfluxtv.com` = le site (fichier
  `CNAME` de `pages`, 4 enregistrements A vers GitHub Pages, `www` en CNAME vers `mkzrt22.github.io`, MX Google
  à ne pas toucher) ; `getfluxtv.fr`, `.info`, `.store` redirigent vers `https://getfluxtv.com` (protection de
  la marque seulement). L'ancienne adresse `mkzrt22.github.io/FluxTV-iOS/…` redirige toute seule vers la même
  page ; les APK gardent `mkzrt22.github.io/FluxTV-iOS/maj` pour leurs mises à jour (l'app suit la
  redirection) ; les adresses courtes `mkzrt22.github.io/apk`, `/soutenir`, `/support` ne changent pas.
  Dans les pages : jamais de chemin `/FluxTV-iOS/…` (le site est à la racine du domaine).
- **Mesure** : chaque lien du site vers le Microsoft Store porte `?cid=` (`site-fr`, `site-en`, `site-xbox-fr`,
  `site-xbox-en`, `site-pc-fr`, `site-pc-en`) → Partner Center › Acquisitions, par ID de campagne. Plan pour
  plus d'installations et fiches Store en espagnol, portugais, italien, allemand : dossier `Croissance/` de la
  branche `claude/clever-galileo-jph900`.

## iPhone, iPad, Apple TV (branche `main`)
- Swift / SwiftUI, une seule app pour iOS et tvOS ; lecteur **VLC** (VLCKit) : MPEG-TS, HLS, MKV/AVI/MP4,
  AC3/E-AC3/DTS. Cœur testé à part : `cd Core && swift test`.
- Projet `project.yml` / `FluxTV.xcodeproj` ; `Preparer.command` (Mac : télécharge VLC, règle l'équipe),
  `Fabriquer-IPA.command`, `Ajouter-Compte.py` (copie perso avec compte intégré — à ne jamais partager).
- CI sur Mac GitHub (`.github/workflows/`) : `build.yml` (IPA non signées → branche `ci`, release
  « version-test »), `simulateurs.yml` (essais sur simulateurs), `appstore-preparation.yml` (captures, archive),
  `appstore-envoi.yml` (envoi App Store Connect : jamais automatique, lancé à la main avec `ENVOYER`, ou
  `VERIFIER` pour tester la clé ; clé d'API dans les secrets du dépôt).
- **1.3 (décembre 2026)** : favoris et reprises propres à chaque source avec copie de secours, guide TV en grille, programme du jour,
  replay, rappels, code parental, « Mes pays et catégories », sauvegarde, QR code sur Apple TV, portugais du Brésil. Parcours automatique
  des simulateurs : `.github/parcours/` et `simulateurs.yml`.
- `AppStore/` : fiche FR/EN/PT (`Fiche-App-Store.md`), notes pour Apple, mode d'emploi de l'envoi, captures,
  guide interactif (`Guide/guide.py`), confidentialité. README.md = mode d'emploi complet.

## Xbox et PC Windows (branche `xbox`)
Tout est détaillé dans `CLAUDE.md` et `Documentation/Audit-Xbox-1.4.md` de la branche `xbox`. En bref :
- UWP C# 9 / XAML, .NET Native, Windows 10 1809 (17763) min., identité `Kevin22.FluxTVPlayer`, éditeur
  `CN=05FD659D-6D1F-4B5B-ADB5-C9C3AED73597` ; installation directe en mode développeur (Device Portal) ou Store.
- Chaque envoi sur `xbox` → CI Windows (`.github/workflows/xbox.yml`) : compilation, installation, captures
  FR/EN/PT, kit de certification, tests du cœur (127), paquet Store → branche `ci-xbox` + release `xbox-test`.
- Vérification sans Windows : `bash Outils/verification/verifier.sh` ; tests : `cd Tests && dotnet run -c Release`.
- Audit de la 1.4 puis 4 lots faits en décembre 2026 (fiabilité, visuel, confort, guide TV + replay + contrôle
  parental + démo enrichie). Restes possibles : User-Agent des flux non HLS, contraste élevé.
- **1.6 en ligne depuis le 21 décembre 2026** (français, anglais, portugais) ; **1.7 prête** sur la branche
  `claude/dreamy-galileo-njn67n`, à fusionner dans `xbox` après l'essai du propriétaire (replay sur plusieurs jours, rappels, « Mes pays
  et catégories », sauvegarde, sous-titres réglables, vitesse, FFmpeg en secours pour les chaînes).
  À faire : essai de la 1.7 et de « Depuis mon téléphone » sur sa console, et relire la page Health de Partner Center
  (les plantages ont un nom depuis la 1.5).
- Chiffres Partner Center (30 jours au 1er décembre 2026) : 170 appareils actifs par mois (en hausse), 779 séances
  de 44 min en moyenne ; **Brésil 1er pays (20 %)**, puis France, États-Unis, Royaume-Uni, Italie, Canada,
  Croatie ; environ 1 nouveau sur 6 revient la semaine suivante ; 13 plantages et 28 blocages, tous
  « Uncategorized » (paquets sans symboles avant la 1.5). « First time launches from Store » ne compte que les
  ouvertures par le bouton « Ouvrir » du Store : chiffre bas normal. L'app est en portugais du Brésil depuis la 1.6.

## Statistiques : où les lire (relevé du 1er janvier 2027)
- **Site** : compteurs publics Abacus, `https://abacus.jasoncameron.dev/get/fluxtv-mkzrt22/<clé>` (les clés sont
  dans `pages:stats/index.html`). 767 visites et 153 téléchargements (76 début décembre) : Android 63 +
  Downloader 24, iPhone 38, PC 13, Xbox 10, Apple TV 5.
- **Réseaux** : connecteur Buffer (YouTube, Instagram, TikTok : vues, j'aime, publications prévues).
- **Microsoft Store** : pas de connecteur trouvé. Microsoft envoie chaque mois un bilan (vues de la fiche,
  installations, note) dans la boîte Gmail du propriétaire, objet « Microsoft Store monthly analytics digest ».
  Le détail est dans Partner Center, ou par son API (`manage.devcenter.microsoft.com`, application Microsoft
  Entra à créer) : Microsoft demande le rôle Manager, qui peut aussi modifier l'app ; lecture seule jamais essayée.
- **Google Search Console** : pas de connecteur officiel. Ne pas passer par un compte de service : Search Console
  le refuse (« email not found », bug signalé depuis avril 2026, encore en décembre). Piste proposée, pas encore en
  place : rapport Data Studio (ex-Looker Studio) envoyé chaque semaine par e-mail, puis lu dans Gmail.
- **Les deux sans clé**, sur le PC du propriétaire, en lecture seulement : l'extension Claude in Chrome, qu'il a
  installée dans **Brave** avec un autre de ses comptes Claude (elle y marche, même si Anthropic n'annonce que
  Chrome). Elle lit Search Console et Partner Center ; il colle ensuite le bilan dans la conversation.
- **App Store** : app acceptée par Apple le 22 décembre 2026, mais introuvable le 1er janvier 2027 (sans doute à
  publier à la main dans App Store Connect).

## Clés et secrets (JAMAIS dans le dépôt : il est public)
- Xbox : certificat de signature dans les secrets GitHub `XBOX_PFX_BASE64` / `XBOX_PFX_PASSWORD` (le fichier
  `.pfx` est chez le propriétaire ; l'ancien certificat publié par erreur est révoqué de fait, ne plus
  l'utiliser). Sans secrets, la CI fabrique un certificat temporaire.
- iOS : clé d'API App Store Connect dans les secrets du dépôt (voir `AppStore/Envoi-App-Store.md`).
- Comptes IPTV personnels : seulement dans les copies « perso », jamais sur GitHub (`.gitignore`).
Ne demande jamais un secret dans la conversation ; ne l'écris jamais dans un fichier du dépôt.

## Règles communes à toutes les apps
- Textes toujours FR + EN + PT (Brésil), tutoiement, apostrophe ’, espaces insécables avant « : ; ! ? » et dans « ».
- Lisible à 3 m, zone de sécurité télé, focus toujours visible, aides manette/télécommande à l'écran.
- Confidentialité : aucune collecte, identifiants chiffrés sur l'appareil, rien de sensible dans les journaux.
- Contenus de démo : uniquement libres (Blender Foundation CC-BY) et flux de test publics vérifiés.
- Commits en français, dans le style de l'historique de la branche ; pas de pull request sans demande.
- Plusieurs sessions en parallèle : chacune sa liste de fichiers et sa branche de travail ; une seule session
  fusionne dans `xbox` / `main` après vérification.
