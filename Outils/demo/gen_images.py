# Visuels de la démonstration FluxTV (style des affiches existantes : dégradé, halo, soleil, montagnes, titre en Sora).
# Usage : python3 -I gen_images.py <racine du dépôt Xbox>
import math, os, random, sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = sys.argv[1]
DEMO = os.environ.get("OUT_DEMO") or os.path.join(ROOT, "Assets", "Demo")
TILE = os.environ.get("OUT_TILE") or os.path.join(ROOT, "Assets")
FONTS = os.path.join(ROOT, "Assets", "Fonts")
BOLD = os.path.join(FONTS, "Sora-Bold.ttf")
SEMI = os.path.join(FONTS, "Sora-SemiBold.ttf")
SS = 2  # suréchantillonnage (bords lisses)


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(len(a)))


def vertical(size, stops):
    """Dégradé vertical : stops = [(position 0..1, couleur), …]."""
    w, h = size
    col = Image.new("RGB", (1, h))
    px = col.load()
    for y in range(h):
        t = y / (h - 1)
        for i in range(len(stops) - 1):
            p0, c0 = stops[i]
            p1, c1 = stops[i + 1]
            if p0 <= t <= p1:
                px[0, y] = lerp(c0, c1, (t - p0) / max(1e-6, p1 - p0))
                break
    return col.resize((w, h))


def glow(img, center, radius, color, strength):
    """Halo radial autour du soleil (alpha décroissant)."""
    w, h = img.size
    layer = Image.new("RGB", (w, h), color)
    mask = Image.new("L", (w, h), 0)
    md = ImageDraw.Draw(mask)
    steps = 60
    for i in range(steps, 0, -1):
        r = radius * i / steps
        a = int(255 * strength * (1 - i / steps) ** 1.6)
        md.ellipse([center[0] - r, center[1] - r, center[0] + r, center[1] + r], fill=a)
    mask = mask.filter(ImageFilter.GaussianBlur(radius / 18))
    img.paste(layer, (0, 0), mask)


def ridge(w, base, amp, seed, peaks):
    """Ligne de crête douce : deux ou trois sommets larges, comme les affiches d'origine."""
    rnd = random.Random(seed)
    n = 2 if peaks <= 4 else 3
    pts = [(0, base - rnd.uniform(0.0, 0.35) * amp)]
    for i in range(n):
        left = w * i / n
        span = w / n
        pts.append((left + span * rnd.uniform(0.3, 0.6), base - rnd.uniform(0.75, 1.0) * amp))
        if i < n - 1:
            pts.append((left + span * rnd.uniform(0.85, 1.05), base - rnd.uniform(0.05, 0.3) * amp))
    pts.append((w, base - rnd.uniform(0.2, 0.55) * amp))
    return pts


def mountains(img, layers):
    d = ImageDraw.Draw(img, "RGBA")
    w, h = img.size
    for pts, color in layers:
        d.polygon(pts + [(w, h), (0, h)], fill=color)


def bottom_fade(img, start, color=(1, 1, 2)):
    w, h = img.size
    mask = Image.new("L", (1, h), 0)
    px = mask.load()
    for y in range(h):
        t = 0 if y < start else (y - start) / (h - start)
        px[0, y] = int(255 * min(1, t * 1.15) ** 1.2)
    img.paste(Image.new("RGB", (w, h), color), (0, 0), mask.resize((w, h)))


