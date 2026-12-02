# Plus d'installations pour FluxTV — plan, dans l'ordre

Point de départ (1er décembre 2026) :
- **Microsoft Store**, sur un mois : 706 vues de la fiche, 312 installations (44 %). Le site n'a envoyé
  que 14 clics vers le Store : presque toutes les installations viennent de la recherche du Store.
- **Site**, depuis fin octobre : 76 téléchargements comptés (boutons du site seulement).
- **Google**, sur 3 mois : 157 affichages, 7 clics, position moyenne 11 (2ᵉ page).

Le levier n°1 est donc la fiche du Microsoft Store, puis la mesure, puis Google.

---

## 1. Microsoft Store (Espace partenaires, sans code)

Dans l'ordre, chaque point prend quelques minutes :

- [ ] **Marchés** : FluxTV Player › Tarification et disponibilité › Marchés › **tous les marchés**.
  Le guide de soumission proposait de pouvoir commencer par France, Belgique, Suisse et Canada
  seulement : si c'est le cas, c'est le réglage qui compte le plus.
- [ ] **Nom avec « IPTV »** : la fiche en ligne doit s'appeler `FluxTV Player : lecteur IPTV`
  (français) et `FluxTV Player: IPTV Player` (anglais). Détails : `Store/Guide-Soumission.md`,
  section 4 bis (branche `xbox`).
- [ ] **D'où viennent les installations** : Insights › Acquisitions › répartition **par marché** et
  **par type d'appareil** (Xbox ou PC). Dans l'entonnoir, le menu « View by Source type » montre la part
  de la recherche du Store.
- [ ] **Fiches en 4 langues de plus** : espagnol, portugais, italien, allemand. Textes prêts et marche
  à suivre : [`Fiches-Store-ES-PT-IT-DE.md`](Fiches-Store-ES-PT-IT-DE.md). Si le point précédent montre
  d'autres pays forts (Turquie, pays arabes, Pologne…), dis-le-moi : je fais ces langues aussi.
- [ ] **Notes** : Insights › Reviews. Le nombre de notes pèse dans le classement. Vérifie que la
  version publiée invite à noter l'app (1.3.1 ou plus récente), et réponds aux avis, surtout aux
  mauvais : la réponse est publique.
- [ ] **Bande-annonce Xbox** : en ligne ? Elle démarre toute seule en haut de la fiche sur la console
  (fichiers et titres dans le guide, section 4 bis).
- [ ] **Adresses de la fiche** (dans la même soumission que les nouvelles langues) : Propriétés ›
  URL de la politique de confidentialité `https://getfluxtv.com/confidentialite/` ; Site web
  `https://getfluxtv.com/?s=store` (compté sur la page de stats, rubrique « Microsoft Store ») ; support
  `https://getfluxtv.com/assistance/`. Les anciennes adresses redirigent : rien ne presse, mais autant le faire.
- [ ] **Usage** : Insights › Usage. C'est là qu'on voit combien de gens se servent vraiment de l'app.
  « First time launches from Store » (20) ne compte que ceux qui ont cliqué sur « Lancer » dans le
  Store juste après l'installation.

## 2. Mesurer ce qui marche

- [x] **Site → Store** : les 16 boutons vers le Store portent un identifiant de campagne
  (en ligne depuis le 2 décembre 2026) :

  | Identifiant | Page |
  |---|---|
  | `site-fr`, `site-en` | accueil |
  | `site-xbox-fr`, `site-xbox-en` | page Xbox |
  | `site-pc-fr`, `site-pc-en` | page PC |

  Résultats : Insights › Acquisitions, vues et conversions **par ID de campagne**. Une installation
  compte pour la campagne si elle a lieu dans les 24 h après le clic.
- [ ] **Réseaux sociaux** : deux sortes de liens, selon où tu envoies les gens.

  | Où | Lien |
  |---|---|
  | Bio TikTok | `https://getfluxtv.com/?s=tiktok` |
  | Bio Instagram | `https://getfluxtv.com/?s=instagram` |
  | Description YouTube (vers le site) | `https://getfluxtv.com/?s=youtube` |
  | Description YouTube (vidéo Xbox, droit au Store) | `https://apps.microsoft.com/detail/9P4NX39QHPW1?cid=youtube` |
  | Reddit | `https://getfluxtv.com/?s=reddit` |
  | AlternativeTo, forums | `https://getfluxtv.com/?s=forum` |

  Les `?s=` s'affichent sur la page de stats (rubrique Visites) ; les `?cid=` dans l'Espace partenaires.

## 3. Google et liens vers le site

- [x] **Une page par appareil** (Xbox, PC, Android TV / Fire TV, iPhone / Apple TV), en français et en
  anglais, dans le plan du site.
- [x] **Titre principal de l'accueil** : « FluxTV Lecteur IPTV » (« FluxTV IPTV Player » en anglais)
  au lieu de « FluxTV » seul. Rien ne change à l'écran.
- [ ] **Search Console** (le site est passé sur `getfluxtv.com` le 2 décembre 2026) :
  1. Ajouter une propriété › **Domaine** › `getfluxtv.com` › Google donne un enregistrement TXT à créer
     chez IONOS (DNS de `getfluxtv.com`) › Valider. Garde l'ancienne propriété : elle montre la bascule.
     Sitemaps › `https://getfluxtv.com/sitemap.xml` › Envoyer.
  2. Inspection de l'URL › coller chacune de ces adresses › **Demander une indexation** :
     `https://getfluxtv.com/xbox/`, `…/pc/`, `…/android/`, `…/iphone/`, et les mêmes sous `…/en/`.
  3. Dans un mois : Performances › Requêtes. Les mots en position 8 à 20 sont ceux à travailler.
