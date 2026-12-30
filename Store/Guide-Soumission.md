# FluxTV Player — soumission au Microsoft Store (Xbox)

Produit réservé dans l'Espace partenaires : **FluxTV Player** (ID 9P4NX39QHPW1).
Éditeur : Kevin22 — identité du paquet `Kevin22.FluxTVPlayer`.

Fichiers fournis :

| Fichier | Rôle |
|---|---|
| `FluxTV-Player-Store.msixupload` | le paquet à déposer (version publique, **sans** ton compte) |
| `Captures/*.png` | captures d'écran 1920 × 1080 (mode démonstration) ; `*-en.png` : les mêmes en anglais, `*-pt.png` en portugais |
| `Fiche-Store-Bresil.md` | depuis la 1.6 : fiche en portugais du Brésil, nouveautés 1.6, 1.6.1 et 1.7, Pack Soutien en portugais |
| `Images/*.png` | affiche, boîte, icône et visuels Xbox ; `*-en.png` : versions anglaises (slogan traduit), `*-pt.png` en portugais |
| `Notes-certification.txt` | texte (en anglais) pour l'équipe de certification |
| `confidentialite.html` | politique de confidentialité à mettre en ligne |
| `rapport-wack.txt` | résultat du kit de certification Windows (même contrôle que le Store) |

Ordre conseillé dans l'Espace partenaires (partner.microsoft.com › Apps et jeux › FluxTV Player ›
« Démarrer votre soumission »). Chaque section passe en « Terminé » une fois remplie.

---

## 1. Tarification et disponibilité

- **Marchés** : tous, ou seulement France / Belgique / Suisse / Canada si tu préfères commencer petit.
- **Visibilité** : « Public » (ou « Privé » pour un premier essai : seuls les comptes que tu indiques la voient).
- **Prix** : « Gratuit », ou un prix fixe (ex. 4,99 €). Pour vendre, remplis d'abord le profil de
  paiement et le formulaire fiscal (Espace partenaires › Paramètres du compte › Paiement et taxes).
  Microsoft prélève une commission sur chaque vente ; le taux appliqué s'affiche dans l'Espace partenaires.
- **Publication** : « Dès que possible après la certification », ou manuelle pour choisir le jour.

## 2. Propriétés

- **Catégorie** : Divertissement (sous-catégorie : aucune).
- **Confidentialité** : « Oui », l'app accède à des informations personnelles (les identifiants de
  l'abonnement, transmis uniquement au serveur choisi) → **URL de la politique de confidentialité** :
  `https://getfluxtv.com/confidentialite/` (page du site, valable pour toutes les versions de FluxTV ;
  un visiteur anglophone arrive sur la version anglaise, `https://getfluxtv.com/en/privacy/`).
- **Site web** : `https://getfluxtv.com/`
- **Coordonnées du support** (public) : `https://getfluxtv.com/assistance/` (la page d'aide du site ; en
  anglais `https://getfluxtv.com/en/help/`), ou l'adresse publique du projet `fluxtv.support@gmail.com`.

Le site est passé de `mkzrt22.github.io/FluxTV-iOS` à **`getfluxtv.com`** le 2 décembre 2026. Les anciennes
adresses renvoient vers les nouvelles, mais mets les nouvelles dans la soumission. Depuis la 1.7, l'app montre aussi
les adresses de l'aide et de la confidentialité (Réglages › « Aide et contact ») : ces pages doivent rester en ligne.
- **Configuration requise** : cocher « Manette Xbox » en *minimum*. Rien d'autre.
- **Déclarations du produit** : laisser les valeurs par défaut (installation sur disque externe autorisée,
  sauvegarde OneDrive autorisée). Ne coche pas « testé pour l'accessibilité ».

## 3. Classifications par âge (questionnaire IARC)

- Type : **application** (pas un jeu), catégorie « Divertissement / diffusion de contenus ».
- Réponds honnêtement. Points propres à FluxTV Player :
  - pas d'échanges entre utilisateurs, pas de partage de position, pas d'achats dans l'app ;
  - **accès à des contenus Internet non filtrés : oui** (l'app lit les sources de l'utilisateur) ;
  - contenus fournis avec l'app : uniquement la démonstration, c'est-à-dire des courts métrages libres de
    la Blender Foundation (presque tous en animation) et une mire FluxTV :
    - tout public : Big Buck Bunny et Caminandes (burlesque), Coffee Run, Glass Half, Hero, Spring, Wing It! ;
    - avec des scènes plus fortes : Tears of Steel (combats contre des robots, armes), Charge (droïde de
      sécurité armé), Sintel (combat contre un dragon, mort d'un personnage), Sprite Fright (comédie
      horrifique, violence de dessin animé), Elephants Dream (ambiance inquiétante), Cosmos Laundromat
      (un mouton suicidaire au début, sur le ton de la comédie fantastique).
- La classification obtenue (souvent 12+ ou 16+ pour ce type de lecteur) s'applique automatiquement.

## 4. Packages

- Glisse `FluxTV-Player-Store.msixupload` dans la zone de dépôt. Il contient les symboles (`.appxsym`, ligne
  « Symboles » de `store.txt`) : les rapports de plantage de l'Espace partenaires sont lisibles.
- **Familles d'appareils** : coche **Xbox**. Tu peux aussi cocher **Windows 10/11 Desktop** : l'app
  fonctionne sur PC (affichage adapté, souris et clavier, Échap = retour). Décoche HoloLens et Team.
- Le Store signe lui-même le paquet : ne pas utiliser le certificat de test pour cette version.