def deco(img, kind, s, sun, accent):
    """Petits motifs propres à chaque film (discrets)."""
    d = ImageDraw.Draw(img, "RGBA")
    w, h = img.size
    rnd = random.Random(kind)
    if kind == "lines":  # Tears of Steel (comme l'affiche existante)
        d.rectangle([int(w * .15), int(h * .197), int(w * .85), int(h * .203)], fill=(255, 255, 255, 46))
        d.rectangle([int(w * .15), int(h * .257), int(w * .6), int(h * .263)], fill=(255, 255, 255, 46))
    elif kind == "stars":
        for _ in range(70):
            x, y = rnd.uniform(0, w), rnd.uniform(0, h * .45)
            r = rnd.uniform(.6, 1.8) * s
            d.ellipse([x - r, y - r, x + r, y + r], fill=(255, 255, 255, rnd.randint(70, 190)))
    elif kind == "cables":  # Elephants Dream : câbles de la machine
        for i in range(7):
            x0 = rnd.uniform(0, w)
            pts = [(x0 + math.sin(t / 3.0 + i) * 18 * s, t * h / 40) for t in range(0, 25)]
            d.line(pts, fill=(accent[0], accent[1], accent[2], 60), width=int(3 * s))
    elif kind == "snow":
        for _ in range(110):
            x, y = rnd.uniform(0, w), rnd.uniform(0, h * .75)
            r = rnd.uniform(.8, 2.2) * s
            d.ellipse([x - r, y - r, x + r, y + r], fill=(255, 255, 255, rnd.randint(60, 150)))
    elif kind == "fireflies":
        for _ in range(40):
            x, y = rnd.uniform(0, w), rnd.uniform(h * .25, h * .7)
            r = rnd.uniform(1.5, 3.5) * s
            d.ellipse([x - r, y - r, x + r, y + r], fill=(sun[0], sun[1], sun[2], rnd.randint(90, 200)))
    elif kind == "frames":  # Glass Half : cadres de galerie
        for fx, fy, fw, fh in [(.08, .12, .2, .16), (.72, .1, .2, .22), (.1, .36, .14, .12), (.76, .38, .14, .1)]:
            box = [fx * w, fy * h, (fx + fw) * w, (fy + fh) * h]
            d.rectangle(box, outline=(255, 236, 200, 70), width=int(4 * s))
    elif kind == "strokes":  # Hero : traits de crayon
        for i in range(9):
            y = rnd.uniform(h * .08, h * .5)
            x0 = rnd.uniform(-w * .1, w * .5)
            d.line([(x0, y), (x0 + rnd.uniform(.25, .6) * w, y + rnd.uniform(-20, 20) * s)],
                   fill=(255, 255, 255, rnd.randint(25, 60)), width=int(rnd.uniform(2, 5) * s))
    elif kind == "steam":  # Coffee Run : vapeur
        for i in range(3):
            x0 = w * (.38 + i * .12)
            pts = [(x0 + math.sin(t / 2.2 + i) * 16 * s, h * .3 - t * h / 90) for t in range(0, 22)]
            d.line(pts, fill=(255, 240, 225, 70), width=int(4 * s))
    elif kind == "spots":  # Sprite Fright : points blancs du chapeau des champignons
        for _ in range(26):
            x, y = rnd.uniform(0, w), rnd.uniform(0, h * .5)
            r = rnd.uniform(3, 8) * s
            d.ellipse([x - r, y - r, x + r, y + r], fill=(255, 255, 255, rnd.randint(40, 110)))
    elif kind == "bolt":  # Charge : éclair
        cx, cy = w * .78, h * .18
        pts = [(cx, cy), (cx - 40 * s, cy + 70 * s), (cx - 8 * s, cy + 70 * s), (cx - 36 * s, cy + 140 * s), (cx + 30 * s, cy + 52 * s), (cx - 2 * s, cy + 52 * s), (cx + 22 * s, cy)]
        d.polygon(pts, fill=(sun[0], sun[1], sun[2], 120))
    elif kind == "trail":  # Wing It! : traînée de fusée
        pts = [(w * (.1 + t * .04), h * (.5 - t * .03) + math.sin(t) * 6 * s) for t in range(0, 14)]
        d.line(pts, fill=(255, 255, 255, 70), width=int(9 * s))
        for x, y in pts[::3]:
            r = 11 * s
            d.ellipse([x - r, y - r, x + r, y + r], fill=(255, 255, 255, 40))
    elif kind == "fence":  # Caminandes 2 : clôture électrique
        for i in range(3):
            y = h * (.5 + i * .06)
            d.line([(0, y), (w, y - 14 * s)], fill=(40, 30, 20, 120), width=int(3 * s))
    elif kind == "road":  # Caminandes 1 : route
        d.polygon([(w * .44, h * .62), (w * .56, h * .62), (w * .9, h), (w * .1, h)], fill=(40, 34, 30, 150))


