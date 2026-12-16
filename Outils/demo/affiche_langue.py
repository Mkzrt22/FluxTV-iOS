# Affiche d'une autre langue pour « Tears of Steel » (Tos), « Open Movies » (Open) et « Big Buck Bunny » (Bbb), qui
# n'ont pas de générateur : l'affiche française garde son image et son titre, seul le sous-titre est remplacé (Manrope
# SemiBold, 28 px et espacement 3 px par défaut, même couleur, centré comme l'original, ligne de base à 819 px).
# Python 3 + Pillow + numpy.
# Usage : python3 -I affiche_langue.py <racine du dépôt Xbox> <Tos|Open|Bbb> <suffixe : En, Pt…> "<SOUS-TITRE>"
#         [taille espacement]
# Exemples : … Tos Pt "FICÇÃO CIENTÍFICA · 2012" ; … Open Pt "SÉRIE DE DEMONSTRAÇÃO" ;
#            … Bbb Pt "ANIMAÇÃO · 2008" 26.5 3.5 (style le plus proche de l'original de Bbb)
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT, NAME, SUFFIX, TEXT = sys.argv[1:5]
SIZE = float(sys.argv[5]) if len(sys.argv) > 5 else 28.0
SPACING = float(sys.argv[6]) if len(sys.argv) > 6 else 3.0
DEMO = os.path.join(ROOT, "Assets", "Demo")
FONT = os.path.join(ROOT, "Assets", "Fonts", "Manrope-SemiBold.ttf")
SS = 2


def coverage(text, size, spacing):
    """Couverture (0 à 1) du texte, ligne de base sur la rangée 60, lissé comme les autres visuels (×2 puis réduit)."""
    img = Image.new("L", (700 * SS, 80 * SS), 0)
    d = ImageDraw.Draw(img)
    f = ImageFont.truetype(FONT, int(round(size * SS)))
    x = 20 * SS
    for c in text:
        d.text((x, 60 * SS), c, font=f, fill=255, anchor="ls")
        x += f.getlength(c) + spacing * SS
    return np.asarray(img.resize((700, 80), Image.LANCZOS), dtype=float) / 255.0


a = np.asarray(Image.open(os.path.join(DEMO, "DemoPoster" + NAME + ".png")).convert("RGB"), dtype=float).copy()
band = a[785:830, 60:540]
lum = band.mean(axis=2)
color = np.median(band[lum > lum.max() - 6], axis=0)
# Ancien sous-titre effacé : à cette hauteur le fond est uni, chaque ligne reprend la couleur de son bord gauche
for y in range(784, 832):
    a[y, 40:560] = a[y, 5]
size = SIZE
cov = coverage(TEXT, size, SPACING)
ys, xs = np.nonzero(cov > 0.02)
while xs.max() - xs.min() > 480 and size > 15:
    size -= 1
    cov = coverage(TEXT, size, SPACING)
    ys, xs = np.nonzero(cov > 0.02)
dx = int(round(297.5 - (xs.min() + xs.max()) / 2))
top = 819 - 60
for y, x in zip(*np.nonzero(cov)):
    tx, ty = x + dx, top + y
    if 0 <= tx < 600 and 0 <= ty < 900:
        al = cov[y, x]
        a[ty, tx] = a[ty, tx] * (1 - al) + color * al
out = os.path.join(DEMO, "DemoPoster" + NAME + SUFFIX + ".png")
Image.fromarray(np.clip(np.round(a), 0, 255).astype(np.uint8), "RGB").save(out, optimize=True)
print(out)
