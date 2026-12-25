# Notes pour l'équipe de validation d'Apple

À coller dans App Store Connect › version 1.3 › Informations pour la vérification de l'app ›
Notes (même texte pour iOS et tvOS). En anglais : l'équipe de validation travaille en anglais.
« Connexion requise » : décochée.

---

FluxTV plays the user's own M3U playlist or Xtream Codes account. Apart from the built-in demo described below, FluxTV supplies no streams, playlists or provider directory. No account is needed for review.

HOW TO TEST (DEMO MODE, NO LOGIN)
1. At first launch, choose "English".
2. On the "Welcome" screen, tap "Try the demo".
All demo videos are bundled in the app and play offline. "Live TV" simulates three channels using an original FluxTV test pattern and two short films. "Movies" lists the two films individually. "Series" presents the same films as two episodes of "Open Movies".

DEMO FILM CREDITS
- Big Buck Bunny, directed by Sacha Goedegebure, © 2008 Blender Foundation / www.bigbuckbunny.org (https://peach.blender.org/about/). The playback screenshots show stills from this film.
- Tears of Steel, directed by Ian Hubert, © 2012 Blender Foundation / https://mango.blender.org/about/
Both films were re-encoded for offline playback with their credits. Both are distributed under Creative Commons Attribution 3.0 (https://creativecommons.org/licenses/by/3.0/). See Settings > "Licenses and privacy" > "Demo films".

WHERE TO LOOK
- In "Live TV", select a channel. Use the up/down buttons on iPhone or iPad, or up/down on the Siri Remote, to change channels. Press and hold a channel and choose "Add to favorites".
- "Movies" and "Series" tabs: open a title, then "Play".
- Watch a movie for at least 15 seconds, then stop playback. Find it under "Continue watching" on the "Home" tab.
- Settings: gear button on the Home screen (iPhone, iPad) or "Settings" tab (Apple TV). The app language can be changed there.
- Privacy policy: Settings > About > "Privacy policy" (iPhone, iPad). On Apple TV, Settings > "Licenses and privacy" shows the policy summary and its web address.
- Apple TV remote: during live TV, Select shows the channel list and Play/Pause opens the options; during a movie, Select pauses. Back closes panels first.
- "TV guide" in "Live TV": program grid. Press and hold a category in "Live TV", "Movies" or "Series" to hide it; Settings > "Parental controls" shows it again and can protect these settings with a 4-digit PIN.

APPLE TV: "FROM MY PHONE"
To avoid typing with the remote, the "Welcome" screen can show a QR code. It opens a small web page served by the Apple TV itself, on the local network only, while that screen is displayed. The page is protected by a one-time code and nothing goes through our servers (we have none). Settings > "Backup and restore" uses the same page. The demo does not need it.

PRIVACY
FluxTV requires no FluxTV account and has no analytics, advertising or tracking. It stores source credentials locally in the Keychain or, if unavailable, in a file protected by the operating system. The app uses the credentials to connect to the user's chosen provider. Adult categories are hidden by default (Settings > "Parental controls").

NETWORK
Some providers still use HTTP. NSAllowsArbitraryLoads enables playback of streams from those sources.

THIRD-PARTY CODE
Video playback uses VLCKit (VideoLAN, LGPL 2.1), as a dynamically linked framework. Licenses are listed in Settings > "Licenses and privacy".

ABOUT THE APP
FluxTV is a native Swift and SwiftUI app with a dedicated Siri Remote interface on Apple TV. The same player is available on the Microsoft Store for Xbox and Windows as "FluxTV Player".

---

À ajouter **seulement** avec la version qui propose le Pack Soutien (voir `Pack-Soutien.md`), avant « THIRD-PARTY CODE » :

SUPPORTER PACK (OPTIONAL IN-APP PURCHASE)
Settings > "Support FluxTV" > "Supporter Pack": a one-time, non-consumable purchase. As a thank-you, it unlocks a gold color theme and a small Supporter badge on the Home screen logo. Every playback feature is free and works without it. "Restore my purchase" is just below. The same purchase is shared by iPhone, iPad and Apple TV.
