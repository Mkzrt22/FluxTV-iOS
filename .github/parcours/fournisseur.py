#!/usr/bin/env python3
"""
Faux fournisseur pour les essais automatiques : comptes Xtream et playlist M3U inventés, mires fabriquées sur place.
Rien d'extérieur, aucun vrai contenu ; il n'écoute que sur cette machine (127.0.0.1).
Compte : « essai » / « essai ». La chaîne « Coupure » s'interrompt toutes les 20 s, « Figée » cesse d'envoyer sans fermer, « Refusée » ne répond qu'une erreur.

  python3 fournisseur.py <dossier des mires> [port]
"""
import http.server, json, os, struct, subprocess, sys, time, zlib
from datetime import datetime, timedelta, timezone
from urllib.parse import parse_qs, urlparse
from xml.sax.saxutils import escape

DOSSIER, PORT = os.path.abspath(sys.argv[1]), int(sys.argv[2]) if len(sys.argv) > 2 else 8099
ADRESSE = f"http://127.0.0.1:{PORT}"
LIVE = [("1", "FR| ESSAI GÉNÉRAL"), ("2", "FR| ESSAI SPORT FHD"), ("3", "BR| ESSAI ABERTO"), ("4", "UK| TEST NEWS"), ("5", "Radios"), ("6", "XXX ADULT")]
CHAINES = [(100 + i, nom, rubrique) for i, (nom, rubrique) in enumerate([
    ("FR| Essai Un FHD", "1"), ("FR| Essai Deux HD", "1"), ("FR| Essai Trois 4K HEVC", "1"), ("FR| Coupure", "1"), ("FR| Figée", "1"),
    ("FR| Sport Essai 1 FHD", "2"), ("FR| Sport Essai 2 HD", "2"), ("BR| Canal Ensaio FHD [Dublado]", "3"), ("BR| Ensaio Notícias HD", "3"),
    ("UK| Test News HD", "4"), ("UK| Test Weather", "4"), ("Radio Essai", "5"), ("XXX Essai", "6"), ("FR| Refusée", "1")])]
CHAINES += [(200 + i, f"FR| Essai {i:02d} HD", "1") for i in range(4, 40)]
FILMS = [(500 + i, f"FR| Film d’essai {i} ({2000 + i}) [MULTI]", str(1 + i % 3)) for i in range(1, 25)]
SERIES = [(700 + i, f"FR| Série d’essai {i} ({2010 + i})", "1") for i in range(1, 9)]
PROGRAMMES = ["Journal", "Météo", "Magazine de la mer", "Le film du soir", "Documentaire : les phares", "Jeu en famille", "Match amical", "Concert"]


def mires():
    """Une chaîne (boucle MPEG-TS), un film MKV à deux langues et deux sous-titres, une radio."""
    def ff(sortie, *args):
        if not os.path.exists(f"{DOSSIER}/{sortie}"):
            subprocess.run(["ffmpeg", "-y", "-loglevel", "error", *args, f"{DOSSIER}/{sortie}"], check=True)
    os.makedirs(DOSSIER, exist_ok=True)
    for langue, texte in (("fr", "Sous-titre français"), ("pt", "Legenda em português")):
        with open(f"{DOSSIER}/{langue}.srt", "w", encoding="utf-8") as f:
            for i in range(120):
                f.write(f"{i + 1}\n00:{i * 5 // 60:02d}:{i * 5 % 60:02d},000 --> 00:{(i * 5 + 4) // 60:02d}:{(i * 5 + 4) % 60:02d},000\n{texte} n° {i + 1}\n\n")
    x264 = ["-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-g", "50", "-b:v", "1200k"]
    ff("chaine.ts", "-f", "lavfi", "-i", "testsrc2=s=1280x720:r=25:d=60", "-f", "lavfi", "-i", "sine=440:d=60", *x264, "-c:a", "aac", "-shortest")
    ff("film.mkv", "-f", "lavfi", "-i", "testsrc2=s=1280x720:r=25:d=600", "-f", "lavfi", "-i", "sine=330:d=600", "-f", "lavfi", "-i", "sine=550:d=600",
       "-i", f"{DOSSIER}/fr.srt", "-i", f"{DOSSIER}/pt.srt", "-map", "0", "-map", "1", "-map", "2", "-map", "3", "-map", "4", *x264, "-c:a", "aac", "-c:s", "srt",
       "-metadata:s:a:0", "language=fra", "-metadata:s:a:1", "language=por", "-metadata:s:s:0", "language=fra", "-metadata:s:s:1", "language=por", "-shortest")
    ff("radio.mp3", "-f", "lavfi", "-i", "sine=262:d=60", "-b:a", "96k")


