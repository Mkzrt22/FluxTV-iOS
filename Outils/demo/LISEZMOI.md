# Outils de la démonstration

- `gen_images.py` : refait les affiches, images de fond et logos de chaînes de la démo (`Assets/Demo`) et la tuile
  large (`Assets/Wide310x150Logo.*`), dans le style de l'app (Python 3 + Pillow, polices `Assets/Fonts`).
  `python3 -I Outils/demo/gen_images.py .`
- `gen_mire.py` : refait la mire hors ligne `Assets/Demo/DemoMire.mp4` (Pillow + ffmpeg).
- `affiche_langue.py` : affiche d'une autre langue pour « Tears of Steel », « Open Movies » et « Big Buck Bunny » (pas
  de générateur pour ces trois-là) : l'affiche française, sous-titre remplacé. Exemples :
  `python3 -I Outils/demo/affiche_langue.py . Tos Pt "FICÇÃO CIENTÍFICA · 2012"`,
  `python3 -I Outils/demo/affiche_langue.py . Bbb Pt "ANIMAÇÃO · 2008" 26.5 3.5`.
- Visuels qui portent un texte : une version par langue, `…En.png` (anglais) et `…Pt.png` (portugais du Brésil), à côté
  de la version française ; `Core/Demo.cs` choisit selon la langue de l'app, un test vérifie qu'aucune ne manque.
- `verif-url.sh URL…` : vérifie qu'une adresse de lecture de `Core/Demo.cs` répond (en-têtes, plage d'octets,
  liste HLS et premier segment). La CI fait la même vérification à chaque passage (`captures.log`).

Les films de la démo sont des films libres de la Blender Foundation (licences dans `Demo.Credits`).
Le certificat de signature n'est jamais dans le dépôt (secrets GitHub `XBOX_PFX_BASE64` / `XBOX_PFX_PASSWORD`).