def scene(size, p, sun_c, sun_r, glow_r):
    w, h = size
    img = vertical(size, [(0, p["top"]), (0.55, p["mid"]), (1, (2, 2, 4))])
    glow(img, sun_c, glow_r, p["sun"], 0.55)
    deco(img, p.get("deco"), w / 600 if w < 1000 else w / 1280 * 1.6, p["sun"], p.get("accent", p["sun"]))
    d = ImageDraw.Draw(img)
    d.ellipse([sun_c[0] - sun_r, sun_c[1] - sun_r, sun_c[0] + sun_r, sun_c[1] + sun_r], fill=p["sun"])
    if p.get("deco") == "fence":
        deco(img, "fence", w / 600, p["sun"], p["sun"])
    m1 = tuple(int(c * .55) for c in p["mid"]) + (225,)
    m2 = tuple(int(c * .25) for c in p["mid"]) + (240,)
    seed = p["seed"]
    mountains(img, [(ridge(w, h * .62, h * .13, seed, 5), m1), (ridge(w, h * .76, h * .1, seed + 7, 4), m2)])
    if p.get("snowcaps"):
        pass
    if p.get("deco") == "road":
        deco(img, "road", w / 600, p["sun"], p["sun"])
    bottom_fade(img, int(h * .66))
    return img


def fit_font(path, text, max_w, start, minimum, spacing=0):
    size = start
    while size > minimum:
        f = ImageFont.truetype(path, size)
        if text_width(f, text, spacing) <= max_w:
            return f
        size -= 1
    return ImageFont.truetype(path, minimum)


def text_width(font, text, spacing=0):
    if spacing == 0:
        return font.getlength(text)
    return sum(font.getlength(c) for c in text) + spacing * (len(text) - 1)


def draw_spaced(d, xy_center, text, font, fill, spacing):
    x = xy_center[0] - text_width(font, text, spacing) / 2
    y = xy_center[1]
    for c in text:
        d.text((x, y), c, font=font, fill=fill, anchor="ls")
        x += font.getlength(c) + spacing


def poster(name, title, sub, p, lang_subs=None):
    """Affiche 600 × 900 ; lang_subs = {"": sous-titre FR, "En": sous-titre EN} si le texte change."""
    variants = lang_subs or {"": sub}
    for suffix, subtitle in variants.items():
        W, H = 600 * SS, 900 * SS
        img = scene((W, H), p, (300 * SS, 378 * SS), 96 * SS, 300 * SS)
        d = ImageDraw.Draw(img)
        lines = title if isinstance(title, list) else [title]
        f = fit_font(BOLD, max(lines, key=len), 470 * SS, 58 * SS, 34 * SS)
        base = 756 * SS - (len(lines) - 1) * 58 * SS
        for i, line in enumerate(lines):
            d.text((300 * SS, base + i * 60 * SS), line, font=f, fill=(255, 255, 255), anchor="ms")
        fs = fit_font(SEMI, subtitle, 480 * SS, 24 * SS, 15 * SS, spacing=4 * SS)
        draw_spaced(d, (300 * SS, 818 * SS), subtitle, fs, (205, 208, 214), 4 * SS)
        out = img.resize((600, 900), Image.LANCZOS)
        out.save(os.path.join(DEMO, "DemoPoster" + name + suffix + ".png"), optimize=True)


def backdrop(name, p):
    W, H = 1280 * SS, 720 * SS
    img = scene((W, H), p, (640 * SS, 300 * SS), 115 * SS, 420 * SS)
    img.resize((1280, 720), Image.LANCZOS).save(os.path.join(DEMO, "DemoBackdrop" + name + ".png"), optimize=True)


def rounded_gradient(size, box, radius, c1, c2):
    w, h = size
    grad = Image.new("RGB", (w, h))
    gp = grad.load()
    for y in range(h):
        for x in range(w):
            t = ((x - box[0]) / (box[2] - box[0]) * .6 + (y - box[1]) / (box[3] - box[1]) * .4)
            gp[x, y] = lerp(c1, c2, max(0, min(1, t)))
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle(box, radius=radius, fill=255)
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    out.paste(grad, (0, 0), mask)
    return out


