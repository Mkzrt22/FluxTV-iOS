#!/usr/bin/env python3
"""
Visuels de FluxTV, fabriqués à partir des images générées avec Higgsfield.

    python3 Design/visuels.py             # tous les visuels de l'app et le fond des captures
    python3 Design/visuels.py --planche   # en plus : planche de contrôle Design/planche.png

Sources : Design/Sources/<nom>.png ou .jpg, une image par visuel, choisie dans l'historique
Higgsfield (identifiant et adresse d'origine dans Design/Sources/sources.json) :

    icone          1:1   icône, fond plein jusqu'aux bords, sans coins arrondis
    symbole        1:1   symbole seul, fond transparent (ou noir : il est détouré ici)
    panorama       21:9  rubans de lumière : Top Shelf, icône Apple TV, bienvenue iPad / Apple TV
    portrait       9:16  rubans de lumière : bienvenue iPhone, fond des captures App Store
    affiche-tos, affiche-bbb, affiche-open   2:3   affiches sans texte
    fond-tos, fond-bbb                        16:9  images de fond sans texte
    illustrations  1:1   neuf objets 3D en grille 3 × 3, fond transparent

Une source absente laisse ses visuels tels quels. Titres posés avec les polices de l'app (Sora,
Manrope), en français et en anglais ; tailles exactes d'Apple pour les icônes et l'Apple TV.
Demande Pillow et numpy (sur le Mac : pip3 install pillow numpy).
"""
import json
import math
import os
import sys

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

ICI = os.path.dirname(os.path.abspath(__file__))
RACINE = os.path.dirname(ICI)
SOURCES = os.path.join(ICI, "Sources")
RES = os.path.join(RACINE, "App", "Resources")
PARTAGE = os.path.join(RES, "Shared.xcassets")
IOS = os.path.join(RES, "iOS.xcassets")
TV = os.path.join(RES, "tvOS.xcassets", "App Icon & Top Shelf Image.brandassets")
POLICES = os.path.join(RES, "Fonts")
FOND_CAPTURES = os.path.join(RACINE, "AppStore", "Captures", "fond.jpg")

L = Image.Resampling.LANCZOS

# Couleurs de l'app (Theme.swift)
ABYSS = (4, 4, 13)
TEXTE = (241, 242, 255)
TEXTE_DOUX = (196, 200, 230)
LAVANDE = (192, 132, 252)

# Cadrage de chaque source : point gardé au centre (x, y de 0 à 1) et zoom (1 = le plus large)
CADRAGE = {
    "icone": dict(zoom=1.0),
    "panorama": dict(x=0.5, y=0.5),
    "portrait": dict(x=0.5, y=0.5),
    "affiche-tos": dict(x=0.5, y=0.5),
    "affiche-bbb": dict(x=0.5, y=0.5),
    "affiche-open": dict(x=0.5, y=0.5),
    "fond-tos": dict(x=0.5, y=0.5),
    "fond-bbb": dict(x=0.5, y=0.5),
}

# Affiches : nom de l'image, source, titre, sous-titre (None : pas de version anglaise)
AFFICHES = [
    ("DemoPosterTos", "affiche-tos", "TEARS OF STEEL", "SCIENCE-FICTION · 2012"),
    ("DemoPosterTosEn", "affiche-tos", "TEARS OF STEEL", "SCIENCE FICTION · 2012"),
    ("DemoPosterBbb", "affiche-bbb", "BIG BUCK BUNNY", "ANIMATION · 2008"),
    ("DemoPosterOpen", "affiche-open", "OPEN MOVIES", "SÉRIE DE DÉMONSTRATION"),
    ("DemoPosterOpenEn", "affiche-open", "OPEN MOVIES", "DEMO SERIES"),
]

# Illustrations, dans l'ordre de la grille (ligne par ligne)
ILLUSTRATIONS = ["IllusRecherche", "IllusTV", "IllusClap", "IllusEpisodes", "IllusConnexion",
                 "IllusDirect", "IllusFavoris", "IllusAucunResultat", "IllusLapin"]

# Logos des chaînes de démo : nom de l'image, illustration, texte
CHAINES = [
    ("DemoLive1", "IllusDirect", "DIRECT"),
    ("DemoLive1En", "IllusDirect", "LIVE"),
    ("DemoLive2", "IllusClap", "CINÉ\nLIBRE"),
    ("DemoLive2En", "IllusClap", "OPEN\nCINEMA"),
    ("DemoLive3", "IllusLapin", "ANIMATION"),
]

faits = []


# ───────────────────────────── Outils ─────────────────────────────

