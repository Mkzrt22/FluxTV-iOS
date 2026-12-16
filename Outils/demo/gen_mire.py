# Mire FluxTV originale : fond 1280 × 720 (barres, cercle, logo de l'app, textes en Sora) pour le clip hors ligne,
# point mobile, et affiche 600 × 900 (FR/EN/PT) du film « Mire FluxTV ».
# Usage : python3 -I gen_mire.py <racine du dépôt Xbox> <dossier de sortie>
import os, sys
from PIL import Image, ImageDraw, ImageFont

ROOT, OUT = sys.argv[1], sys.argv[2]
BOLD = os.path.join(ROOT, "Assets", "Fonts", "Sora-Bold.ttf")
SEMI = os.path.join(ROOT, "Assets", "Fonts", "Sora-SemiBold.ttf")
MARK = Image.open(os.path.join(ROOT, "Assets", "BrandMark.png")).convert("RGBA")
SS = 2
BARS = [(235, 235, 235), (235, 235, 16), (16, 235, 235), (16, 235, 16), (235, 16, 235), (235, 16, 16), (16, 16, 235)]


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def background(w, h, c1=(20, 22, 54), c2=(7, 7, 18)):
    img = Image.new("RGB", (w, h))
    px = img.load()
    for y in range(h):
        for x in range(w):
            px[x, y] = lerp(c1, c2, x / w * .45 + y / h * .55)
    return img


def card():
    W, H = 1280 * SS, 720 * SS
    img = background(W, H).convert("RGBA")
    d = ImageDraw.Draw(img)
    s = SS
    # Barres de couleur (haut) et gamme de gris (bas)
    bw = 1040 * s / len(BARS)
    for i, c in enumerate(BARS):
        d.rectangle([120 * s + i * bw, 56 * s, 120 * s + (i + 1) * bw, 128 * s], fill=c)
    for i in range(11):
        v = int(round(255 * i / 10))
        d.rectangle([120 * s + i * 1040 * s / 11, 616 * s, 120 * s + (i + 1) * 1040 * s / 11, 664 * s], fill=(v, v, v))
    # Cercle de mire et croix de centrage
    cx, cy, r = 640 * s, 372 * s, 232 * s
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=(150, 140, 255), width=4 * s)
    d.line([(cx - 296 * s, cy), (cx - 250 * s, cy)], fill=(150, 140, 255), width=3 * s)
    d.line([(cx + 250 * s, cy), (cx + 296 * s, cy)], fill=(150, 140, 255), width=3 * s)
    # Repères de la zone sûre de la télé (90 %)
    mx, my, L = 64 * s, 36 * s, 34 * s
    for (x, y, dx, dy) in [(mx, my, 1, 1), (W - mx, my, -1, 1), (mx, H - my, 1, -1), (W - mx, H - my, -1, -1)]:
        d.line([(x, y), (x + dx * L, y)], fill=(200, 200, 220), width=3 * s)
        d.line([(x, y), (x, y + dy * L)], fill=(200, 200, 220), width=3 * s)
    # Logo de l'app et textes
    m = 150 * s
    img.alpha_composite(MARK.resize((m, m), Image.LANCZOS), (cx - m // 2, cy - m // 2 - 66 * s))
    fb = ImageFont.truetype(BOLD, 46 * s)
    fs = ImageFont.truetype(SEMI, 22 * s)
    d.text((cx, cy + 62 * s), "FluxTV Player", font=fb, fill=(240, 242, 255), anchor="mm")
    d.text((cx, cy + 106 * s), "Mire hors ligne · Offline test card", font=fs, fill=(196, 190, 255), anchor="mm")
    return img.convert("RGB").resize((1280, 720), Image.LANCZOS)


def dot():
    D = 36 * SS
    img = Image.new("RGBA", (D, D), (0, 0, 0, 0))
    ImageDraw.Draw(img).ellipse([0, 0, D - 1, D - 1], fill=(255, 255, 255, 255), outline=(124, 108, 246, 255), width=5 * SS)
    return img.resize((36, 36), Image.LANCZOS)


def poster(suffix, title, sub):
    W, H = 600 * SS, 900 * SS
    s = SS
    img = background(W, H, (30, 26, 76), (6, 6, 16)).convert("RGBA")
    d = ImageDraw.Draw(img)
    bw = 480 * s / len(BARS)
    for i, c in enumerate(BARS):
        d.rectangle([60 * s + i * bw, 120 * s, 60 * s + (i + 1) * bw, 230 * s], fill=c)
    cx, cy, r = 300 * s, 430 * s, 150 * s
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=(150, 140, 255), width=5 * s)
    m = 150 * s
    img.alpha_composite(MARK.resize((m, m), Image.LANCZOS), (cx - m // 2, cy - m // 2))
    for i in range(8):
        v = int(round(255 * i / 7))
        d.rectangle([60 * s + i * 60 * s, 620 * s, 60 * s + (i + 1) * 60 * s, 650 * s], fill=(v, v, v))
    fb = ImageFont.truetype(BOLD, 50 * s)
    while fb.getlength(title) > 480 * s:
        fb = ImageFont.truetype(BOLD, fb.size - 2)
    d.text((300 * s, 756 * s), title, font=fb, fill=(255, 255, 255), anchor="ms")
    fs = ImageFont.truetype(SEMI, 24 * s)
    width = sum(fs.getlength(c) for c in sub) + 4 * s * (len(sub) - 1)
    x = 300 * s - width / 2
    for c in sub:
        d.text((x, 818 * s), c, font=fs, fill=(205, 208, 214), anchor="ls")
        x += fs.getlength(c) + 4 * s
    img.convert("RGB").resize((600, 900), Image.LANCZOS).save(os.path.join(OUT, "DemoPosterMire" + suffix + ".png"), optimize=True)


if __name__ == "__main__":
    card().save(os.path.join(OUT, "mire-fond.png"))
    dot().save(os.path.join(OUT, "mire-point.png"))
    poster("", "MIRE FLUXTV", "HORS LIGNE · 2026")
    poster("En", "FLUXTV TEST CARD", "OFFLINE · 2026")
    poster("Pt", "TELA DE TESTE FLUXTV", "OFFLINE · 2026")