def logo(n, texts, c1, c2):
    """Vignette de chaîne 480 × 270 (pastille en dégradé, texte en Sora) ; texts = {"": FR, "En": EN, "Pt": PT}."""
    for suffix, text in texts.items():
        W, H = 480 * SS, 270 * SS
        img = rounded_gradient((W, H), (28 * SS, 48 * SS, 452 * SS, 222 * SS), 36 * SS, c1, c2)
        d = ImageDraw.Draw(img)
        f = fit_font(BOLD, text, 360 * SS, 58 * SS, 30 * SS)
        d.text((240 * SS, 141 * SS), text, font=f, fill=(255, 255, 255), anchor="mm")
        img.resize((480, 270), Image.LANCZOS).save(os.path.join(DEMO, "DemoLive%d%s.png" % (n, suffix)), optimize=True)


def wide_tile():
    """Tuile large 310 × 150 et 620 × 300 : icône de l'app et « FluxTV Player » en Sora."""
    old = Image.open(os.path.join(ROOT, "Assets", "Wide310x150Logo.scale-200.png")).convert("RGB")
    c_tl, c_br = old.getpixel((4, 4)), old.getpixel((615, 295))
    mark = Image.open(os.path.join(ROOT, "Assets", "BrandMark.png")).convert("RGBA")
    for scale in (100, 200):
        k = scale / 100 * SS
        W, H = int(310 * k), int(150 * k)
        bg = Image.new("RGB", (W, H))
        px = bg.load()
        for y in range(H):
            for x in range(W):
                t = x / W * .6 + y / H * .4
                px[x, y] = lerp(c_tl, c_br, t)
        img = bg.convert("RGBA")
        d = ImageDraw.Draw(img)
        fb = ImageFont.truetype(BOLD, int(31 * k))
        fs = ImageFont.truetype(SEMI, int(31 * k))
        icon = int(56 * k)
        gap = int(14 * k)
        t1, t2 = "FluxTV", " Player"
        tw = fb.getlength(t1) + fs.getlength(t2)
        total = icon + gap + tw
        x0 = (W - total) / 2
        img.alpha_composite(mark.resize((icon, icon), Image.LANCZOS), (int(x0), int((H - icon) / 2)))
        tx = x0 + icon + gap
        cy = H / 2 + int(1 * k)
        d.text((tx, cy), t1, font=fb, fill=(238, 240, 255), anchor="lm")
        d.text((tx + fb.getlength(t1), cy), t2, font=fs, fill=(196, 190, 255), anchor="lm")
        out = img.convert("RGB").resize((310 * scale // 100, 150 * scale // 100), Image.LANCZOS)
        out.save(os.path.join(TILE, "Wide310x150Logo.scale-%d.png" % scale), optimize=True)


PAL = {
    "Ed": dict(top=(58, 40, 30), mid=(30, 21, 17), sun=(232, 140, 62), accent=(200, 160, 120), deco="cables", seed=11),
    "Sintel": dict(top=(84, 30, 44), mid=(44, 16, 28), sun=(247, 192, 112), deco="snow", seed=12),
    "Glass": dict(top=(66, 52, 96), mid=(34, 26, 54), sun=(250, 214, 120), deco="frames", seed=13),
    "Cosmos": dict(top=(34, 50, 82), mid=(16, 24, 44), sun=(236, 232, 214), deco="stars", seed=14),
    "Hero": dict(top=(72, 72, 84), mid=(36, 36, 44), sun=(228, 72, 64), deco="strokes", seed=15),
    "Spring": dict(top=(20, 70, 64), mid=(8, 36, 34), sun=(170, 236, 206), deco="fireflies", seed=16),
    "Coffee": dict(top=(96, 58, 40), mid=(50, 28, 20), sun=(244, 198, 128), deco="steam", seed=17),
    "Sprite": dict(top=(36, 84, 46), mid=(14, 42, 22), sun=(232, 76, 60), deco="spots", seed=18),
    "Charge": dict(top=(20, 50, 60), mid=(8, 26, 32), sun=(92, 214, 232), deco="bolt", seed=19),
    "Wing": dict(top=(44, 70, 140), mid=(18, 28, 66), sun=(255, 150, 70), deco="trail", seed=20),
    "Caminandes": dict(top=(92, 156, 206), mid=(40, 92, 120), sun=(255, 226, 140), deco="snow", seed=21),
    "Caminandes1": dict(top=(214, 150, 90), mid=(110, 64, 36), sun=(255, 232, 168), deco="road", seed=22),
    "Caminandes2": dict(top=(96, 164, 214), mid=(44, 98, 126), sun=(255, 226, 140), deco="fence", seed=23),
    "Caminandes3": dict(top=(150, 186, 214), mid=(70, 104, 132), sun=(255, 244, 214), deco="snow", seed=24),
}

if __name__ == "__main__":
    what = sys.argv[2] if len(sys.argv) > 2 else "all"
    if what in ("all", "posters"):
        # « ANIMATION » : même mot en français et en anglais (une seule affiche), « ANIMAÇÃO » en portugais (…Pt.png)
        def A(years):
            return {"": "ANIMATION · " + years, "Pt": "ANIMAÇÃO · " + years}
        poster("Ed", "ELEPHANTS DREAM", None, PAL["Ed"], A("2006"))
        poster("Sintel", "SINTEL", None, PAL["Sintel"], A("2010"))
        poster("Glass", "GLASS HALF", None, PAL["Glass"], A("2015"))
        poster("Cosmos", ["COSMOS", "LAUNDROMAT"], None, PAL["Cosmos"], A("2015"))
        poster("Hero", "HERO", None, PAL["Hero"], A("2018"))
        poster("Spring", "SPRING", None, PAL["Spring"], A("2019"))
        poster("Coffee", "COFFEE RUN", None, PAL["Coffee"], A("2020"))
        poster("Sprite", "SPRITE FRIGHT", None, PAL["Sprite"], A("2021"))
        poster("Charge", "CHARGE", None, PAL["Charge"], A("2022"))
        poster("Wing", "WING IT!", None, PAL["Wing"], A("2023"))
        poster("Caminandes", "CAMINANDES", None, PAL["Caminandes"], A("2013 – 2016"))
    if what in ("all", "backdrops"):
        for k in ["Ed", "Sintel", "Glass", "Cosmos", "Hero", "Spring", "Coffee", "Sprite", "Charge", "Wing",
                  "Caminandes1", "Caminandes2", "Caminandes3"]:
            backdrop(k, PAL[k])
    if what in ("all", "logos"):
        logo(1, {"": "DIRECT", "En": "LIVE", "Pt": "AO VIVO"}, (239, 61, 93), (164, 36, 73))
        logo(2, {"": "CINÉ LIBRE", "En": "OPEN CINEMA", "Pt": "CINEMA LIVRE"}, (51, 80, 220), (94, 37, 185))
        logo(3, {"": "ANIMATION", "Pt": "ANIMAÇÃO"}, (12, 145, 132), (6, 97, 72))
        logo(4, {"": "FANTASTIQUE", "En": "FANTASY", "Pt": "FANTASIA"}, (168, 85, 247), (112, 26, 117))
        logo(5, {"": "CINÉ SF", "En": "SCI-FI", "Pt": "SCI-FI"}, (56, 189, 248), (29, 78, 216))
        logo(6, {"": "MULTILINGUE", "En": "MULTILINGUAL", "Pt": "MULTILÍNGUE"}, (251, 146, 60), (194, 65, 12))
        logo(7, {"": "RÊVES", "En": "DREAMS", "Pt": "SONHOS"}, (244, 114, 182), (157, 23, 77))
        logo(8, {"": "JEUNESSE", "En": "KIDS", "Pt": "INFANTIL"}, (245, 158, 11), (217, 70, 39))
        logo(9, {"": "RÉGIE", "En": "STUDIO", "Pt": "ESTÚDIO"}, (100, 116, 139), (51, 65, 85))
        logo(10, {"": "HORS LIGNE", "En": "OFFLINE", "Pt": "OFFLINE"}, (124, 108, 246), (166, 47, 191))
    if what in ("all", "tile"):
        wide_tile()