def source(nom):
    for ext in (".png", ".jpg", ".jpeg", ".webp"):
        chemin = os.path.join(SOURCES, nom + ext)
        if os.path.exists(chemin):
            return Image.open(chemin).convert("RGBA")
    return None


def police(nom, taille):
    return ImageFont.truetype(os.path.join(POLICES, nom), max(8, round(taille)))


def cadrer(img, w, h, x=0.5, y=0.5, zoom=1.0):
    """Remplit w × h (comme « remplir » dans l'app) autour du point (x, y), puis réduit."""
    cw, ch = float(img.width), float(img.height)
    if cw / ch > w / h:
        cw = ch * w / h
    else:
        ch = cw * h / w
    cw, ch = cw / zoom, ch / zoom
    cx = min(max(x * img.width, cw / 2), img.width - cw / 2)
    cy = min(max(y * img.height, ch / 2), img.height - ch / 2)
    return img.resize((w, h), L, box=(cx - cw / 2, cy - ch / 2, cx + cw / 2, cy + ch / 2))


def cadrer_source(img, w, h, nom):
    return cadrer(img, w, h, **CADRAGE.get(nom, {}))


def detourer(img):
    """Fond transparent gardé tel quel ; sur fond noir, l'opacité vient de la lumière (lueurs, verre)."""
    a = np.asarray(img.convert("RGBA")).astype(np.float32) / 255
    if a[..., 3].min() < 0.98:
        return img.convert("RGBA")
    rgb = a[..., :3]
    alpha = rgb.max(axis=2)
    # Noir profond du fond : entièrement transparent ; au-delà, opacité progressive
    alpha = np.clip((alpha - 0.04) / 0.96, 0, 1)
    couleur = np.where(alpha[..., None] > 0, np.clip(rgb / np.maximum(alpha[..., None], 1e-4), 0, 1), 0)
    out = np.dstack([couleur, alpha]) * 255
    return Image.fromarray(out.round().astype(np.uint8), "RGBA")


def rogner(img, seuil=12):
    """Rogne les bords transparents."""
    boite = img.getchannel("A").point(lambda v: 255 if v > seuil else 0).getbbox()
    return img.crop(boite) if boite else img


def poser(img, w, h, hauteur_rel, x=0.5, y=0.5):
    """Image RGBA rognée, posée sur un calque transparent w × h, hauteur relative donnée."""
    obj = rogner(img)
    k = min(hauteur_rel * h / obj.height, 0.9 * w / obj.width)
    obj = obj.resize((max(1, round(obj.width * k)), max(1, round(obj.height * k))), L)
    calque = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    calque.alpha_composite(obj, (round(x * w - obj.width / 2), round(y * h - obj.height / 2)))
    return calque


def masque_icone(w, h, n=5.0, s=4):
    """Forme des icônes d'Apple (superellipse), anticrénelée."""
    W, H = w * s, h * s
    pts = []
    for i in range(720):
        t = 2 * math.pi * i / 720
        c, si = math.cos(t), math.sin(t)
        pts.append((W / 2 + W / 2 * math.copysign(abs(c) ** (2 / n), c),
                    H / 2 + H / 2 * math.copysign(abs(si) ** (2 / n), si)))
    m = Image.new("L", (W, H), 0)
    ImageDraw.Draw(m).polygon(pts, fill=255)
    return m.resize((w, h), L)