def png(graine, w=240, h=360):
    """Affiche : un dégradé de couleurs, différent pour chaque numéro."""
    a, b = (graine * 53 % 200, graine * 97 % 200, 120), (40, graine * 31 % 160, graine * 71 % 220)
    lignes = b"".join(b"\0" + bytes(a[c] + (b[c] - a[c]) * y // h for c in range(3)) * w for y in range(h))
    bloc = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    return b"\x89PNG\r\n\x1a\n" + bloc(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + bloc(b"IDAT", zlib.compress(lignes)) + bloc(b"IEND", b"")


def programme(chaine, debut, fin):
    """Émissions de 45 min, les mêmes à chaque appel."""
    n = int(debut.timestamp()) // 2700
    while n * 2700 < fin.timestamp():
        yield n, datetime.fromtimestamp(n * 2700, timezone.utc), PROGRAMMES[(n + chaine) % len(PROGRAMMES)]
        n += 1


class Fournisseur(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a):
        print(time.strftime("%H:%M:%S"), self.command, self.path.split("?")[0], parse_qs(urlparse(self.path).query).get("action", [""])[0], flush=True)

    def rend(self, corps, genre="application/json", code=200):
        corps = corps if isinstance(corps, bytes) else (corps if isinstance(corps, str) else json.dumps(corps, ensure_ascii=False)).encode()
        self.send_response(code)
        self.send_header("Content-Type", genre)
        self.send_header("Content-Length", str(len(corps)))
        self.end_headers()
        self.wfile.write(corps)

    def do_GET(self):
        url = urlparse(self.path)
        q = {k: v[0] for k, v in parse_qs(url.query).items()}
        parts = url.path.strip("/").split("/")
        try:
            if parts[0] == "image": return self.rend(png(int(parts[1])), "image/png")
            if parts[0] in ("live", "movie", "series", "timeshift"): return self.flux(parts)
            if q.get("username") != "essai" or q.get("password") != "essai": return self.rend({"user_info": {"auth": 0}})
            if parts[0] == "player_api.php": return self.rend(self.api(q))
            if parts[0] == "xmltv.php": return self.rend(self.guide(), "application/xml")
            if parts[0] == "get.php": return self.rend(self.playlist(), "audio/x-mpegurl")
            self.rend("", code=404)
        except (BrokenPipeError, ConnectionResetError): pass

    def api(self, q):
        action, maintenant = q.get("action"), datetime.now(timezone.utc)
        rubriques = lambda noms: [{"category_id": i, "category_name": n, "parent_id": 0} for i, n in noms]
        if action == "get_live_categories": return rubriques(LIVE)
        if action == "get_live_streams":
            return [{"num": n + 1, "name": nom, "stream_type": "radio_streams" if c == "5" else "live", "stream_id": i, "stream_icon": f"{ADRESSE}/image/{i}",
                     "epg_channel_id": f"essai{i}", "category_id": c, "tv_archive": int(i % 2 == 0), "tv_archive_duration": 3} for n, (i, nom, c) in enumerate(CHAINES)]
        if action == "get_vod_categories": return rubriques([("1", "FR| ACTION"), ("2", "FR| FAMILLE"), ("3", "BR| LANÇAMENTOS")])
        if action == "get_vod_streams":
            return [{"num": n + 1, "name": nom, "stream_id": i, "stream_icon": f"{ADRESSE}/image/{i}", "rating": str(5 + i % 5), "added": str(1700000000 + i),
                     "category_id": c, "container_extension": "mkv"} for n, (i, nom, c) in enumerate(FILMS)]
        if action == "get_series_categories": return rubriques([("1", "FR| SÉRIES")])
        if action == "get_series":
            return [{"num": n + 1, "name": nom, "series_id": i, "cover": f"{ADRESSE}/image/{i}", "plot": "Une série pour les essais.", "genre": "Drame",
                     "rating": "7", "category_id": c} for n, (i, nom, c) in enumerate(SERIES)]
        if action == "get_vod_info":
            i = int(q["vod_id"])
            return {"info": {"plot": "Un film fabriqué pour les essais : une mire, deux langues et deux sous-titres. " * 6, "genre": "Essai", "director": "Personne",
                             "cast": "Une mire, Un bip", "duration_secs": 600, "rating": "7.2", "releasedate": "2020-01-01", "movie_image": f"{ADRESSE}/image/{i}"},
                    "movie_data": {"stream_id": i, "name": next(f[1] for f in FILMS if f[0] == i), "container_extension": "mkv"}}
        if action == "get_series_info":
            i = int(q["series_id"])
            return {"info": {"name": next(s[1] for s in SERIES if s[0] == i), "plot": "Une série pour les essais.", "cover": f"{ADRESSE}/image/{i}"},
                    "episodes": {str(s): [{"id": str(i * 100 + s * 10 + e), "episode_num": e, "season": s, "title": f"Épisode {e}", "container_extension": "mkv",
                                           "info": {"duration_secs": 600, "plot": f"L’épisode {e} de la saison {s}."}} for e in range(1, 5)] for s in (1, 2)}}
        if action in ("get_short_epg", "get_simple_data_table"):
            i = int(q["stream_id"])
            base = maintenant - timedelta(days=3 if action == "get_simple_data_table" else 0)
            import base64
            code = lambda t: base64.b64encode(t.encode()).decode()
            liste = [{"id": str(n), "title": code(t), "description": code("Une émission pour les essais."), "start": d.strftime("%Y-%m-%d %H:%M:%S"),
                      "end": (d + timedelta(minutes=45)).strftime("%Y-%m-%d %H:%M:%S"), "start_timestamp": str(int(d.timestamp())),
                      "stop_timestamp": str(int(d.timestamp()) + 2700), "has_archive": int(i % 2 == 0 and d < maintenant)}
                     for n, d, t in programme(i, base, maintenant + timedelta(days=1))]
            return {"epg_listings": liste if action == "get_simple_data_table" else liste[:int(q.get("limit", 4))]}
        return {"user_info": {"username": "essai", "password": "essai", "auth": 1, "status": "Active", "exp_date": str(int(time.time()) + 90 * 86400), "is_trial": "0",
                              "active_cons": "0", "max_connections": "2", "allowed_output_formats": ["m3u8", "ts"]},
                "server_info": {"url": "127.0.0.1", "port": str(PORT), "server_protocol": "http", "timezone": "UTC", "timestamp_now": int(time.time()),
                                "time_now": maintenant.strftime("%Y-%m-%d %H:%M:%S")}}

    def guide(self):
        maintenant, date = datetime.now(timezone.utc), lambda d: d.strftime("%Y%m%d%H%M%S +0000")
        out = ['<?xml version="1.0" encoding="UTF-8"?><tv>'] + [f'<channel id="essai{i}"><display-name>{escape(n)}</display-name></channel>' for i, n, _ in CHAINES]
        for i, _, _ in CHAINES:
            out += [f'<programme start="{date(d)}" stop="{date(d + timedelta(minutes=45))}" channel="essai{i}"><title>{escape(t)}</title><desc>Une émission pour les essais.</desc></programme>'
                    for _, d, t in programme(i, maintenant - timedelta(days=1), maintenant + timedelta(days=2))]
        return "\n".join(out) + "</tv>"

    def playlist(self):
        rubriques = dict(LIVE)
        return f'#EXTM3U url-tvg="{ADRESSE}/xmltv.php?username=essai&password=essai"\n' + "".join(
            f'#EXTINF:-1 tvg-id="essai{i}" tvg-logo="{ADRESSE}/image/{i}" group-title="{rubriques[c]}",{n}\n{ADRESSE}/live/essai/essai/{i}.ts\n' for i, n, c in CHAINES)

    def flux(self, parts):
        numero, _, genre = parts[-1].partition(".")
        if parts[0] in ("movie", "series"): return self.fichier(f"{DOSSIER}/film.mkv", "video/x-matroska")
        if genre == "m3u8": return self.rend("", code=404)          # ce fournisseur ne connaît que le TS : l'app doit y passer seule
        if numero == "113": return self.rend("", code=403)
        source = "radio.mp3" if numero == "111" else "chaine.ts"
        lecteur = subprocess.Popen(["ffmpeg", "-loglevel", "quiet", "-re", "-stream_loop", "-1", "-i", f"{DOSSIER}/{source}", "-c", "copy",
                                    "-f", "mp3" if source.endswith("mp3") else "mpegts", "-"], stdout=subprocess.PIPE)
        self.send_response(200)
        self.send_header("Content-Type", "audio/mpeg" if source.endswith("mp3") else "video/mp2t")
        self.end_headers()
        debut = time.time()
        try:
            while bloc := lecteur.stdout.read(16384):
                if numero == "103" and time.time() - debut > 20: return
                if numero == "104" and time.time() - debut > 20: time.sleep(600)
                self.wfile.write(bloc)
        finally: lecteur.kill()

    def fichier(self, chemin, genre):
        taille = os.path.getsize(chemin)
        plage = self.headers.get("Range", "")
        debut, _, fin = plage[6:].partition("-") if plage.startswith("bytes=") else ("0", "", "")
        debut, fin = int(debut or 0), int(fin or taille - 1)
        self.send_response(206 if plage else 200)
        self.send_header("Content-Type", genre)
        self.send_header("Accept-Ranges", "bytes")
        self.send_header("Content-Length", str(fin - debut + 1))
        if plage: self.send_header("Content-Range", f"bytes {debut}-{fin}/{taille}")
        self.end_headers()
        with open(chemin, "rb") as f:
            f.seek(debut)
            while (reste := fin + 1 - f.tell()) > 0: self.wfile.write(f.read(min(65536, reste)))


mires()
serveur = http.server.ThreadingHTTPServer(("127.0.0.1", PORT), Fournisseur)
serveur.daemon_threads = True
print("prêt", ADRESSE, flush=True)
serveur.serve_forever()