- [ ] **Bing Webmaster Tools** (bing.com/webmasters) › « Importer depuis Google Search Console » :
  un clic, rien à vérifier en plus. Bing alimente aussi DuckDuckGo et Copilot.
- [ ] **AlternativeTo** (alternativeto.net › Add an app). Texte prêt ci-dessous.
- [ ] **Reddit et forums** : réponds d'abord aux fils existants (« how to watch IPTV on Xbox »,
  « IPTV player for Xbox »), plutôt que de poster une annonce. Lis les règles sur l'autopromotion de
  chaque communauté. Texte prêt ci-dessous.

### Texte pour AlternativeTo (en anglais)

- **Name** : FluxTV
- **Short description** :
  `Free IPTV player for Xbox, Windows, Android TV, Fire TV, iPhone and Apple TV. Live TV with program guide, movies and series with resume, controller-friendly. Works with Xtream and M3U.`
- **Description** :

  ```
  FluxTV is a free, ad-free IPTV player designed for the TV. Add your own Xtream account or M3U playlist (with an XMLTV guide) and get live channels with the current and next program, movies and series with big posters, automatic resume and next-episode playback.

  Everything works with a controller or a remote. On Xbox, you can add your source from your phone by scanning a QR code instead of typing a long address with the controller. A demo mode lets you try the app without a subscription.

  Available on Xbox and Windows (Microsoft Store, as "FluxTV Player"), Android TV, Google TV, Fire TV and Android phones (APK, Downloader code 1373510), and iPhone, iPad and Apple TV. In English and French. No data collection, no tracking, no ads.

  FluxTV is a player only: it does not provide any channels, content or subscriptions.
  ```
- **Website** : `https://getfluxtv.com/en/?s=forum`
- **License** : Free · **Platforms** : Xbox, Windows, Android, Android TV, Fire TV, iPhone, iPad, Apple TV
- **Alternative to** : TiviMate, IPTV Smarters Pro, MyIPTV Player, GSE Smart IPTV
- **Tags** : iptv, iptv-player, m3u-player, xtream, live-tv, epg

### Réponse type pour Reddit (en anglais, à adapter au fil)

```
I had the same problem, so I built a free player for this: FluxTV Player (Microsoft Store, works on Xbox Series X|S, Xbox One and Windows). You add your own Xtream account or M3U playlist; on Xbox you can send it from your phone with a QR code instead of typing it with the controller. Live TV with EPG, movies and series with resume, no ads, no account.

It's a player only, it doesn't come with any channels. I'm the developer, happy to take feedback.
https://getfluxtv.com/en/xbox/?s=reddit
```

Toujours dire que tu es le développeur : c'est exigé presque partout, et ça passe beaucoup mieux.

### Réponse type pour un forum français

```
Je me suis fait un lecteur pour ça, gratuit et sans pub : FluxTV Player sur le Microsoft Store (Xbox Series, Xbox One et PC). Tu ajoutes ton compte Xtream ou ta playlist M3U ; sur Xbox, tu peux l'envoyer depuis ton téléphone avec un QR code au lieu de tout taper à la manette. Direct avec guide TV, films et séries avec reprise.

C'est uniquement un lecteur, il ne fournit aucune chaîne. Je suis le développeur, tous les retours m'intéressent.
https://getfluxtv.com/xbox/?s=forum
```

## 4. Vidéo (YouTube, TikTok, Instagram)

Une vidéo verticale de 45 à 60 s, filmée sur la Xbox en mode démonstration (aucune chaîne réelle à
l'écran : c'est aussi ce qui évite les signalements). Titre YouTube : « Regarder l'IPTV sur Xbox,
gratuitement (FluxTV Player) » ; en anglais : « How to watch IPTV on Xbox for free (FluxTV Player) ».

| Temps | À l'écran | Voix ou texte |
|---|---|---|
| 0-3 s | La télé qui zappe entre deux chaînes de la démo | « Ta Xbox peut lire ta liste IPTV. Gratuit. » |
| 3-10 s | Store Xbox, recherche « FluxTV Player », Obtenir | « Cherche FluxTV Player sur le Microsoft Store. » |
| 10-25 s | « Depuis mon téléphone » : QR code à l'écran, le téléphone le scanne, colle le lien | « Pas besoin de taper ta playlist à la manette : tu scannes, tu colles, c'est envoyé. » |
| 25-40 s | Direct avec le guide, liste des chaînes pendant la lecture, fiche d'un film | « Le direct avec le guide TV, tes films et tes séries, reprise là où tu t'étais arrêté. » |
| 40-50 s | Réglages audio et sous-titres, sortie | « Sans pub, sans compte. Lien en bio. » |
| fin | Texte : « FluxTV Player — Microsoft Store » | — |

Lien en description : `https://apps.microsoft.com/detail/9P4NX39QHPW1?cid=youtube` (ou `?cid=tiktok`,
`?cid=instagram`). Chaque réseau a son identifiant : l'Espace partenaires dit ensuite lequel apporte
des installations.

Ensuite, la même chose pour Fire TV (code Downloader 1373510) : c'est la question qu'on voit le plus
en commentaire sous les vidéos IPTV.

## 5. Plus tard

- **App Store et Google Play** : chaque store ajoute une recherche intégrée, comme celle qui apporte
  les 312 installations par mois sur Xbox. L'installation par Sideloadly (ordinateur, réinstallation
  tous les 7 jours) fait perdre la plupart des curieux.
- [x] **Nom de domaine** : le site est sur `https://getfluxtv.com` depuis le 2 décembre 2026
  (`.fr`, `.info` et `.store` redirigent vers lui ; l'app Android suit la redirection pour ses mises à jour).
