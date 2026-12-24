using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace FluxTV.Core
{
    /// <summary>Sauvegarde lue (<see cref="Backup.Read"/>), à ajouter à la bibliothèque (<see cref="LibraryData.Restore"/>).</summary>
    public sealed class BackupContent
    {
        /// <summary>Données de chaque source, sous le début de son empreinte (<see cref="Backup.Mark"/>).</summary>
        public readonly Dictionary<string, LibraryData> Sources = new Dictionary<string, LibraryData>(StringComparer.Ordinal);
        /// <summary>Langues retenues dans le lecteur (null : aucune) ; sous-titres : « off » s'ils sont désactivés.</summary>
        public string AudioLanguage, SubtitleLanguage;
        /// <summary>Favoris, reprises et contenus de l'historique lus.</summary>
        public int Count;

        internal LibraryData Of(string mark) => Sources.TryGetValue(mark, out var lib) ? lib : Sources[mark] = new LibraryData();
    }

    /// <summary>
    /// Sauvegarde des favoris, reprises, historique et « vus », dans le fichier que lisent toutes les apps FluxTV (« format » 2).
    /// Elle ne contient ni l'adresse du fournisseur, ni les identifiants, ni le code parental : seulement le début de l'empreinte
    /// des sources.
    /// </summary>
    public static class Backup
    {
        public const string FileName = "fluxtv-sauvegarde.json";
        public const int MaxBytes = 4 * 1024 * 1024;

        /// <summary>Empreinte notée dans une sauvegarde : ses 12 premiers caractères, comme les autres apps.</summary>
        public static string Mark(string fingerprint) =>
            fingerprint == null ? "" : fingerprint.Length > 12 ? fingerprint.Substring(0, 12) : fingerprint;

        /// <summary>Résultat d'une restauration, à afficher (null : fichier illisible).</summary>
        public static string Result(int? count) =>
            count == null ? Tr.T("Ce fichier n’est pas une sauvegarde FluxTV lisible.", "This file isn’t a readable FluxTV backup.")
            : count == 0 ? Tr.T("Aucun favori ni reprise dans ce fichier.", "No favorites or watch progress in this file.")
            : Format.Count(count.Value, "élément restauré", "éléments restaurés", "item restored", "items restored", "item restaurado", "itens restaurados");

        // ───────────────────────────── Écriture ─────────────────────────────

        /// <summary>Objet JSON écrit champ par champ ; un champ sans valeur est laissé de côté.</summary>
        sealed class Fields
        {
            readonly List<string> parts = new List<string>();

            public void Add(string key, string value) { if (!string.IsNullOrEmpty(value)) Raw(key, Json.Quote(value)); }
            public void Add(string key, long? value) { if (value != null) Raw(key, value.Value.ToString(CultureInfo.InvariantCulture)); }
            public void Raw(string key, string json) => parts.Add(Json.Quote(key) + ":" + json);
            public bool IsEmpty => parts.Count == 0;
            public override string ToString() => "{" + string.Join(",", parts) + "}";
        }

        static string List(IEnumerable<string> json) => "[" + string.Join(",", json) + "]";

        /// <summary>
        /// Contenu du fichier : les données de la source en place à la racine, celles des autres sources dans « others ».
        /// <paramref name="live"/> : catégories du direct (leur ordre est noté par nom, comme sur Android).
        /// </summary>
        public static string Make(LibraryData lib, IEnumerable<Category> live, string audio, string subtitles, DateTimeOffset now)
        {
            var favorites = new List<string>();
            var history = new List<string>();
            var others = new Fields();
            var root = new Fields();
            root.Add("app", "FluxTV");
            root.Add("format", 2);
            root.Add("exported", now.ToUnixTimeSeconds());
            root.Add("source", Mark(lib.SourceId));
            var next = new List<string>();
            foreach (var s in lib.BySource())
            {
                var mark = Mark(s.Key);
                favorites.AddRange(s.Value.Favorites.Select(r => Entry(r, mark, null)));
                // L'historique n'a pas d'heures : celle de la reprise, toujours au moins une seconde avant le contenu précédent
                // (l'ordre est gardé)
                var at = now.AddSeconds(1);
                foreach (var r in s.Value.History)
                {
                    var paused = s.Value.Positions.TryGetValue(r.Id, out var p) ? p.Updated : now;
                    at = at.AddSeconds(-1) < paused ? at.AddSeconds(-1) : paused;
                    history.Add(Entry(r, mark, at));
                }
                // « Épisode suivant » d'une série : lu par les apps Xbox et PC
                next.AddRange(s.Value.UpNext.Values.Select(r => Entry(r, mark, null)));
                if (mark != Mark(lib.SourceId))
                {
                    var other = new Fields();
                    AddContent(other, s.Value, mark);
                    if (!other.IsEmpty) others.Raw(mark, other.ToString());
                }
            }
            root.Raw("favorites", List(favorites));
            root.Raw("history", List(history));
            AddContent(root, lib, Mark(lib.SourceId));
            if (!others.IsEmpty) root.Raw("others", others.ToString());
            if (next.Count > 0) root.Raw("up_next", List(next));

            var settings = new Fields();
            settings.Raw("subs_off", subtitles == "off" ? "true" : "false");
            settings.Add("audio_lang", audio);
            settings.Add("sub_lang", subtitles == "off" ? null : subtitles);
            settings.Raw("channel_choices", ChoicesOf(lib.Choices, live).ToString());
            root.Raw("settings", settings.ToString());
            return root.ToString();
        }

        /// <summary>Reprises, « vus » et dernier épisode regardé de chaque série.</summary>
        static void AddContent(Fields o, LibraryData lib, string mark)
        {
            string Number(double seconds) => ((long)(seconds * 1000)).ToString(CultureInfo.InvariantCulture);
            var positions = new Fields();
            foreach (var p in lib.Positions)
                positions.Raw(p.Key, List(new[] { Number(p.Value.Position), Number(p.Value.Duration), p.Value.Updated.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture), Json.Quote(mark) }));
            if (!positions.IsEmpty) o.Raw("positions", positions.ToString());
            if (lib.Watched.Count > 0) o.Raw("watched", List(lib.Watched.Select(Json.Quote)));
            var series = new Fields();
            foreach (var r in lib.History.Where(r => r.Kind == ContentKind.Episode && r.SeriesId != null).GroupBy(r => r.SeriesId)) series.Add(r.Key, r.First().Id);
            if (!series.IsEmpty) o.Raw("series", series.ToString());
        }

        static Fields ChoicesOf(CatalogChoices choices, IEnumerable<Category> live)
        {
            var o = new Fields();
            if (choices.Countries.Count > 0) o.Raw("countries", List(choices.Countries.OrderBy(c => c, StringComparer.Ordinal).Select(Json.Quote)));
            void Order(string key, IEnumerable<string> ids) { if (ids?.Any() == true) o.Raw(key, List(ids.Select(Json.Quote))); }
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var c in live ?? Enumerable.Empty<Category>()) names[c.Id ?? ""] = c.RawName;
            Order("order_live", choices.Order(ContentKind.Live)?.Where(names.ContainsKey).Select(id => names[id]));
            Order("order_vod", choices.Order(ContentKind.Movie)?.Select(id => "vod:" + id));
            Order("order_ser", choices.Order(ContentKind.Series)?.Select(id => "ser:" + id));
            return o;
        }

        static string Entry(ContentRef r, string mark, DateTimeOffset? at)
        {
            var o = new Fields();
            // Série d'un compte : la forme d'Android ; série d'une playlist (« m3us:… ») : la nôtre
            var account = r.Kind == ContentKind.Series && r.Id.StartsWith("ser:", StringComparison.Ordinal);
            o.Add("id", account ? "series:" + r.Id.Substring(4) : r.Id);
            o.Add("kind", LibraryData.KindNames[(int)r.Kind]);
            o.Add("name", r.Name);
            o.Add("src", mark);
            o.Add("url", account ? "fluxtv://series/" + r.Id.Substring(4) : AddressOf(r));
            o.Add("logo", XtreamParse.ValidImage(r.Image) != null && !CarriesAccount(r.Image) ? r.Image : null);
            o.Add("group", r.Group);
            o.Add("tvg", r.TvgId);
            o.Add("ua", r.UserAgent);
            o.Add("num", r.Num);
            o.Add("series", r.SeriesId);
            o.Add("show", r.SeriesName);
            o.Add("season", r.Season);
            o.Add("episode", r.Episode);
            o.Add("cat", r.CategoryId);
            if (r.Adult) o.Raw("adult", "true");
            o.Add("at", at?.ToUnixTimeMilliseconds());
            return o.ToString();
        }

        /// <summary>
        /// Adresse à noter : gabarit sans le compte ({H}, {U}, {P}), ou adresse de playlist si elle ne porte ni compte ni jeton.
        /// </summary>
        static string AddressOf(ContentRef r)
        {
            if (r.Url != null) return IsShareable(r.Url) ? r.Url : null;
            var id = r.NumericId;
            if (id == null) return null;
            switch (r.Kind)
            {
                case ContentKind.Live: return "{H}/live/{U}/{P}/" + id + ".ts";
                case ContentKind.Movie: return "{H}/movie/{U}/{P}/" + id + "." + (r.Ext ?? "mp4");
                case ContentKind.Episode: return "{H}/series/{U}/{P}/" + id + "." + (r.Ext ?? "mkv");
                default: return null;
            }
        }

        // ───────────────────────────── Lecture ─────────────────────────────

        /// <summary>
        /// Sauvegarde de n'importe quelle app FluxTV ; null si le fichier n'en est pas une. Ce qui n'y est pas connu est ignoré.
        /// <paramref name="source"/> : empreinte de la source en place ; <paramref name="live"/> : ses catégories du direct.
        /// </summary>
        public static BackupContent Read(byte[] file, string source, IEnumerable<Category> live)
        {
            if (file == null || file.Length > MaxBytes) return null;
            var root = Json.ParseObject(Encoding.UTF8.GetString(file, 0, file.Length).TrimStart('\uFEFF'));
            if (root == null || (root.Int("format") ?? 0) < 2 || (root.Arr("favorites") == null && root.Arr("history") == null && root.Obj("positions") == null)) return null;
            return new Reader(Mark(source)).Read(root, live);
        }

        sealed class Reader
        {
            readonly BackupContent found = new BackupContent();
            /// <summary>Source en place.</summary>
            readonly string mark;
            /// <summary>Contenus de playlist : chaque app calcule son propre identifiant d'après l'adresse.</summary>
            readonly Dictionary<string, string> ids = new Dictionary<string, string>(StringComparer.Ordinal);

            public Reader(string mark) => this.mark = mark;

            /// <summary>Source à qui est un contenu ; sans empreinte : celle en place.</summary>
            string Owner(string src) => string.IsNullOrEmpty(src) ? mark : Mark(src);

            string Own(string id) => ids.TryGetValue(id, out var own) ? own : id;

            public BackupContent Read(Dictionary<string, object> root, IEnumerable<Category> live)
            {
                foreach (var o in Objects(root, "favorites"))
                {
                    var r = Ref(o, out var lib);
                    if (r == null || lib.IsFavorite(r.Id)) continue;
                    lib.ToggleFavorite(r);
                    found.Count++;
                }
                // Du plus ancien au plus récent : l'ordre du fichier, sauf si les heures disent autre chose
                foreach (var h in Objects(root, "history").Select((o, i) => (Entry: o, At: o.Dbl("at") ?? -i)).OrderBy(h => h.At))
                {
                    var r = Ref(h.Entry, out var lib);
                    if (r == null || r.Kind == ContentKind.Series) continue;
                    lib.AddHistory(r);
                    found.Count++;
                }
                foreach (var o in Objects(root, "up_next"))
                    if (Ref(o, out var lib) is ContentRef r) lib.SetUpNext(r);
                ReadContent(root, null, root.Str("source"));
                foreach (var other in root.Obj("others") ?? new Dictionary<string, object>())
                    if (other.Value is Dictionary<string, object> o) ReadContent(o, other.Key, other.Key);
                ReadSettings(root.Obj("settings"), live, Owner(root.Str("source")) == mark);
                return found;
            }

            static IEnumerable<Dictionary<string, object>> Objects(Dictionary<string, object> o, string key) =>
                (o.Arr(key) ?? new List<object>()).OfType<Dictionary<string, object>>();

            /// <summary>Reprises (chacune porte sa source, sinon <paramref name="fallback"/>) et « vus » de <paramref name="src"/>.</summary>
            void ReadContent(Dictionary<string, object> o, string fallback, string src)
            {
                foreach (var p in o.Obj("positions") ?? new Dictionary<string, object>())
                {
                    if (!(p.Value is List<object> v) || !(Number(v, 0) is double at) || at <= 0) continue;
                    var owner = v.Count > 3 && v[3] is string s && s.Length > 0 ? s : fallback;
                    found.Of(Owner(owner)).Positions[Own(p.Key)] = new PlaybackPosition
                    {
                        Position = at / 1000, Duration = Math.Max(0, Number(v, 1) ?? 0) / 1000,
                        Updated = DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Max(0, Math.Min(MaxDate, Number(v, 2) ?? 0))),
                    };
                    found.Count++;
                }
                foreach (var id in (o.Arr("watched") ?? new List<object>()).OfType<string>())
                    if (id.Length > 0) found.Of(Owner(src)).Watched.Add(Own(id));
            }

            /// <summary>31 décembre 2200, en millisecondes : au-delà, l'heure notée n'en est pas une.</summary>
            const double MaxDate = 7289568000000;

            static double? Number(List<object> v, int i) => i < v.Count && v[i] is double d && !double.IsNaN(d) && !double.IsInfinity(d) ? d : (double?)null;

            void ReadSettings(Dictionary<string, object> settings, IEnumerable<Category> live, bool choices)
            {
                found.AudioLanguage = Language(settings.Str("audio_lang"));
                found.SubtitleLanguage = settings.Flag("subs_off") ? "off" : Language(settings.Str("sub_lang"));
                var c = settings.Obj("channel_choices");
                // Pays et ordre des catégories : ceux de la source de la sauvegarde, sans effet sur une autre
                if (c == null || !choices) return;
                List<string> Names(string key, string prefix) => (c.Arr(key) ?? new List<object>()).OfType<string>()
                    .Select(n => prefix != null && n.StartsWith(prefix, StringComparison.Ordinal) ? n.Substring(prefix.Length) : n).ToList();
                var byName = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var category in live ?? Enumerable.Empty<Category>())
                    if (!byName.ContainsKey(category.RawName)) byName[category.RawName] = category.Id;
                var kept = CatalogChoices.Default.WithCountries(Names("countries", null));
                kept = kept.WithOrder(Names("order_live", null).Where(byName.ContainsKey).Select(n => byName[n]).ToList(), ContentKind.Live);
                kept = kept.WithOrder(Names("order_vod", "vod:"), ContentKind.Movie);
                kept = kept.WithOrder(Names("order_ser", "ser:"), ContentKind.Series);
                if (!kept.IsEmpty) found.Of(mark).Choices = kept;
            }

            static string Language(string code) => code != null && code.Length <= 16 && Languages.Name(code) != null ? code : null;

            /// <summary>Contenu enregistré, et les données de sa source où le ranger (null : illisible, ou d'un genre inconnu ici).</summary>
            ContentRef Ref(Dictionary<string, object> o, out LibraryData lib)
            {
                lib = null;
                var id = o.Str("id");
                if (id == null || Ids.IsReplay(id)) return null;
                var noted = o.Str("url");
                // Gabarit d'un compte, ou adresse propre à une app : refaite avec la source
                var url = noted == null || noted.Contains("{") || noted.StartsWith("fluxtv:", StringComparison.Ordinal) ? null : noted;
                var seriesId = o.Str("series");
                if (id.StartsWith("series:", StringComparison.Ordinal))
                {
                    // Numéro : série d'un compte ; empreinte : série d'une playlist
                    seriesId = seriesId ?? id.Substring(7);
                    id = (Ids.NumericPart(id) != null ? "ser:" : "m3us:") + id.Substring(7);
                }
                else if (id.StartsWith("u:", StringComparison.Ordinal) && url != null)
                {
                    var own = Ids.FromUrl(url);
                    ids[id] = own;
                    id = own;
                }
                var name = o.Str("name") ?? "";
                var kind = KindOf(o.Str("kind"), id, url, name);
                if (kind == ContentKind.Other) return null;
                var marker = kind == ContentKind.Episode ? M3U.EpisodeMarker(name) : null;
                var show = o.Str("show") ?? (kind == ContentKind.Series ? name : kind == ContentKind.Episode ? marker?.Show ?? o.Str("group") : null);
                lib = found.Of(Owner(o.Str("src")));
                // Film ou série dont la catégorie n'est pas notée (Android) : l'app la cherche une fois dans les listes
                if (kind != ContentKind.Live && o.Str("cat") == null && !o.Flag("adult")) lib.AdultMarked = false;
                return new ContentRef
                {
                    Id = id,
                    Kind = kind,
                    // « Brumes S02E05 Titre » (Android) : écrit comme ici, la série étant déjà affichée au-dessus
                    Name = marker != null && o.Str("show") == null ? EpisodeName(marker) : name,
                    Image = XtreamParse.ValidImage(o.Str("logo")),
                    Group = o.Str("group"),
                    Ext = kind == ContentKind.Movie || kind == ContentKind.Episode ? M3U.ExtensionOf(noted ?? "", null) : null,
                    SeriesId = seriesId,
                    SeriesName = show,
                    Season = o.Int("season") ?? marker?.Season,
                    Episode = o.Int("episode") ?? marker?.Episode,
                    Url = url,
                    UserAgent = o.Str("ua"),
                    TvgId = o.Str("tvg"),
                    Num = o.Int("num"),
                    CategoryId = o.Str("cat"),
                    Adult = o.Flag("adult"),
                };
            }

            static string EpisodeName(M3U.Marker m) =>
                string.Format(CultureInfo.InvariantCulture, "S{0:00}E{1:00}", m.Season, m.Episode) + (m.Title == null ? "" : " · " + m.Title);

            static ContentKind KindOf(string kind, string id, string url, string name)
            {
                var known = Array.IndexOf(LibraryData.KindNames, kind);
                if (known >= 0) return (ContentKind)known;
                switch (id.Split(':')[0])
                {
                    case "live": return ContentKind.Live;
                    case "vod": return ContentKind.Movie;
                    case "ep": return ContentKind.Episode;
                    case "ser": case "m3us": return ContentKind.Series;
                }
                if (url == null) return ContentKind.Other;
                switch (M3U.KindOf(new M3UEntry { Name = name, Url = url }))
                {
                    case M3U.EntryKind.Movie: return ContentKind.Movie;
                    case M3U.EntryKind.Episode: return ContentKind.Episode;
                    default: return ContentKind.Live;
                }
            }
        }

        // ───────────────────────────── Ce qui peut sortir de l'appareil ─────────────────────────────

        static readonly HashSet<string> Secrets = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "token", "auth", "auth_key", "authkey", "auth_token", "authtoken", "access_token", "play_token", "sign", "signature", "wmsauthsign",
            "hdnts", "hdnea", "expires", "expiry", "username", "password", "user", "pass", "key", "apikey", "api_key", "mac", "sid", "session",
            "sessionid", "hash", "secret", "login", "email", "st", "policy",
        };

        /// <summary>L'adresse porte un compte ou un jeton connu (« moi:code@hôte », « ?token=… », « /live/moi/code/123 »).</summary>
        public static bool CarriesAccount(string url)
        {
            int q = url.IndexOf('?');
            var parts = (q < 0 ? url : url.Substring(0, q)).Split('/');
            // …/moi/code/123.ts, …/live/moi/code/123.ts, …/timeshift/moi/code/60/2026-…/123.ts
            var last = parts[parts.Length - 1].Split('.')[0];
            if (last.Length > 0 && last.All(Ids.IsAsciiDigit)
                && (parts.Length == 6 || parts.Any(p => p == "live" || p == "movie" || p == "series" || p == "timeshift"))) return true;
            int host = url.IndexOf("://", StringComparison.Ordinal) + 3;
            if (host >= 3)
            {
                int end = url.IndexOfAny(new[] { '/', '?' }, host);
                int at = url.LastIndexOf('@', end < 0 ? url.Length - 1 : end - 1);
                if (at > host && url.Substring(host, at - host).Any(c => c != ':')) return true;
            }
            return q >= 0 && url.Substring(q + 1).Split('#')[0].Split('&').Any(p =>
            {
                var pair = p.Split(new[] { '=' }, 2);
                if (pair.Length < 2 || pair[1].Length == 0) return false;
                var name = pair[0];
                try { name = Uri.UnescapeDataString(name); }
                catch (UriFormatException) { }
                return Secrets.Contains(name.Trim());
            });
        }

        /// <summary>Ni compte ni jeton, même sous un nom inconnu (« ?k=… ») ou dans le chemin (« /play/8f3a…/tf1 »). Dans le doute, non.</summary>
        public static bool IsShareable(string url)
        {
            int host = url.IndexOf("://", StringComparison.Ordinal) + 3;
            if (host < 3 || url.IndexOf('?') >= 0 || CarriesAccount(url)) return false;
            return !url.Substring(host).Split('/').Skip(1).Any(p => p.Length >= 16 && p.IndexOf('.') < 0 && p.Any(char.IsDigit) && p.Any(char.IsLetter));
        }
    }

    public sealed partial class LibraryData
    {
        /// <summary>Données de chaque source : celle en place, puis les autres (empreinte vide : pas encore rattachées à une source).</summary>
        internal IEnumerable<KeyValuePair<string, LibraryData>> BySource() =>
            new[] { new KeyValuePair<string, LibraryData>(SourceId, this) }.Concat(others);

        /// <summary>
        /// Ajoute une sauvegarde à ce qui est déjà là, source par source : rien n'est remplacé, sauf une reprise plus ancienne que
        /// celle de la sauvegarde.
        /// </summary>
        public void Restore(BackupContent found)
        {
            foreach (var s in found.Sources)
            {
                if (s.Key == Backup.Mark(SourceId)) Merge(s.Value);
                // Autre source : avec ce qu'on a déjà d'elle ; pas encore utilisée ici, elle les retrouvera (voir Release)
                else Keep(others.Keys.FirstOrDefault(k => Backup.Mark(k) == s.Key) ?? s.Key, s.Value);
            }
        }
    }
}