def degrade(w, h, debut, fin, couleur, a0, a1):
    """Voile vertical (de debut à fin, en part de la hauteur), opacité a0 → a1, adouci."""
    y = np.linspace(0, 1, h, dtype=np.float32)
    t = np.clip((y - debut) / max(1e-4, fin - debut), 0, 1)
    t = t * t * (3 - 2 * t)
    alpha = (a0 + (a1 - a0) * t) * 255
    a = np.repeat(alpha[:, None], w, axis=1)
    out = np.zeros((h, w, 4), dtype=np.uint8)
    out[..., :3] = couleur
    out[..., 3] = a.round().astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def halo(w, h, cx, cy, rx, ry, couleur, opacite):
    """Lueur elliptique douce (RGBA)."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    d = np.sqrt(((xx - cx * w) / (rx * w)) ** 2 + ((yy - cy * h) / (ry * h)) ** 2)
    a = np.clip(1 - d, 0, 1) ** 2 * opacite * 255
    out = np.zeros((h, w, 4), dtype=np.uint8)
    out[..., :3] = couleur
    out[..., 3] = a.round().astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def texte_espace(d, xy, texte, f, couleur, espace):
    """Texte à lettres espacées (Pillow n'a pas d'interlettrage)."""
    x, y = xy
    for c in texte:
        d.text((x, y), c, font=f, fill=couleur)
        x += f.getlength(c) + espace


def largeur_espace(texte, f, espace):
    return sum(f.getlength(c) for c in texte) + espace * (len(texte) - 1)


def taille_max(texte, nom, taille, largeur_max, espace_rel=0.0):
    """Plus grande police (jusqu'à « taille ») où chaque ligne tient dans la largeur."""
    while taille > 8:
        f = police(nom, taille)
        if all(largeur_espace(l, f, espace_rel * taille) <= largeur_max for l in texte.split("\n")):
            return f
        taille -= 1
    return police(nom, 8)


def ombre(calque, rayon, opacite=0.55, dy=0):
    """Ombre portée douce d'un calque RGBA."""
    a = calque.getchannel("A").point(lambda v: round(v * opacite))
    o = Image.new("RGBA", calque.size, (0, 0, 0, 0))
    o.putalpha(a)
    o = o.filter(ImageFilter.GaussianBlur(rayon))
    if dy:
        o = ImageChops.offset(o, 0, dy)
    return o


# ───────────────────────────── Écriture ─────────────────────────────

def ecrire(img, chemin, qualite=None):
    """PNG (ou JPEG si qualite) ; dans un .imageset, Contents.json suit le nom du fichier."""
    os.makedirs(os.path.dirname(chemin), exist_ok=True)
    if qualite:
        img.convert("RGB").save(chemin, quality=qualite, optimize=True, progressive=True, subsampling=0)
    else:
        img.save(chemin, optimize=True)
    faits.append(os.path.relpath(chemin, RACINE))


def imageset(dossier, nom, img, qualite=None, echelle=None):
    """Image d'un catalogue : remplace l'ancien fichier (PNG ou JPEG) et écrit Contents.json."""
    jeu = os.path.join(dossier, nom + ".imageset")
    os.makedirs(jeu, exist_ok=True)
    for f in os.listdir(jeu):
        if f.lower().endswith((".png", ".jpg", ".jpeg")):
            os.remove(os.path.join(jeu, f))
    fichier = nom + (".jpg" if qualite else ".png")
    ecrire(img, os.path.join(jeu, fichier), qualite)
    entree = {"filename": fichier, "idiom": "universal"}
    if echelle:
        entree["scale"] = echelle
    with open(os.path.join(jeu, "Contents.json"), "w") as f:
        json.dump({"images": [entree], "info": {"author": "xcode", "version": 1}}, f, indent=2)
        f.write("\n")


def calque_tv(pile, couche, nom_fichier, img):
    ecrire(img, os.path.join(TV, pile, couche + ".imagestacklayer", "Content.imageset", nom_fichier))


# ───────────────────────────── Visuels ─────────────────────────────

def icones(icone):
    carre = cadrer_source(icone, 1024, 1024, "icone").convert("RGB")
    ecrire(carre, os.path.join(IOS, "AppIcon.appiconset", "AppIcon-1024.png"))
    for nom, cote, echelle in (("BrandMark", 512, None), ("LaunchLogo", 360, "3x")):
        logo = cadrer_source(icone, cote, cote, "icone")
        logo.putalpha(masque_icone(cote, cote))
        imageset(PARTAGE, nom, logo, echelle=echelle)


def couleurs_coins(icone):
    """Couleurs des quatre coins de l'icône (haut gauche, haut droit, bas gauche, bas droit)."""
    a = np.asarray(icone.convert("RGB").resize((64, 64), L)).astype(np.float32)
    return [a[2:8, 2:8].mean((0, 1)), a[2:8, -8:-2].mean((0, 1)), a[-8:-2, 2:8].mean((0, 1)), a[-8:-2, -8:-2].mean((0, 1))]


def fond_icone_tv(w, h, coins, panorama):
    """Calque arrière de l'icône Apple TV : dégradé de l'icône, rubans du panorama par-dessus."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    u, v = (xx / (w - 1))[..., None], (yy / (h - 1))[..., None]
    hg, hd, bg, bd = coins
    fond = (1 - u) * (1 - v) * hg + u * (1 - v) * hd + (1 - u) * v * bg + u * v * bd
    img = Image.fromarray(fond.round().astype(np.uint8), "RGB")
    if panorama is not None:
        rubans = cadrer_source(panorama, w, h, "panorama").convert("RGB")
        img = Image.blend(img, ImageChops.screen(img, rubans), 0.55)
    return img


def icone_tv(icone, symbole, panorama):
    coins = couleurs_coins(icone)
    piles = [("App Icon.imagestack", 400, 240, "-1x.png"), ("App Icon.imagestack", 800, 480, "-2x.png"),
             ("App Icon - App Store.imagestack", 1280, 768, "-1x.png")]
    for pile, w, h, suffixe in piles:
        calque_tv(pile, "Back", "Back" + suffixe, fond_icone_tv(w, h, coins, panorama))
        calque_tv(pile, "Middle", "Middle" + suffixe, halo(w, h, 0.5, 0.5, 0.34, 0.5, LAVANDE, 0.5))
        avant = poser(symbole, w, h, 0.5)
        sortie = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        sortie.alpha_composite(ombre(avant, w * 0.012, 0.45, round(h * 0.02)))
        sortie.alpha_composite(avant)
        calque_tv(pile, "Front", "Front" + suffixe, sortie)


def top_shelf(panorama, symbole):
    for nom, dossier, w, h in (("TopShelf", "Top Shelf Image", 1920, 720), ("TopShelfWide", "Top Shelf Image Wide", 2320, 720)):
        for k in (1, 2):
            W, H = w * k, h * k
            img = cadrer_source(panorama, W, H, "panorama")
            img.alpha_composite(halo(W, H, 0.5, 0.5, 0.36, 0.62, ABYSS, 0.55))
            # Logo : symbole, puis « FluxTV » au-dessus du slogan
            calque = Image.new("RGBA", (W, H), (0, 0, 0, 0))
            d = ImageDraw.Draw(calque)
            f_nom = police("Sora-Bold.ttf", 0.21 * H)
            f_slogan = police("Manrope-SemiBold.ttf", 0.05 * H)
            slogan, esp = "TV EN DIRECT · FILMS · SÉRIES", 0.16 * 0.05 * H
            sym = poser(symbole, round(0.42 * H), round(0.42 * H), 1.0)
            l_txt = max(d.textlength("FluxTV", font=f_nom), largeur_espace(slogan, f_slogan, esp))
            ecart = 0.06 * H
            x0 = (W - (sym.width + ecart + l_txt)) / 2
            calque.alpha_composite(sym, (round(x0), round((H - sym.height) / 2)))
            xt = x0 + sym.width + ecart
            d.text((xt, H * 0.5 - 0.02 * H), "FluxTV", font=f_nom, fill=TEXTE, anchor="ls")
            texte_espace(d, (xt + 0.01 * H, H * 0.5 + 0.06 * H), slogan, f_slogan, TEXTE_DOUX, esp)
            img.alpha_composite(ombre(calque, 0.025 * H, 0.6, round(0.012 * H)))
            img.alpha_composite(calque)
            ecrire(img.convert("RGB"), os.path.join(TV, dossier + ".imageset", f"{nom}@{k}x.png"))


def bienvenue(panorama, portrait):
    if portrait is not None:
        imageset(PARTAGE, "WelcomePortrait", cadrer_source(portrait, 1170, 2080, "portrait"), qualite=84)
        fond = cadrer_source(portrait, 2160, 3840, "portrait")
        ecrire(fond, FOND_CAPTURES, 86)
    if panorama is not None:
        imageset(PARTAGE, "WelcomeLandscape", cadrer_source(panorama, 2400, 1350, "panorama"), qualite=84)


def affiche(src, nom_source, titre, sous_titre, w=720, h=1080):
    img = cadrer_source(src, w, h, nom_source)
    img.alpha_composite(degrade(w, h, 0.5, 1.0, ABYSS, 0.0, 0.94))
    calque = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(calque)
    f_titre = taille_max(titre, "Sora-Bold.ttf", 0.085 * w, 0.86 * w)
    d.text((w / 2, h * 0.865), titre, font=f_titre, fill=TEXTE, anchor="ms")
    f_sous = police("Manrope-SemiBold.ttf", 0.031 * w)
    esp = 0.2 * f_sous.size
    texte_espace(d, ((w - largeur_espace(sous_titre, f_sous, esp)) / 2, h * 0.905), sous_titre, f_sous, TEXTE_DOUX, esp)
    img.alpha_composite(ombre(calque, w * 0.012, 0.7))
    img.alpha_composite(calque)
    return img


def illustrations(grille):
    """Neuf objets de la grille 3 × 3, chacun recentré sur un carré transparent."""
    grille = detourer(grille)
    w, h = grille.size
    objets = {}
    for i, nom in enumerate(ILLUSTRATIONS):
        cx, cy = i % 3, i // 3
        case = grille.crop((cx * w // 3, cy * h // 3, (cx + 1) * w // 3, (cy + 1) * h // 3))
        obj = poser(case, 420, 420, 0.88)
        objets[nom] = obj
        imageset(PARTAGE, nom, obj)
    return objets


def chaines(objets):
    for nom, illus, texte in CHAINES:
        w, h = 480, 270
        img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        emb = poser(objets[illus], round(0.7 * h), round(0.7 * h), 1.0)
        d = ImageDraw.Draw(img)
        f = taille_max(texte, "Sora-Bold.ttf", 0.2 * h, 0.5 * w)
        lignes = texte.split("\n")
        lt = max(d.textlength(l, font=f) for l in lignes)
        ecart = 0.05 * w
        x0 = (w - (emb.width + ecart + lt)) / 2
        img.alpha_composite(emb, (round(x0), round((h - emb.height) / 2)))
        hl = f.size * 1.02
        y0 = h / 2 - hl * len(lignes) / 2
        for i, l in enumerate(lignes):
            d.text((x0 + emb.width + ecart, y0 + i * hl + f.size * 0.8), l, font=f, fill=TEXTE, anchor="ls")
        imageset(PARTAGE, nom, img)


def planche():
    """Planche de contrôle : les principaux visuels fabriqués, sur le fond de l'app."""
    elements = [
        (os.path.join(IOS, "AppIcon.appiconset", "AppIcon-1024.png"), 220),
        (os.path.join(PARTAGE, "BrandMark.imageset", "BrandMark.png"), 160),
        (os.path.join(TV, "App Icon - App Store.imagestack", "Back.imagestacklayer", "Content.imageset", "Back-1x.png"), 220),
        (os.path.join(TV, "Top Shelf Image Wide.imageset", "TopShelfWide@1x.png"), 220),
    ]
    for n in ("DemoPosterTos", "DemoPosterBbb", "DemoPosterOpen", "DemoBackdropTos", "DemoBackdropBbb",
              "WelcomePortrait", "WelcomeLandscape", "DemoLive1", "DemoLive2", "DemoLive3") + tuple(ILLUSTRATIONS):
        jeu = os.path.join(PARTAGE, n + ".imageset")
        if os.path.isdir(jeu):
            for f in sorted(os.listdir(jeu)):
                if f.endswith((".png", ".jpg")):
                    elements.append((os.path.join(jeu, f), 220 if not n.startswith("Illus") else 120))
    W, marge = 2000, 24
    lignes, ligne, x = [], [], marge
    for chemin, hauteur in elements:
        im = Image.open(chemin).convert("RGBA")
        im = im.resize((round(im.width * hauteur / im.height), hauteur), L)
        if x + im.width > W - marge and ligne:
            lignes.append(ligne)
            ligne, x = [], marge
        ligne.append(im)
        x += im.width + marge
    lignes.append(ligne)
    H = marge + sum(max(i.height for i in l) + marge for l in lignes)
    out = Image.new("RGBA", (W, H), (16, 16, 42, 255))
    y = marge
    for l in lignes:
        x = marge
        for im in l:
            out.alpha_composite(im, (x, y))
            x += im.width + marge
        y += max(i.height for i in l) + marge
    ecrire(out.convert("RGB"), os.path.join(ICI, "planche.png"))


def main():
    s = {n: source(n) for n in ("icone", "symbole", "panorama", "portrait", "affiche-tos", "affiche-bbb",
                                 "affiche-open", "fond-tos", "fond-bbb", "illustrations")}
    if s["symbole"] is not None:
        s["symbole"] = detourer(s["symbole"])
    if s["icone"] is not None:
        icones(s["icone"])
        if s["symbole"] is not None:
            icone_tv(s["icone"], s["symbole"], s["panorama"])
    if s["panorama"] is not None and s["symbole"] is not None:
        top_shelf(s["panorama"], s["symbole"])
    bienvenue(s["panorama"], s["portrait"])
    for nom, src, titre, sous_titre in AFFICHES:
        if s[src] is not None:
            imageset(PARTAGE, nom, affiche(s[src], src, titre, sous_titre), qualite=86)
    for nom, src in (("DemoBackdropTos", "fond-tos"), ("DemoBackdropBbb", "fond-bbb")):
        if s[src] is not None:
            imageset(PARTAGE, nom, cadrer_source(s[src], 1920, 1080, src), qualite=84)
    if s["illustrations"] is not None:
        chaines(illustrations(s["illustrations"]))
    if "--planche" in sys.argv:
        planche()
    print("\n".join(faits) if faits else "Aucune source dans Design/Sources : rien à faire.")


if __name__ == "__main__":
    main()
