# Fiche App Store — FluxTV (iPhone, iPad, Apple TV)

À recopier dans App Store Connect (https://appstoreconnect.apple.com › Apps › FluxTV), dans
l'ordre des écrans. Les textes entre `…` se copient tels quels. Toutes les limites d'Apple sont
vérifiées (nombre de caractères indiqué entre parenthèses).

Langue principale de la fiche : **français**. Ajouter ensuite **English (U.S.)** et **Portuguese (Brazil)**
(menu des langues en haut à droite de la fiche) et recopier les parties anglaise et portugaise.

---

## 1. Version : 1.3

L'app envoyée porte le numéro **1.3**. Sur la page de la version en préparation (colonne de gauche,
« iOS 1.2 »), remplacer **1.2** par `1.3` dans le champ « Version », puis « Enregistrer ».
Même chose pour « tvOS 1.2 ».

## 2. Informations sur l'app (Général › Informations sur l'app)

| Champ | Français | English (U.S.) | Portuguese (Brazil) |
|---|---|---|---|
| Nom | `FluxTV` | `FluxTV+` | `FluxTV+` |
| Sous-titre (30 max) | `Lecteur IPTV pour vos listes` (28) | `IPTV player for your playlists` (30) | `Player IPTV para suas listas` (28) |

- **Catégorie principale** : Divertissement · **secondaire** : Photo et vidéo
- **Droits sur le contenu**. La démo intègre une mire originale et deux films de la Blender
  Foundation sous licence [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/). Le direct
  est simulé hors ligne. Les autres sources sont ajoutées par l’utilisateur. Avant toute attestation,
  vérifier les génériques, les crédits des captures et les conditions des deux projets
  [Big Buck Bunny](https://peach.blender.org/about/) et [Tears of Steel](https://mango.blender.org/about/).
- **Classification par âge** : voir « À décider », point 3.
- **Statut de commerçant (Union européenne)** : voir « À décider », point 4.

## 3. Tarifs et disponibilité

- **Prix** : voir « À décider », point 2 (conseil : gratuit, comme sur Android et Xbox).
- **Disponibilité** : tous les pays **sauf la Chine continentale** (Apple y exige une licence
  ICP, que FluxTV n'a pas).

## 4. Confidentialité de l'app

- **URL de la politique de confidentialité** :
  `https://getfluxtv.com/confidentialite/`
  (en anglais et en portugais : `https://getfluxtv.com/en/privacy/`)
- **Pratiques de confidentialité** › « Commencer » › « Collectez-vous des données à partir de
  cette app ? » › **Non, nous ne collectons pas de données** › Publier. La fiche affichera
  « Données non collectées ».

## 5. Page de la version 1.3 (iOS, puis tvOS)

### Captures d'écran
Fichiers fournis par Claude (`FluxTV-AppStore-captures.zip`), un dossier par emplacement
d'App Store Connect, dans `francais` (fiche française), `english` (fiche anglaise) et `portugues`
(fiche en portugais du Brésil). Fichiers numérotés dans l'ordre (les premiers comptent le plus : ils
s'affichent dans les recherches).
Où : page de la version › « Informations de la page produit » › onglet **Aperçus et captures
d'écran** (fenêtre étroite : cliquer sur le titre bleu « En-tête et résultats de recherche ⌄ » et
choisir « Aperçus et captures d'écran »), puis l'onglet de l'appareil.

| Dossier | Emplacement dans App Store Connect | |
|---|---|---|
| `1-iPhone-ecran-moyen-1206x2622-obligatoire` | iPhone avec Dynamic Island (écran moyen) | **obligatoire** (7 captures) |
| `2-iPhone-grand-ecran-1320x2868` | iPhone avec Dynamic Island (grand écran) | conseillé (sinon Apple réclame la taille 6,5 pouces) |
| `3-iPad-13-pouces-2064x2752` | iPad, écran de 13 pouces | obligatoire (7 captures) |
| `4-AppleTV-1920x1080` | Apple TV (page tvOS) | obligatoire (6 captures) |

Depuis l'automne 2026, la taille iPhone **obligatoire** est l'écran moyen (1206 × 2622) ; le grand
écran est facultatif. **iPhone Duo** : facultatif jusqu'en avril 2027 (obligatoire seulement pour
les apps compilées avec le SDK iOS 27.1). **En-tête et résultats de recherche** (nouveauté 2026,
images 3840 × 1646 ou 5244 × 2950) : facultatif, à laisser vide pour l'instant.

À laisser vide aussi sur la page de la version : « Fichier de couverture géographique »,
« Extrait d'app », « App iMessage », « Game Center », « Pièce jointe ».

### Texte promotionnel (170 max, modifiable à tout moment sans nouvelle version)
FR (149) :
`Regardez vos chaînes, films et séries sur iPhone, iPad et Apple TV avec votre propre abonnement. Sans publicité, sans pistage. Aucune chaîne fournie.`

EN (137) :
`Watch your live TV, movies and series on iPhone, iPad and Apple TV with your own subscription. No ads, no tracking. No channels included.`

PT (152) :
`Assista aos seus canais, filmes e séries no iPhone, iPad e Apple TV com sua própria assinatura. Sem propaganda, sem rastreamento. Nenhum canal incluído.`

### Mots-clés (100 max, séparés par des virgules, sans espaces)
Pas besoin de répéter les mots du nom et du sous-titre (Apple les prend déjà en compte).

FR (94) : `m3u,m3u8,xtream,tv,direct,chaînes,guide,epg,xmltv,films,séries,playlist,player,stream,live,vod`

EN (93) : `m3u,m3u8,xtream,live,tv,channels,guide,epg,xmltv,movies,series,stream,vod,lists,hls,subtitles`

PT (94) : `m3u,m3u8,xtream,tv,ao vivo,canais,guia,epg,xmltv,filmes,séries,playlist,replay,legendas,stream`

### URL
- **URL de l'assistance** (obligatoire) : `https://getfluxtv.com/assistance/`
  (anglais et portugais : `https://getfluxtv.com/en/help/`). En ligne depuis le 4 novembre
  2026 : questions fréquentes et contact `fluxtv.support@gmail.com`.
- Laisser le champ **URL marketing** vide.

### Description (français)
```
FluxTV est un lecteur élégant pour regarder VOS propres listes : chaînes en direct, films et séries, sur iPhone, iPad et Apple TV.

AJOUTEZ VOTRE SOURCE
• Compte Xtream (serveur, utilisateur, mot de passe) ou lien de playlist M3U
• Sur Apple TV, depuis votre téléphone : scannez un QR code, sans rien taper à la télécommande
• Guide des programmes XMLTV
• Mode démonstration pour découvrir l'app sans abonnement

TV EN DIRECT
• Guide TV en grille, et programme de la journée pour chaque chaîne
• Replay et retour au début, si votre fournisseur les propose
• Rappel quand un programme commence : notification sur iPhone et iPad, message dans l'app sur Apple TV
• Chaînes favorites et récentes, zapping rapide, liste des chaînes pendant la lecture
• Radios, avec un écran adapté

FILMS ET SÉRIES
• Grandes affiches, fiches détaillées, tri par nouveautés, titre ou note
• Reprise automatique là où vous vous étiez arrêté
• Saisons et épisodes, épisode suivant enchaîné automatiquement

LECTEUR COMPLET
• Lit les formats les plus courants : HLS, MPEG-TS, MP4, MKV, AVI
• Son AC3, E-AC3 et DTS ; langues du son et des sous-titres retenues
• Taille des sous-titres, vitesse de lecture, format d'image, minuterie d'arrêt
• Reconnexion automatique si le flux s'interrompt

À VOTRE FAÇON
• Mes pays et catégories : gardez ce qui vous intéresse, dans l'ordre que vous voulez
• Contrôle parental : code à 4 chiffres, catégories masquées, contenus pour adultes masqués d'office
• Sauvegarde et restauration de vos favoris et de vos reprises

PENSÉ POUR CHAQUE ÉCRAN
• Apple TV : tout se pilote à la télécommande Siri Remote
• iPad : catégories en barre latérale
• iPhone : navigation à une main

EN FRANÇAIS, EN ANGLAIS ET EN PORTUGAIS DU BRÉSIL
• Langue demandée au premier lancement, modifiable dans les réglages

VOS DONNÉES RESTENT CHEZ VOUS
• Aucune collecte de données, aucun pistage, aucune publicité
• Vos identifiants sont enregistrés sur votre appareil, dans le trousseau ou, à défaut, dans un fichier protégé par le système.

En dehors de la démo, FluxTV ne fournit ni chaînes, ni films, ni séries. Vous devez disposer de vos propres sources et des droits nécessaires pour les regarder. FluxTV ne vend aucun abonnement.

CRÉDITS DE LA DÉMO
Big Buck Bunny (film et images des captures d’écran) © 2008 Blender Foundation / www.bigbuckbunny.org
Tears of Steel © 2012 Blender Foundation / mango.blender.org
Licence Creative Commons Attribution 3.0 (creativecommons.org/licenses/by/3.0/)
```

### Description (English)
```
FluxTV is an elegant player to watch YOUR own playlists: live channels, movies and series, on iPhone, iPad and Apple TV.

ADD YOUR SOURCE
• Xtream account (server, username, password) or M3U playlist link
• On Apple TV, from your phone: scan a QR code, nothing to type with the remote
• XMLTV program guide
• Demo mode to explore the app without a subscription

LIVE TV
• TV guide in a grid, and the day's schedule for each channel
• Replay and restart from the beginning, if your provider offers them
• Reminder when a program starts: a notification on iPhone and iPad, a message in the app on Apple TV
• Favorite and recent channels, fast channel surfing, channel list during playback
• Radio stations, with their own screen

MOVIES AND SERIES
• Big posters, detailed pages, sort by newest, title or rating
• Automatically resumes where you left off
• Seasons and episodes, next episode plays automatically

A COMPLETE PLAYER
• Plays the most common formats: HLS, MPEG-TS, MP4, MKV, AVI
• AC3, E-AC3 and DTS audio; audio and subtitle languages remembered
• Subtitle size, playback speed, picture format, sleep timer
• Reconnects by itself if the stream drops

YOUR WAY
• My countries and categories: keep what you care about, in the order you like
• Parental controls: 4-digit PIN, hidden categories, adult content hidden by default
• Backup and restore of your favorites and watch progress

DESIGNED FOR EVERY SCREEN
• Apple TV: everything works with the Siri Remote
• iPad: categories in a sidebar
• iPhone: one-handed navigation

IN ENGLISH, FRENCH AND BRAZILIAN PORTUGUESE
• Language asked at first launch, changeable anytime in Settings

YOUR DATA STAYS WITH YOU
• No data collection, no tracking, no ads
• Your login details are saved on your device in the Keychain or, if unavailable, in a file protected by the operating system.

Apart from the demo, FluxTV supplies no channels, movies or series. You must have your own sources and the rights to watch them. FluxTV does not sell subscriptions.

DEMO CREDITS
Big Buck Bunny (film and stills in screenshots) © 2008 Blender Foundation / www.bigbuckbunny.org
Tears of Steel © 2012 Blender Foundation / mango.blender.org
Creative Commons Attribution 3.0 license (creativecommons.org/licenses/by/3.0/)
```

### Description (Portuguese, Brazil)
```
O FluxTV é um player elegante para assistir às SUAS próprias listas: canais ao vivo, filmes e séries, no iPhone, iPad e Apple TV.

ADICIONE SUA FONTE
• Conta Xtream (servidor, usuário e senha) ou link de playlist M3U
• Na Apple TV, pelo celular: escaneie um QR code, sem digitar nada com o controle
• Guia de programação XMLTV
• Modo de demonstração para conhecer o app sem assinatura

TV AO VIVO
• Guia de TV em grade e a programação do dia de cada canal
• Replay e volta ao início, se o seu provedor oferecer
• Lembrete quando um programa começa: notificação no iPhone e iPad, mensagem no app na Apple TV
• Canais favoritos e recentes, troca rápida de canal, lista de canais durante a reprodução
• Rádios, com uma tela própria

FILMES E SÉRIES
• Pôsteres grandes, páginas detalhadas, ordenação por novidades, título ou nota
• Continua de onde você parou
• Temporadas e episódios, o próximo episódio começa sozinho

PLAYER COMPLETO
• Reproduz os formatos mais comuns: HLS, MPEG-TS, MP4, MKV, AVI
• Áudio AC3, E-AC3 e DTS; idiomas do áudio e das legendas memorizados
• Tamanho das legendas, velocidade, formato da imagem, timer para desligar
• Reconecta sozinho se a transmissão cair

DO SEU JEITO
• Meus países e categorias: mantenha o que interessa a você, na ordem que quiser
• Controle parental: PIN de 4 dígitos, categorias ocultas, conteúdo adulto oculto por padrão
• Backup e restauração dos seus favoritos e do seu progresso

FEITO PARA CADA TELA
• Apple TV: tudo funciona com o Siri Remote
• iPad: categorias em uma barra lateral
• iPhone: navegação com uma só mão

EM PORTUGUÊS DO BRASIL, INGLÊS E FRANCÊS
• Idioma perguntado na primeira abertura, com troca a qualquer momento nas Configurações

SEUS DADOS FICAM COM VOCÊ
• Nenhuma coleta de dados, nenhum rastreamento, nenhuma propaganda
• Seus dados de acesso ficam salvos no seu dispositivo, nas Chaves do sistema ou, se não for possível, em um arquivo protegido pelo sistema.

Fora da demonstração, o FluxTV não fornece canais, filmes nem séries. Você precisa ter suas próprias fontes e os direitos necessários para assisti-las. O FluxTV não vende assinaturas.

CRÉDITOS DA DEMONSTRAÇÃO
Big Buck Bunny (filme e imagens das capturas de tela) © 2008 Blender Foundation / www.bigbuckbunny.org
Tears of Steel © 2012 Blender Foundation / mango.blender.org
Licença Creative Commons Atribuição 3.0 (creativecommons.org/licenses/by/3.0/)
```

### Nouveautés de cette version
Pas demandé pour la toute première version publiée sur l'App Store.

### Copyright
`2026 FluxTV`

### Informations utiles à la vérification de l'app
- **Connexion requise** : cochée d'office, **à décocher** : l'équipe d'Apple utilise le mode démo.
- **Coordonnées** : ton prénom, ton nom, ton téléphone et ton e-mail. Apple ne les affiche pas
  sur la fiche. Tu les remplis toi-même, ne les envoie à personne (Claude compris).
- **Remarques** : copier le texte de `Notes-validation.md` (en anglais).

### Publication de la version dans l'App Store
Cocher « Publier cette version manuellement » (« automatiquement » est coché d'office) pour
choisir le jour de la sortie.

---

## À décider (Claude te guide pour chaque point)

1. ✅ **Page « Assistance »** : en ligne le 4 novembre 2026, avec l'adresse
   `fluxtv.support@gmail.com` (réservée à FluxTV).
2. **Prix** : conseil, **gratuit** (comme sur Android et Xbox). Une app payante demande en plus
   le contrat « Apps payantes » d'Apple, avec coordonnées bancaires et fiscales. C'est aussi le cas du Pack
   Soutien, facultatif et prévu pour une version suivante : voir `Pack-Soutien.md`.
3. **Classification par âge**. Tenir compte de la démo dans les réponses. Le filtre « Masquer
   les contenus pour adultes » est activé par défaut ; un code parental peut le protéger. Le titulaire a choisi
   le classement **18+**, sous réserve des classifications régionales gérées par Apple.
4. **Statut de commerçant (DSA, Union européenne)** : obligatoire pour être visible dans l'UE.
   « Commerçant » affiche ton adresse, ton téléphone et ton e-mail sur la fiche. Pour une app
   gratuite faite à titre personnel, sans vente ni publicité, « Non commerçant » est en général
   la bonne réponse : c'est à toi de juger ta situation.

## Captures : comment elles sont faites
Sur des Mac de GitHub (workflow « App Store - préparation », branche `appstore`), avec la
démonstration. Les images du lecteur proviennent de *Big Buck Bunny*, crédité dans les trois
descriptions. Captures brutes : branche `ci-appstore`. Titre ajouté au-dessus des captures iPhone
et iPad par `AppStore/Captures/montage.py` (polices et couleurs de l'app).
