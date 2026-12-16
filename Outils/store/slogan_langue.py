# Images du Store qui portent le slogan, dans une autre langue : Affiche-1440x2160, Xbox-Hero-3840x2160 et
# Xbox-Hero-1920x1080 (cette dernière est, comme l'originale, la 3840 réduite en LANCZOS).
# Le fond sous le slogan est repris des versions française et anglaise : là où l'une a du texte, l'autre montre le
# fond (dégradé et étoiles) ; là où les deux en ont, il est complété par diffusion (le fond y est un dégradé uni).
# Le nouveau slogan est écrit comme l'original : Manrope SemiBold, couleur (201, 204, 234), même centre horizontal,
# haut des lettres au même niveau que dans la version française (les originaux sont alignés sur le haut de l'encre :
# la ligne de base anglaise est plus haute, faute d'accent).
# Python 3 + Pillow (avec raqm) + numpy.
# Usage : python3 -I slogan_langue.py <racine du dépôt Xbox> <suffixe : pt…> "<slogan>"
# Exemple : … pt "Seus canais, filmes e séries"
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT, SUFFIX, TEXT = sys.argv[1:4]
IMAGES = os.path.join(ROOT, "Store", "Images")
FONT = os.path.join(ROOT, "Assets", "Fonts", "Manrope-SemiBold.ttf")
COLOR = np.array([201.0, 204.0, 234.0])
FR, EN = "Vos chaînes, films et séries", "Your channels, movies and series"
SS = 4  # suréchantillonnage du texte

# Mesuré sur les images d'origine : taille du texte, origine (gauche, ligne de base) des slogans français et anglais,
# zone traitée (gauche, haut, droite, bas).
MODELS = {
    "Affiche-1440x2160": dict(size=58, fr=(348.07, 1600.25), en=(264.89, 1596.25), box=(200, 1500, 1240, 1660)),
    "Xbox-Hero-3840x2160": dict(size=92, fr=(1944.25, 1424.75), en=(1812.44, 1419.85), box=(1740, 1290, 3340, 1490)),
}


def font(size):
    return ImageFont.truetype(FONT, size * SS, layout_engine=ImageFont.Layout.RAQM)


def coverage(text, size, origin, box):
    """Couverture (0 à 1) du texte dans la zone, origine (gauche, ligne de base) en pixels de l'image."""
    x0, y0, x1, y1 = box
    img = Image.new("L", ((x1 - x0) * SS, (y1 - y0) * SS), 0)
    ImageDraw.Draw(img).text(((origin[0] - x0) * SS, (origin[1] - y0) * SS), text, font=font(size), fill=255,
                             anchor="ls")
    return np.asarray(img, dtype=float).reshape(y1 - y0, SS, x1 - x0, SS).mean(axis=(1, 3)) / 255.0


def dilate(mask, r):
    out = mask.copy()
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            out |= np.roll(np.roll(mask, dy, 0), dx, 1)
    return out


def fill(a, hole):
    """Complète les pixels inconnus : interpolation ligne par ligne, puis diffusion (moyenne des 4 voisins)."""
    a = a.copy()
    xs = np.arange(a.shape[1])
    for y in np.nonzero(hole.any(axis=1))[0]:
        known = ~hole[y]
        for ch in range(3):
            a[y, hole[y], ch] = np.interp(xs[hole[y]], xs[known], a[y, known, ch])
    for _ in range(400):
        n = (np.roll(a, 1, 0) + np.roll(a, -1, 0) + np.roll(a, 1, 1) + np.roll(a, -1, 1)) / 4
        a[hole] = n[hole]
    return a


def load(name):
    return np.asarray(Image.open(os.path.join(IMAGES, name + ".png")).convert("RGB"), dtype=float)


def build(name):
    m = MODELS[name]
    size, box = m["size"], m["box"]
    x0, y0, x1, y1 = box
    fr, en = load(name), load(name + "-en")
    Fb, Eb = fr[y0:y1, x0:x1], en[y0:y1, x0:x1]
    on_fr = dilate(coverage(FR, size, m["fr"], box) > 0.002, 3)
    on_en = dilate(coverage(EN, size, m["en"], box) > 0.002, 3)
    # Contrôle : hors des deux slogans, les versions française et anglaise sont identiques
    gap = np.abs(Fb - Eb)[~(on_fr | on_en)].max()
    if gap > 2:
        sys.exit(name + " : les slogans d'origine ne sont pas là où on les attend (écart %.0f)" % gap)
    bg = Fb.copy()
    bg[on_fr & ~on_en] = Eb[on_fr & ~on_en]
    bg = fill(bg, on_fr & on_en)
    # Nouveau slogan : même centre que les deux autres, haut de l'encre au niveau du français
    f = font(size)
    centre = np.mean([m["fr"][0] + f.getlength(FR) / SS / 2, m["en"][0] + f.getlength(EN) / SS / 2])
    top_fr = m["fr"][1] + f.getbbox(FR, anchor="ls")[1] / SS
    origin = (centre - f.getlength(TEXT) / SS / 2, top_fr - f.getbbox(TEXT, anchor="ls")[1] / SS)
    c = coverage(TEXT, size, origin, box)
    if c[:, :4].any() or c[:, -4:].any():
        sys.exit(name + " : slogan trop long pour la zone traitée")
    c = c[..., None]
    out = fr.copy()
    out[y0:y1, x0:x1] = bg * (1 - c) + COLOR * c
    return Image.fromarray(np.clip(np.round(out), 0, 255).astype(np.uint8), "RGB")


for name in MODELS:
    img = build(name)
    path = os.path.join(IMAGES, name + "-" + SUFFIX + ".png")
    img.save(path, optimize=True)
    print(path)
    if name.startswith("Xbox-Hero"):
        path = os.path.join(IMAGES, "Xbox-Hero-1920x1080-" + SUFFIX + ".png")
        img.resize((1920, 1080), Image.LANCZOS).save(path, optimize=True)
        print(path)