## 4 bis. Mieux se faire trouver (à faire avec la prochaine soumission, la 1.3.1)

Sur Xbox, presque tout le monde arrive sur la page de l'app par la recherche du Store. Quatre
changements, tous sur la fiche : **l'app elle-même ne change pas**.

1. **Nom avec « IPTV »**, le mot que les gens tapent. Espace partenaires › FluxTV Player ›
   **Gestion du produit › Gérer les noms de l'app** (Manage app names) › réserver
   `FluxTV Player : lecteur IPTV` et `FluxTV Player: IPTV Player`. Puis, dans la soumission, fiche
   française › **Nom du produit** › `FluxTV Player : lecteur IPTV` ; fiche anglaise ›
   `FluxTV Player: IPTV Player`. Le nom affiché sur la console, sous l'icône, reste « FluxTV Player »
   (il vient de l'app). **Ne supprime pas** l'ancien nom réservé « FluxTV Player » : l'app l'utilise.
2. **Description** : « lecteur IPTV gratuit » dès la première phrase, la seule visible sans dérouler
   (textes ci-dessous, déjà à jour).
3. **Termes de recherche** : `iptv` et `epg` à la place de `films` et `séries`, trop généraux (Netflix
   et les autres passent devant) : listes ci-dessous, déjà à jour.
4. **Bande-annonce** (fiche › section « Bandes-annonces et ressources supplémentaires » › Ajouter une
   bande-annonce) : sur Xbox, elle se lance toute seule en haut de la page de l'app (il faut aussi
   l'illustration 16:9 `Xbox-Hero`, déjà en place). Uniquement des écrans de l'app Xbox, 25 s.

| Fiche | Vidéo | Vignette (PNG 1920 × 1080) | Titre |
|---|---|---|---|
| Français | `FluxTV-Xbox-bande-annonce-FR.mp4` | `FluxTV-Xbox-bande-annonce-FR-vignette.png` | `FluxTV Player : lecteur IPTV gratuit pour Xbox` |
| Anglais | `FluxTV-Xbox-trailer-EN.mp4` | `FluxTV-Xbox-trailer-EN-thumbnail.png` | `FluxTV Player: free IPTV player for Xbox` |

**Mesurer d'où viennent les installations** : ajoute `?cid=` aux liens vers ta page du Store
(`https://apps.microsoft.com/detail/9P4NX39QHPW1?cid=instagram`, `…?cid=site`, `…?cid=youtube`…). Les
résultats : Espace partenaires › Acquisitions › « Vues et conversions de la page par ID de campagne ».

## 5. Fiche du Store — Français (France)

Depuis la version 1.1, le paquet déclare **l'anglais et le français** : après le dépôt du paquet,
l'Espace partenaires affiche deux fiches, « Français (France) » et « Anglais (États-Unis) ». Remplis
les deux (la fiche anglaise est au point 5 bis). L'app, elle, demande la langue au premier lancement.
Depuis la **1.6**, il déclare aussi le **portugais du Brésil** : une troisième fiche, « Portugais (Brésil) »,
à remplir avec `Fiche-Store-Bresil.md`.

### Description (10 000 caractères max)

```
FluxTV Player est un lecteur IPTV gratuit et élégant, pensé pour la télévision : regardez VOS propres sources (compte Xtream ou playlist M3U), chaînes en direct, guide TV, replay, films et séries, sur votre Xbox et votre PC.

AJOUTEZ VOTRE SOURCE
• Compte Xtream (serveur, utilisateur, mot de passe) ou lien de playlist M3U
• Depuis votre téléphone : scannez le QR code affiché sur la télé et collez vos infos, sans rien taper à la manette
• Guide des programmes XMLTV pris en charge
• Mode démonstration pour découvrir l'app sans abonnement

TV EN DIRECT
• Catégories claires, chaînes favorites et récentes
• Guide TV en grille, chaîne par chaîne, et programme de chaque chaîne jour par jour
• Replay sur plusieurs jours, avec un compte Xtream ou une playlist M3U, quand votre fournisseur le propose
• Rappels : un bandeau dans l'app vous prévient quand votre programme va commencer
• Vos pays et vos catégories : gardez ceux que vous voulez, dans l'ordre que vous voulez
• Programme en cours et suivant, avec barre d'avancement
• Zapping à la manette, chaîne précédente en un appui, numéros de chaîne et liste des chaînes pendant la lecture

FILMS ET SÉRIES
• Grandes affiches, fiches détaillées, saisons et épisodes
• Reprise automatique là où vous vous étiez arrêté
• Épisode suivant enchaîné automatiquement
• Très nombreux formats lus (MKV, son AC3, DTS ou TrueHD…)

UN LECTEUR FAIT POUR LA TÉLÉ
• Tout se pilote à la manette, menus lisibles depuis le canapé
• Choix de la piste audio et des sous-titres, gardés pour les vidéos suivantes
• Taille et fond des sous-titres, vitesse de lecture des films et des épisodes
• Minuterie de mise en veille
• Fréquence de la télé adaptée à la vidéo (24, 50 ou 60 Hz) pour une image fluide

CONTRÔLE PARENTAL
• Contenus pour adultes masqués par défaut
• Code parental à 4 chiffres et catégories masquées à votre goût

VOS DONNÉES RESTENT CHEZ VOUS
• Aucune collecte de données, aucun pistage, aucune publicité
• Vos identifiants restent chiffrés sur votre console
• Sauvegarde de vos favoris et de vos reprises sur votre téléphone, sans aucun identifiant

SOUTENIR FLUXTV (FACULTATIF)
• Toutes les fonctions sont gratuites
• Achat intégré facultatif : le Pack Soutien (1,99 €, payé une fois) aide au développement et débloque en remerciement le thème Or et le badge Soutien

IMPORTANT : FluxTV Player est un lecteur multimédia. Il ne fournit, n'héberge et ne vend aucun contenu, aucune chaîne ni aucun abonnement. Vous devez disposer de vos propres sources et des droits nécessaires pour les regarder.
```

### Nouveautés de cette version

Version 1.7 : texte dans `Fiche-Store-Bresil.md` (« Nouveautés 1.7 »), pour les trois fiches.

Version 1.6.1 : texte dans `Fiche-Store-Bresil.md` (« Nouveautés 1.6.1 »), pour les trois fiches.

Version 1.6 : texte dans `Fiche-Store-Bresil.md` (fin du document), pour les trois fiches.

Versions précédentes (pour mémoire) :

Version 1.5.1 (si la 1.5 n'est pas encore publiée : la 1.5.1 la remplace, c'est le cas le plus probable) :

```
Nouveau : le guide TV en grille (menu de gauche › Guide TV) et le programme de la journée de chaque chaîne. Le replay : revoyez les programmes passés quand votre fournisseur le propose. Le contrôle parental : un code à 4 chiffres pour les contenus pour adultes, et des catégories que vous pouvez masquer. Plus de confort : chaîne précédente en un appui, numéros de chaîne, langues audio et sous-titres mémorisées, épisode suivant enchaîné, minuterie de mise en veille. Films et séries : bien plus de formats lus (MKV, son AC3, DTS ou TrueHD…), plus de chargement sans fin, et la manette répond toujours pendant la lecture. Et partout, une app plus lisible et plus fiable.
```

Version 1.5.1 (si la 1.5 est déjà publiée) :

```
Films et séries : bien plus de formats lus (MKV, son AC3, DTS ou TrueHD…) et plus de chargement sans fin. La manette répond toujours pendant la lecture d'un film ou d'un épisode : pause, avance rapide, audio et sous-titres.
```

Version 1.4 (si la 1.3.1 est déjà publiée) :

```
Nouveau : ajoutez votre source depuis votre téléphone. Choisissez « Depuis mon téléphone », scannez le QR code affiché sur la télé, collez votre compte Xtream ou votre lien de playlist, puis touchez « Envoyer à la télé ». Plus besoin de tout taper à la manette, et tout reste sur votre réseau local.
```

Version 1.4 (si la 1.3.1 n'est pas encore publiée : la 1.4 la remplace) :

```
Nouveau : ajoutez votre source depuis votre téléphone. Choisissez « Depuis mon téléphone », scannez le QR code affiché sur la télé, collez votre compte Xtream ou votre lien de playlist, puis touchez « Envoyer à la télé » : plus besoin de tout taper à la manette, et tout reste sur votre réseau local. Aussi : un bouton « Noter FluxTV » dans Réglages › Soutenir FluxTV. Fiabilité : playlists au format Kodi mieux lues, guide TV reconnu même quand les identifiants diffèrent par leurs majuscules, moins de mémoire utilisée avec les très grandes listes.
```

Version 1.3.1 (si la 1.2 est déjà publiée) :

```
Nouveau : un bouton « Noter FluxTV » dans Réglages › Soutenir FluxTV. Après quelques jours d'utilisation, l'app propose aussi, une seule fois, de la noter sur le Microsoft Store. Fiabilité : playlists au format Kodi mieux lues, guide TV reconnu même quand les identifiants diffèrent par leurs majuscules, moins de mémoire utilisée avec les très grandes listes.
```

Version 1.3.1 (si la 1.2 n'a pas encore été publiée : la 1.3.1 la remplace) :

```
Nouveau : le Pack Soutien, facultatif, dans Réglages › Soutenir FluxTV. En remerciement, il débloque le thème Or et le badge Soutien. Toutes les fonctions restent gratuites. Et un bouton « Noter FluxTV » pour donner ton avis sur le Microsoft Store. Fiabilité : playlists au format Kodi mieux lues, guide TV reconnu même quand les identifiants diffèrent par leurs majuscules, moins de mémoire utilisée avec les très grandes listes.
```

Version 1.2 :

```
Nouveau : le Pack Soutien, facultatif, dans Réglages › Soutenir FluxTV. En remerciement, il débloque le thème Or et le badge Soutien. Toutes les fonctions restent gratuites.
```

Version 1.1 (si la 1.0 a déjà été publiée) :

```
FluxTV Player parle maintenant français et anglais : la langue est demandée au premier lancement et se change à tout moment dans les réglages.
```

Si c'est ta toute première soumission (version 1.1 publiée directement) :

```
Première version de FluxTV Player sur Xbox, en français et en anglais.
```

### Fonctionnalités du produit (une par ligne, 20 max)

```
Lecteur IPTV gratuit : comptes Xtream et playlists M3U
Source ajoutée depuis le téléphone (QR code)
TV en direct avec guide des programmes
Guide TV en grille et programme de chaque chaîne, jour par jour
Replay sur plusieurs jours (si le fournisseur le propose)
Rappels avant le début d'un programme
Pays et catégories au choix, dans l'ordre voulu
Films et séries avec reprise automatique
Très nombreux formats lus (MKV, AC3, DTS, TrueHD…)
Pilotage complet à la manette
Pistes audio et sous-titres au choix, mémorisés
Taille et fond des sous-titres, vitesse de lecture
Fréquence de la télé adaptée à la vidéo
Favoris, chaînes récentes et chaîne précédente
Recherche dans les chaînes, films et séries
Contrôle parental : code et catégories masquées
Contenus pour adultes masqués par défaut
Minuterie de mise en veille
Sauvegarde des favoris et des reprises sur le téléphone
Mode démonstration sans abonnement
```

### Captures d'écran (Xbox, PNG 1920 × 1080, 1 à 10)

Dépose les fichiers du dossier `Captures` dans cet ordre, avec ces légendes. Ce sont les PNG de
`captures/store` de la branche `ci-xbox`, faits sur la démonstration (courts métrages libres de la Blender
Foundation, flux de test publics) : aucune chaîne réelle n'apparaît. L'historique est remis à zéro avant la
série française et avant la série anglaise : les deux montrent le même état.

| Fichier | Légende |
|---|---|
| `home.png` | Toutes tes chaînes, tes films et tes séries au même endroit |
| `play-movie.png` | Un lecteur pensé pour la télé |
| `live.png` | La TV en direct, avec le programme en cours et le suivant |
| `guide.png` | Le guide TV en grille, chaîne par chaîne |
| `movies.png` | Tes films en grandes affiches |
| `seriesdetail.png` | Saisons et épisodes, enchaînés automatiquement |
| `search.png` | Une recherche instantanée dans tes chaînes, films et séries |
| `telephone.png` | Ajoute ta source depuis ton téléphone |
| `movie.png` | Des fiches détaillées, et la reprise là où tu t'es arrêté |
| `play-channels.png` | Zappe sans quitter la lecture |

### Logos du Store et visuels Xbox (dossier `Images`)

| Emplacement dans l'Espace partenaires | Fichier |
|---|---|
| Affiche 9:16 (720 × 1080 ou 1440 × 2160) | `Affiche-1440x2160.png` |
| Boîte 1:1 (1080 × 1080 ou 2160 × 2160) | `Boite-2160x2160.png` |
| Icône de l'app 1:1 (300 × 300) | `Icone-300x300.png` |
| Xbox — illustration principale avec titre 16:9 | `Xbox-Hero-1920x1080.png` (ou `Xbox-Hero-3840x2160.png`) |
| Xbox — illustration de la marque (584 × 800) | `Xbox-Key-art-584x800.png` |
| Xbox — illustration promotionnelle carrée (1080 × 1080) | `Xbox-Promo-1080x1080.png` |

### Informations supplémentaires

- **Titre abrégé** : FluxTV Player
- **Titre vocal** : Flux T V Player
- **Termes de recherche** (7 max) : `iptv`, `lecteur iptv`, `m3u`, `xtream`, `tv en direct`, `guide tv`, `epg`
- **Copyright** : © 2026 Kevin22
- **Développé par** : Kevin22
- **Configuration matérielle supplémentaire** : « Abonnement ou playlist IPTV personnel requis (non fourni). »

## 5 bis. Fiche du Store — Anglais (English, United States)

Même structure que la fiche française, avec ces textes.

### Description

```
FluxTV Player is a free, elegant IPTV player designed for the TV: watch YOUR own sources (Xtream account or M3U playlist), live channels, TV guide, catch-up, movies and series, on your Xbox and your PC.

ADD YOUR SOURCE
• Xtream account (server, username, password) or M3U playlist link
• From your phone: scan the QR code on the TV and paste your details, no typing with the controller
• XMLTV program guide supported
• Demo mode to explore the app without a subscription

LIVE TV
• Clear categories, favorite and recent channels
• Grid TV guide, channel by channel, and each channel's schedule day by day
• Catch-up over several days, with an Xtream account or an M3U playlist, when your provider offers it
• Reminders: a banner in the app tells you when your show is about to start
• Your countries and categories: keep the ones you want, in the order you want
• Current and next program, with a progress bar
• Channel surfing with the controller, previous channel in one press, channel numbers and the channel list during playback

MOVIES AND SERIES
• Big posters, detailed pages, seasons and episodes
• Automatically resumes where you left off
• Next episode plays automatically
• Plays a wide range of formats (MKV, AC3, DTS or TrueHD audio…)

A PLAYER BUILT FOR THE TV
• Everything works with the controller, menus readable from the couch
• Choice of audio track and subtitles, kept for the next videos
• Subtitle size and background, playback speed for movies and episodes
• Sleep timer
• TV refresh rate matched to the video (24, 50 or 60 Hz) for smooth motion

PARENTAL CONTROLS
• Adult content hidden by default
• 4-digit parental PIN and categories you choose to hide

IN ENGLISH, FRENCH AND BRAZILIAN PORTUGUESE
• Language asked at first launch (the console's language is suggested), changeable anytime in Settings

YOUR DATA STAYS WITH YOU
• No data collection, no tracking, no ads
• Your credentials stay encrypted on your console
• Back up your favorites and watch progress to your phone, without any credentials

SUPPORT FLUXTV (OPTIONAL)
• Every feature is free
• Optional in-app purchase: the Supporter Pack (one-time purchase) supports development and unlocks the Gold theme and the Supporter badge as a thank-you

IMPORTANT: FluxTV Player is a media player. It does not provide, host or sell any content, channels or subscriptions. You must have your own sources and the rights needed to watch them.
```

### What's new in this version

Version 1.7: text in `Fiche-Store-Bresil.md` (“Nouveautés 1.7”), for all three listings.

Version 1.6.1: text in `Fiche-Store-Bresil.md` (“Nouveautés 1.6.1”), for all three listings.

Version 1.6: text in `Fiche-Store-Bresil.md` (end of the document), for all three listings.

Previous versions (for reference):

Version 1.5.1 (if 1.5 isn't published yet: 1.5.1 replaces it, the most likely case):

```
New: a grid TV guide (left menu › TV guide) and each channel's schedule for the day. Catch-up: watch past programs again when your provider offers it. Parental controls: a 4-digit PIN for adult content, and categories you can hide. More comfort: previous channel in one press, channel numbers, remembered audio and subtitle languages, next episode played automatically, sleep timer. Movies and series: many more formats play (MKV, AC3, DTS or TrueHD audio…), no more endless loading, and the controller always responds during playback. And everywhere, a clearer, more reliable app.
```

Version 1.5.1 (if 1.5 is already published):

```
Movies and series: many more formats play (MKV, AC3, DTS or TrueHD audio…) and no more endless loading. The controller always responds while a movie or episode is playing: pause, seek, audio and subtitles.
```

Version 1.4 (if 1.3.1 is already published):

```
New: add your source from your phone. Choose “From my phone”, scan the QR code on the TV, paste your Xtream account or playlist link, then tap “Send to the TV”. No more typing everything with the controller, and it all stays on your home network.
```

Version 1.4 (if 1.3.1 isn't published yet: 1.4 replaces it):

```
New: add your source from your phone. Choose “From my phone”, scan the QR code on the TV, paste your Xtream account or playlist link, then tap “Send to the TV”: no more typing everything with the controller, and it all stays on your home network. Also: a “Rate FluxTV” button in Settings › Support FluxTV. Reliability: Kodi-style playlists are read correctly, the TV guide matches channels even when IDs differ in letter case, and very large lists use less memory.
```

Version 1.3.1 (if 1.2 is already published):

```
New: a “Rate FluxTV” button in Settings › Support FluxTV. After a few days of use, the app also offers, just once, to rate it on the Microsoft Store. Reliability: Kodi-style playlists are read correctly, the TV guide matches channels even when IDs differ in letter case, and very large lists use less memory.
```

Version 1.3.1 (if 1.2 isn't published yet: 1.3.1 replaces it):

```
New: the optional Supporter Pack, in Settings › Support FluxTV. As a thank-you, it unlocks the Gold theme and the Supporter badge. Every feature stays free. Plus a “Rate FluxTV” button to share your opinion on the Microsoft Store. Reliability: Kodi-style playlists are read correctly, the TV guide matches channels even when IDs differ in letter case, and very large lists use less memory.
```

Version 1.2:

```
New: the optional Supporter Pack, in Settings › Support FluxTV. As a thank-you, it unlocks the Gold theme and the Supporter badge. Every feature stays free.
```

Version 1.1 (if 1.0 was already published):

```
FluxTV Player now speaks English and French: the language is asked at first launch and can be changed anytime in Settings.
```

First submission:

```
First release of FluxTV Player on Xbox, in English and French.
```

### Product features

```
Free IPTV player: Xtream accounts and M3U playlists
Add your source from your phone (QR code)
Live TV with program guide
Grid TV guide and each channel's schedule, day by day
Catch-up over several days (when your provider offers it)
Reminders before a program starts
Countries and categories you choose, in the order you want
Movies and series with auto-resume
Plays a wide range of formats (MKV, AC3, DTS, TrueHD…)
Full controller navigation
Choice of audio tracks and subtitles, remembered
Subtitle size and background, playback speed
TV refresh rate matched to the video
Favorites, recent channels and previous channel
Search across channels, movies and series
Parental controls: PIN, hidden categories, adult content hidden by default
Sleep timer
Backup of favorites and watch progress to your phone
Demo mode, no subscription needed
In English, French and Brazilian Portuguese
```

### Screenshots (Xbox, PNG 1920 × 1080) — files `Captures/*-en.png`

Same order as the French listing (demo mode only: open movies from the Blender Foundation and public test
streams).

| File | Caption |
|---|---|
| `home-en.png` | All your channels, movies and series in one place |
| `play-movie-en.png` | A player designed for the TV |
| `live-en.png` | Live TV, with what's on now and next |
| `guide-en.png` | The TV guide as a grid, channel by channel |
| `movies-en.png` | Your movies as big posters |
| `seriesdetail-en.png` | Seasons and episodes, played back to back |
| `search-en.png` | Instant search across your channels, movies and series |
| `telephone-en.png` | Add your source from your phone |
| `movie-en.png` | Detailed pages, and resume where you left off |
| `play-channels-en.png` | Switch channels without leaving playback |

### Store logos and Xbox images

Same files as the French listing, except the two that carry the tagline:
`Affiche-1440x2160-en.png` (poster art) and `Xbox-Hero-1920x1080-en.png` (or `Xbox-Hero-3840x2160-en.png`,
titled hero art).

### Additional information

- **Short title**: FluxTV Player
- **Voice title**: Flux T V Player
- **Search terms** (7 max): `iptv`, `iptv player`, `m3u`, `xtream`, `live tv`, `tv guide`, `epg`
- **Copyright**: © 2026 Kevin22
- **Developed by**: Kevin22
- **Additional system requirements**: "Personal IPTV subscription or playlist required (not provided)."

## 6. Options de soumission

- **Notes pour la certification** : colle le texte de `Notes-certification.txt` (en anglais).
- **Options de publication** : comme choisi à l'étape 1.

## 7. Envoyer

« Soumettre au Store ». La certification prend en général 1 à 3 jours ouvrés. En cas de refus, le
rapport indique la règle concernée et l'écran fautif : envoie-le-moi, je corrige et je refais le paquet.

---

## Mises à jour de l'app

Chaque nouvelle version doit avoir un numéro plus grand (1.0.1.0, 1.1.0.0…) : il est dans
`Package.appxmanifest`. Le serveur de compilation produit à chaque fois un nouveau
`FluxTV-Player-Store.msixupload` ; dans l'Espace partenaires, « Mettre à jour » la soumission puis
remplacer le paquet.

Une soumission en cours de certification ne se modifie pas. Pour la remplacer : page de l'app dans
l'Espace partenaires › carte « État de la certification » (Certification status) › menu « … » à droite ›
**« Annuler la certification »** (Cancel certification). La soumission redevient modifiable : remplace le
paquet, change les nouveautés, puis soumets de nouveau. Une fois la publication commencée, on ne peut
plus annuler : attends qu'elle soit en ligne, puis « Démarrer la mise à jour » (Start update).

## Extension « Pack Soutien » (version 1.2)

Achat intégré facultatif, **payé une fois** : il débloque en remerciement le thème Or et le badge
Soutien ; toutes les fonctions restent gratuites. La règle 10.8.2 du Store n'autorise pas les dons
purs (qui ne donnent rien en échange) par une extension : c'est pourquoi le pack débloque ce bonus.

1. Dans FluxTV Player › **Extensions** (Add-ons) › **Créer une extension** :
   type **Durable**, identifiant du produit **`packsoutien`** (exactement, c'est celui de l'app).
2. **Propriétés** : durée de vie « Pour toujours » ; type de contenu « Téléchargement de logiciel
   électronique » (Electronic software download).
3. **Tarification et disponibilité** : 1,99 € ; disponible.
4. **Classification par âge** : même questionnaire que l'app.
5. **Fiches du Store** : « Ajouter/supprimer des langues » › Français (France) et Anglais (États-Unis).
   - Français — titre : `Pack Soutien` ; description :
     `Soutiens le développement de FluxTV et débloque en remerciement le thème Or et le badge Soutien. Toutes les fonctions de l'app restent gratuites.`
   - Anglais — titre : `Supporter Pack` ; description :
     `Support FluxTV's development and unlock the Gold theme and the Supporter badge as a thank-you. Every feature of the app stays free.`
   - Icône (les deux langues) : `Images/PackSoutien-300x300.png`.
   - Depuis la 1.6 : aussi Portugais (Brésil), titre `Pacote de Apoio` (texte dans `Fiche-Store-Bresil.md`).
6. **Soumettre au Store** (certification en général en une heure environ).

Ensuite seulement, la mise à jour de l'app : nouvelle soumission de FluxTV Player avec le paquet 1.2,
description et nouveautés ci-dessus. Si le questionnaire de classification demande si l'app propose
des achats, réponds **oui**. L'ancienne extension « soutien1 » (consommable) reste non publiée :
supprime simplement son brouillon de soumission.

## Invitation à noter l'app (depuis la version 1.3)

Les règles du Microsoft Store interdisent d'influencer les notes : l'app ne demande donc jamais
« 5 étoiles », ne filtre pas les avis et n'offre rien en échange. Elle propose simplement, **une seule
fois**, de la noter, à qui s'en sert vraiment :

- au moins **3 jours différents** de visionnage et **2 heures** regardées en tout (la démonstration ne
  compte pas, ni ta copie perso) ;
- à la fermeture d'une lecture d'au moins **10 minutes** qui s'est bien passée, jamais pendant une vidéo ;
- carte « FluxTV te plaît ? » : « Noter FluxTV » ouvre la fenêtre de note du Store (la personne choisit
  sa note, de 1 à 5 étoiles), « Non merci » ou Ⓑ referme, et la question ne revient plus ;
- le bouton « Noter FluxTV » reste toujours dans Réglages › Soutenir FluxTV.

Rien à configurer dans l'Espace partenaires : les notes arrivent dans **Avis** (Reviews) de FluxTV Player.
Envoie la 1.3.1 une fois la 1.2 publiée (ou, si la 1.2 est refusée, directement la 1.3.1 à sa place). La 1.3.1 remplace
le paquet 1.3 livré avant elle : mêmes nouveautés, plus les corrections de fiabilité ci-dessous.

## Fiabilité (version 1.3.1)

Relecture complète du cœur de l'app, sans changement visible à l'écran :

- **Playlists au format Kodi** (`adresse|User-Agent=…`) : l'adresse est séparée de ses options, la chaîne démarre.
- **Guide TV** : « TF1.fr » dans la playlist et « tf1.fr » dans le guide sont la même chaîne.
- **Très grandes listes** : playlist et guide téléchargés directement sur le disque puis lus en flux
  (plus de fichier de plusieurs centaines de Mo en mémoire) ; une conversion de moins pour les
  grosses réponses des serveurs Xtream.
- **Serveur en maintenance** : une page d'erreur reçue à la place de la playlist ne remplace plus la
  playlist qui marchait (elle restait 12 h en cache).
- `false` reçu à la place d'un logo ou d'un nom n'affiche plus « 0 » ; reprises de lecture limitées aux
  500 plus récentes.
- 37 tests du cœur (31 avant), dont un essai complet avec un petit serveur local.

## Depuis mon téléphone (version 1.4)

Taper un lien de playlist ou un mot de passe à la manette est pénible : l'écran de bienvenue propose
maintenant **« Depuis mon téléphone »**, en premier choix.

1. La console affiche un **QR code** (et son adresse, à taper si le téléphone n'a pas d'appareil photo).
2. Le téléphone, **sur le même Wi-Fi**, l'ouvre : une petite page FluxTV, en français ou en anglais
   comme l'app, avec deux onglets, « Compte Xtream » et « Playlist M3U ».
3. « Envoyer à la télé » : la console se connecte comme si tu avais tout tapé, et le téléphone affiche
   le résultat. En cas d'erreur (mot de passe refusé…), « Corriger » redonne le formulaire déjà rempli,
   sauf le mot de passe.

Sécurité :

- la page n'existe que **pendant cet écran** : elle se ferme dès que la source est ajoutée, quand on fait
  Retour, au bout de **15 minutes**, ou après **30 essais** avec un mauvais code ;
- un **code au hasard** de 6 caractères dans l'adresse, différent à chaque ouverture ;
- **réseau local uniquement** (adresse privée de la console, port 8765) : rien ne passe par Internet ni
  par un serveur FluxTV, et le mot de passe n'est jamais renvoyé au téléphone.

**À essayer sur ta Xbox avant d'envoyer la 1.4** : le serveur de compilation vérifie la page, le QR code et
l'envoi depuis un « téléphone » simulé, mais il ne peut pas tester le vrai trajet Wi-Fi téléphone → Xbox.
Installe la 1.4 (Device Portal, mode développeur), puis Réglages › « Changer de source » (deux fois) ›
« Depuis mon téléphone » : scanne le QR code avec ton téléphone et envoie ton compte. Si le téléphone
n'arrive pas à ouvrir la page, envoie-moi une photo de l'écran.

Envoie la 1.4 **une fois la 1.3.1 publiée** (« Mettre à jour » la soumission, puis remplacer le paquet).
Si la 1.3.1 n'est pas encore partie, envoie directement la 1.4 à sa place : elle contient tout.

## Version 1.5.1 (décembre 2026)

La 1.5 a été soumise le 2 décembre 2026. La 1.5.1 contient **toute la 1.5**, plus :

- **films et séries lus par FFmpeg** : les fichiers que le lecteur de la Xbox refuse (MKV, son AC3, DTS ou
  TrueHD…) se lisent ; si FFmpeg n'y arrive pas, le lecteur de la Xbox prend le relais tout seul ; une lecture
  bloquée plus de 30 s repart seule au même endroit (plus de chargement sans fin) ;
- **manette toujours active pendant la lecture** : avant, sur certains films, plus rien ne répondait sauf Ⓑ
  (le focus quittait le lecteur, sans doute au changement de fréquence de la télé) ; les touches sont
  maintenant rattrapées et le focus rendu au lecteur ;
- crédits FFmpeg (licence LGPL) dans Réglages › À propos › Crédits et licences, et dans les notes de
  certification (FFmpeg est livré en bibliothèques séparées, comme le demande sa licence).

Ce qui change dans la soumission :

1. **Paquet** : `FluxTV-Player-Store.msixupload` en version 1.5.1.0 (ligne « Identité » de `store.txt`).
2. **Propriétés** : les nouvelles adresses du site, `getfluxtv.com` (point 2 du guide : confidentialité,
   site web, support).
3. **Nouveautés** : texte 1.5.1 ci-dessus (français et anglais), selon que la 1.5 est publiée ou non.
4. **Notes pour la certification** : nouveau `Notes-certification.txt` (fonctions de la 1.5, FFmpeg).
5. **Description et fonctionnalités** (conseillé) : textes ci-dessus, à jour avec le guide TV, le replay,
   le contrôle parental et les formats. Les captures et les images ne changent pas.

Si la 1.5 est encore en certification, annule-la (voir « Mises à jour de l'app ») et envoie la 1.5.1 à sa
place : les utilisateurs passent directement de la 1.4 à la 1.5.1, sans les deux défauts. Avant d'envoyer,
essaie la 1.5.1 sur ta Xbox (`FluxTV-Xbox.zip` de la même compilation) avec un film d'une catégorie où la
manette ne répondait plus.

## Version 1.6 (décembre 2026)

La 1.6 contient **toute la 1.5.1** (films lus par FFmpeg, manette toujours active pendant la lecture), plus :

- **l'app en portugais du Brésil** (le Brésil est le 1er pays de FluxTV sur Xbox) : une troisième fiche du
  Store, « Portugais (Brésil) », à remplir avec `Fiche-Store-Bresil.md` (textes, captures `*-pt.png`, images
  `*-pt.png` du dossier `Images`) ;
- **noms des listes brésiliennes nettoyés** : « BR: GLOBO FHD » devient « GLOBO », avec l'étiquette FHD, et les
  versions doublées, sous-titrées ou double audio sont signalées (DUB, LEG, DUAL) ;
- **la pause des films tient** (défaut signalé le 14 décembre) : jusqu'à Lecture, même si le serveur coupe la
  connexion pendant la pause ; Ⓐ ne relance plus la lecture au relâchement de la touche.

Ce qui change dans la soumission :

1. **Paquet** : `FluxTV-Player-Store.msixupload` en version 1.6.0.0 (ligne « Identité » de `store.txt`).
2. **Fiche « Portugais (Brésil) »** : tout est dans `Fiche-Store-Bresil.md`, étape par étape.
3. **Nouveautés** : texte 1.6 à la fin de `Fiche-Store-Bresil.md`, pour les trois fiches.
4. **Notes pour la certification** : nouveau `Notes-certification.txt` (section « NEW IN 1.6 »).
5. **Description anglaise** : « IN ENGLISH, FRENCH AND BRAZILIAN PORTUGUESE » (texte ci-dessus).

Avant d'envoyer, essaie la 1.6 sur ta Xbox (`FluxTV-Xbox.zip` de la même compilation) : Réglages › Langue ›
Português, un film mis en pause quelques minutes puis repris, et un film en MKV.

La 1.6 est en ligne sur le Microsoft Store en français, en anglais et en portugais depuis le 21 décembre 2026.

## Version 1.6.1 (décembre 2026)

Une mise à jour de corrections, sans rien de nouveau à déclarer :

- **chaque source garde ses favoris, ses reprises et ses catégories masquées** : ils reviennent avec elle ; les données
  de la 1.6 sont rattachées à la source en place au premier lancement ;
- **contrôle parental** : contenus pour adultes mieux reconnus (chaînes, films, favoris, reprises), code demandé aussi pour
  changer de source ou la supprimer ;
- **noms** : titres de films gardés entiers, préfixes des listes mieux reconnus (mêmes règles que sur Android et iPhone) ;
- **guide TV** : ☰ ouvre la liste des catégories, une panne du serveur est dite et réessayée, plusieurs guides par playlist,
  et une playlist sans guide explique comment en ajouter un ;
- **fiches** : « Lire la suite » pour les résumés trop longs, ⧉ pour celui d'un épisode, Ⓨ met une série en favori ;
- **recherche** : ce qui n'a pas répondu est dit, avec la cause ; **films d'une playlist** lus avec l'identification
  qu'elle demande ;
- textes de 13 points au moins, typographie, pavé du code parental à la bonne taille sur PC.

Ce qui change dans la soumission :

1. **Paquet** : `FluxTV-Player-Store.msixupload` en version 1.6.1.0 (ligne « Identité » de `store.txt`).
2. **Nouveautés** : texte 1.6.1 de `Fiche-Store-Bresil.md`, pour les trois fiches.
3. **Notes pour la certification** : nouveau `Notes-certification.txt` (section « NEW IN 1.6.1 »).
4. **Captures** : seulement `guide.png`, `guide-en.png` et `guide-pt.png` à remplacer (l'heure actuelle est maintenant bien
   placée au-dessus de son trait).

Avant d'envoyer, essaie la 1.6.1 sur ta Xbox (`FluxTV-Xbox.zip` de la même compilation), par-dessus la 1.6 : tes favoris et
tes reprises sont toujours là ; ☰ dans le guide TV ; « Lire la suite » sur la fiche d'un film ; le code parental demandé pour
changer de source ; puis une autre source, et retour à la première.

## Version 1.7

Les fonctions que les autres apps FluxTV avaient déjà :

- **replay** sur plusieurs jours, aussi pour les playlists M3U ; programme d'une chaîne jour par jour, fiche de chaque
  programme ;
- **rappels** (« Me prévenir ») : bandeau dans l'app et pendant une lecture ; sur PC, notification de Windows ;
- **« Mes pays et catégories »** : pays gardés, ordre des catégories ; les catégories aussi dans la liste des chaînes du
  lecteur ;
- **sauvegarde et restauration** des favoris, reprises et épisodes vus, par le téléphone ou un fichier (PC), sans aucun
  identifiant de compte ;
- **lecteur** : taille et fond des sous-titres, vitesse, infos techniques, chaînes lues par FFmpeg quand le lecteur de la
  console n'y arrive pas, écran de la radio ;
- **aide et contact**, **écran d'ambiance** (qui se coupe dans les réglages).

La 1.7 contient toute la 1.6.1 : si la 1.6.1 n'a pas été envoyée au Store, envoie directement la 1.7.

Ce qui change dans la soumission :

1. **Paquet** : `FluxTV-Player-Store.msixupload` en version 1.7.1.0 (ligne « Identité » de `store.txt`).
2. **Nouveautés** : texte 1.7 de `Fiche-Store-Bresil.md`, pour les trois fiches ; si la 1.6.1 n'a pas été envoyée, colle
   dessous son texte (moins de 1200 caractères en tout).
3. **Description et fonctionnalités** : les textes des points 5, 5 bis et de `Fiche-Store-Bresil.md` citent maintenant les
   fonctions de la 1.7 (rappels, pays et catégories, sous-titres réglables, vitesse, sauvegarde) : à recoller dans les
   trois fiches (20 fonctionnalités par fiche, le maximum).
4. **Notes pour la certification** : nouveau `Notes-certification.txt` (section « NEW IN 1.7 »).
5. **Captures** : si la 1.6.1 n'a pas été envoyée, remplace `guide.png`, `guide-en.png` et `guide-pt.png` ; sinon, rien à changer.
6. **Déclarations, classification par âge** : rien à changer.

Avant d'envoyer, essaie la 1.7 sur ta Xbox (`FluxTV-Xbox.zip` de la même compilation), par-dessus la version en place : tes
favoris et tes reprises sont toujours là ; un replay d'avant-hier ; un rappel, pendant un film ; la sauvegarde avec ton
téléphone ; les sous-titres en grand et la vitesse 1,25 sur un film ; une chaîne qui ne passait pas ; une radio ; puis 5 minutes
sans rien toucher sur l'accueil.

### 1.7.1 : elle remplace la 1.7.0 (30 décembre 2026)

La 1.7.0 n'a pas été envoyée : envoie directement la 1.7.1, avec les mêmes textes. En plus : pendant un film, un clic sur
l'image met en pause ou relance, et un appui sur Ⓐ n'est plus ignoré quand la console l'annonce « déjà enfoncé ».

Avant d'envoyer, **à la manette** : un film, Ⓐ pour la pause, Ⓐ pour reprendre, plusieurs fois.

## Ta copie personnelle

La version du Store ne contient pas ton compte : tu le saisis une fois sur la console (il reste
chiffré). Ta copie perso (installée par le Device Portal) ne fonctionne qu'en mode développeur ;
la version du Store s'utilise en mode normal (Retail), comme n'importe quelle app.
