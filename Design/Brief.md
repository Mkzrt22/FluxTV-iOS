# Visuels FluxTV — brief Higgsfield

Direction « flux de nuit » : la nuit profonde de l'app (#04040D → #10102A), traversée de rubans de
lumière indigo #5B5CF0, pervenche #8E97FF, violet #9B4DEB et lavande #C084FC ; matière verre,
rendu cinéma. Aucun texte dans les images : les titres sont posés par `Design/visuels.py`, avec
les polices de l'app, en français et en anglais.

Marche à suivre :
1. Générer chaque visuel ci-dessous (modèle et réglages indiqués), plusieurs variantes.
2. Garder la meilleure dans `Design/Sources/<nom>.png|jpg` et noter son origine (identifiant
   Higgsfield, adresse) dans `Design/Sources/sources.json`.
3. `python3 Design/visuels.py --planche`, vérifier `Design/planche.png`, ajuster `CADRAGE` dans
   le script si besoin, puis envoyer.

Les résultats Higgsfield sont sur `d8j0ntlcm91z4.cloudfront.net` (hôte autorisé dans
l'environnement « FluxTV-iOS »).

| Source | Modèle | Format | Réglages | Sert à |
|---|---|---|---|---|
| `icone` | GPT Image 2.6 | 1:1 | 2K, qualité high, réf. : icône actuelle | icône iPhone / iPad, logo, lancement |
| `symbole` | GPT Image 2.6 | 1:1 | 2K, high, fond transparent, réf. : `icone` | calque avant de l'icône Apple TV, Top Shelf |
| `panorama` | Nano Banana Pro | 21:9 | 4K | Top Shelf, fond de l'icône Apple TV, bienvenue iPad / TV |
| `portrait` | Nano Banana Pro | 9:16 | 4K | bienvenue iPhone, fond des captures App Store |
| `affiche-tos` | Nano Banana Pro | 2:3 | 4K | affiche Tears of Steel (FR / EN) |
| `fond-tos` | Nano Banana Pro | 16:9 | 4K, réf. : `affiche-tos` | fiche du film, épisode, accueil |
| `affiche-bbb` | Nano Banana Pro | 2:3 | 4K | affiche Big Buck Bunny |
| `fond-bbb` | Nano Banana Pro | 16:9 | 4K, réf. : `affiche-bbb` | fiche du film, épisode, accueil |
| `affiche-open` | Nano Banana Pro | 2:3 | 4K | affiche de la série Open Movies (FR / EN) |
| `illustrations` | GPT Image 2.6 | 1:1 | 2K, high, fond transparent | écrans vides, logos des chaînes de démo |

Fond transparent indisponible : ajouter « on a pure black background #000000 », le script détoure.

## Prompts

### icone
```
Premium iOS app icon for "FluxTV", a TV, movie and series player.
Keep the identity of the reference icon: a rounded play triangle followed by two curved broadcast waves, centered as one symbol.
Render the symbol as a thick, polished glass object: frosted white-to-lavender glass, soft refraction, crisp specular highlights on the top edges, a gentle inner glow. The two waves are slightly more translucent than the triangle.
The background fills the whole square, edge to edge: a rich diagonal gradient from deep indigo #3A2FD6 (top left) to electric violet #9B4DEB and magenta violet #A21CAF (bottom right), with a soft luminous bloom behind the symbol and two faint silky ribbons of light sweeping diagonally behind it.
The symbol is about 55% of the icon width, perfectly centered, bold and readable even at 40 px.
Square canvas with no rounded corners, no border, no frame, no text, no letters, no watermark, no device, no mockup. Minimal, Apple-grade, 2026 Liquid Glass style.
```

### symbole
```
Isolate the symbol of the reference app icon, exactly as designed: the glass play triangle and its two curved waves, same glass material, same highlights, same lavender tint.
Place it alone on a fully transparent background: no square, no background colour, no glow plate, no ground shadow, no text.
Centered, with generous empty margins: the symbol is about 60% of the image width.
```

### panorama
```
Ultra-wide cinematic abstract background for a premium TV streaming app.
A deep night in near-black navy (#04040D to #10102A). Long silky ribbons of light flow across the whole width in a graceful S-curve, like long-exposure light trails or flowing silk, glowing in indigo #5B5CF0, periwinkle #8E97FF, violet #9B4DEB and soft lavender #C084FC, brightest toward the right.
Tiny luminous particles, soft volumetric haze, subtle film grain, shallow depth of field.
The center of the frame stays slightly darker and calm so a logo can sit on top.
Elegant, minimal, high-end. No text, no logo, no people, no screens, no planets, no busy star field.
```

### portrait
```
Vertical cinematic abstract background for a premium TV streaming app on iPhone.
A deep night in near-black navy (#04040D to #10102A). Silky ribbons of light enter from the top right corner and sweep down along the right side; a second, softer ribbon crosses near the bottom left. They glow in indigo #5B5CF0, periwinkle #8E97FF, violet #9B4DEB and soft lavender #C084FC.
Tiny luminous particles, soft volumetric haze, subtle film grain.
The middle of the frame stays dark and calm for interface text.
Elegant, minimal, high-end. No text, no logo, no people, no devices.
```

### affiche-tos
```
Cinematic movie poster key art for a science fiction short film, with no text.
A futuristic Amsterdam at dusk: narrow canal houses and an old church spire wrapped in steel scaffolding and holographic panels; a colossal battle robot silhouette looms in the smoky sky behind them, sparks and embers drifting.
In the foreground, on a small canal bridge, a lone young woman warrior seen from behind, in a worn tactical coat, holding a glowing energy weapon.
Teal and steel-blue shadows against an intense orange sunset glow behind the robot. Photorealistic, epic scale, anamorphic lens flare, film grain.
The lower third turns darker and simpler (canal water in shadow) to leave room for a title.
No text, no letters, no logo, no watermark, no border.
```

### fond-tos
```
Widescreen cinematic film still from a science fiction short film, with no text.
A futuristic Amsterdam canal at dusk: old canal houses and a church spire wrapped in steel scaffolding, a colossal battle robot silhouette in the smoky orange sky, a lone woman warrior on a bridge, small and seen from behind.
Teal and steel-blue shadows, intense orange sunset glow, photorealistic, anamorphic, film grain.
Keep the main subjects in the middle horizontal band of the frame, slightly right of center: the top and bottom quarters may be cropped by the app. The left side stays darker and calmer.
No text, no letters, no logo, no watermark.
```

### affiche-bbb
```
Poster key art for a feel-good 3D animated short film, with no text, in the style of a high-end animated feature.
A giant, chubby, fluffy grey-and-white rabbit with a big friendly grin stands at the edge of a lush forest in a sunlit meadow, a pink butterfly landing on his nose.
Three mischievous little rodents (a flying squirrel, a red squirrel and a chinchilla) peek out from behind a tree trunk, plotting.
Warm golden morning light, soft volumetric rays through the leaves, saturated greens and sky blue, playful and heartwarming.
The lower third is a softer, darker grassy foreground to leave room for a title.
No text, no letters, no logo, no watermark, no border.
```

### fond-bbb
```
Widescreen still from a feel-good 3D animated short film, with no text, high-end animated feature quality.
The giant, chubby, fluffy grey-and-white rabbit sits relaxed under a big old tree, smiling at a pink butterfly; a sunlit meadow, wildflowers and a forest edge around him; warm golden light, soft volumetric rays.
Keep the rabbit in the middle horizontal band of the frame, slightly right of center: the top and bottom quarters may be cropped by the app. The left side is open meadow and sky, calmer.
No text, no letters, no logo, no watermark.
```

### affiche-open
```
Poster key art for an anthology series of open short films, with no text.
In a dark velvet cinema, the beam of an old film projector turns into a flowing ribbon of indigo and violet light that blossoms into small dreamlike scenes: a giant fluffy rabbit in a sunny meadow, and a colossal robot over a futuristic city at dusk.
Deep night navy background, indigo #5B5CF0 and violet #9B4DEB glow, lavender highlights, dust floating in the light beam, magical and elegant, cinematic.
The lower third turns darker and simpler to leave room for a title.
No text, no letters, no logo, no watermark, no border.
```

### illustrations
```
A set of nine matching 3D illustrations for a premium TV app, arranged in a neat 3 × 3 grid, evenly spaced, each object centered in its own cell with clear empty space around it, all the same size and seen from the same slight three-quarter angle, on a fully transparent background.
Material: frosted glass and translucent acrylic in indigo #5B5CF0, violet #9B4DEB and lavender #C084FC, soft inner glow, crisp white specular highlights, subtle refraction. Rounded, minimal, Apple-grade, 2026 Liquid Glass style.
Row 1: a magnifying glass; a retro TV set with a play symbol on its screen; a movie clapperboard.
Row 2: three stacked rounded cards, like episodes; a Wi-Fi symbol with a small warning exclamation mark; a broadcast antenna emitting waves.
Row 3: a five-point star; a magnifying glass with a question mark; a cute round rabbit head.
No text, no labels, no numbers, no background, no ground shadows.
```

Les deux films de la démo (Tears of Steel, Big Buck Bunny) sont de la Blender Foundation, sous
licence Creative Commons BY : nouvelles affiches permises, crédit gardé dans l'app.
