using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FluxTV.Core
{
    public enum ContentKind { Live, Movie, Episode, Series, Other }

    /// <summary>
    /// Référence STABLE d'un contenu : c'est ce qui est enregistré dans les favoris, l'historique et
    /// les reprises. Jamais d'identifiants de compte dedans : l'adresse de lecture est reconstruite
    /// avec le compte courant.
    /// Identifiants : "live:123", "vod:456", "ep:789" (Xtream) ou "u:&lt;empreinte&gt;" (playlist M3U).
    /// </summary>
    public sealed class ContentRef
    {
        public string Id;
        public ContentKind Kind;
        public string Name;
        public string Image;
        public string Group;
        /// <summary>Extension du fichier (films et épisodes Xtream) : mp4, mkv…</summary>
        public string Ext;
        public string SeriesId;
        public string SeriesName;
        public int? Season;
        public int? Episode;
        /// <summary>Playlists M3U uniquement : adresse complète du flux.</summary>
        public string Url;
        public string UserAgent;
        public string TvgId;
        public int? Num;
        /// <summary>
        /// Contenu pour adultes (marqué par le fournisseur, ou d'après sa catégorie) : enregistré avec le favori, la reprise et
        /// l'historique, il reste masqué partout même quand les listes ne sont pas là.
        /// </summary>
        public bool Adult;
        /// <summary>Catégorie d'origine (celle de la série pour un épisode) : masquée, elle emporte aussi ce qui a été enregistré.</summary>
        public string CategoryId;

        public string NumericId => Ids.NumericPart(Id);

        public ContentRef Copy() => (ContentRef)MemberwiseClone();
    }

    /// <summary>Catégorie (TV, films ou séries), dans l'ordre du fournisseur.</summary>
    public sealed class Category
    {
        public string Id { get; }
        /// <summary>Nom nettoyé, prêt à afficher (« FR | SPORTS » → « Sports »).</summary>
        public string Name { get; }
        public string RawName { get; }
        /// <summary>Pays annoncé par le préfixe de son nom (<see cref="Countries"/>), ou null.</summary>
        public string Country { get; }
        public bool IsAdult { get; }

        public Category(string id, string rawName)
        {
            Id = id;
            RawName = rawName ?? "";
            Name = TextTools.CleanCategory(RawName, out var country);
            Country = country;
            IsAdult = TextTools.IsAdult(RawName);
        }
    }

    /// <summary>Chaîne en direct.</summary>
    public sealed class LiveChannel
    {
        public string Id { get; }
        /// <summary>stream_id Xtream (null en mode playlist M3U).</summary>
        public string StreamId { get; }
        /// <summary>Nom nettoyé (« FR| TF1 FHD » → « TF1 »), badges à part.</summary>
        public string Name { get; }
        public string RawName { get; }
        /// <summary>Pays annoncé par le préfixe de son nom (<see cref="Countries"/>), ou null.</summary>
        public string Country { get; }
        public List<string> Badges { get; }
        public string Logo { get; }
        public string CategoryId { get; }
        public string TvgId { get; }
        public int Num { get; }
        /// <summary>Jours de replay annoncés par le fournisseur (0 = pas de replay) ; voir <see cref="ReplayDays"/>.</summary>
        public int ArchiveDays { get; }
        /// <summary>Playlist M3U : comment fabriquer l'adresse du replay ; null si elle n'en annonce pas.</summary>
        public CatchupTemplate ReplayTemplate { get; }
        /// <summary>Les programmes passés peuvent se revoir.</summary>
        public bool HasReplay => ArchiveDays > 0 && (StreamId != null || ReplayTemplate != null);
        /// <summary>Jours de replay proposés dans l'app (7 au plus, 0 = pas de replay).</summary>
        public int ReplayDays => HasReplay ? Math.Min(ArchiveDays, Catchup.MaxDays) : 0;
        /// <summary>Playlist M3U : adresse complète.</summary>
        public string Url { get; }
        public string UserAgent { get; }
        /// <summary>Contenu pour adultes d'après le fournisseur (« is_adult » de Xtream) ; faux pour une playlist.</summary>
        public bool IsAdult { get; }

        public LiveChannel(string id, string streamId, string rawName, string logo, string categoryId, string tvgId, int num,
                           int archiveDays = 0, string url = null, string userAgent = null, bool isAdult = false, CatchupTemplate replay = null)
        {
            Id = id;
            StreamId = streamId;
            RawName = rawName ?? "";
            var cleaned = TextTools.CleanChannel(RawName, out var country);
            Name = cleaned.Name;
            Country = country;
            Badges = cleaned.Badges;
            Logo = logo;
            CategoryId = categoryId ?? "";
            TvgId = tvgId;
            Num = num;
            ArchiveDays = archiveDays;
            ReplayTemplate = replay;
            Url = url;
            UserAgent = userAgent;
            IsAdult = isAdult;
        }

        public ContentRef Ref(string group) => new ContentRef
        {
            Id = Id, Kind = ContentKind.Live, Name = Name, Image = Logo, Group = group, Url = Url,
            UserAgent = UserAgent, TvgId = TvgId, Num = Num, Adult = IsAdult, CategoryId = CategoryId,
        };
    }

    /// <summary>Film.</summary>
    public sealed class Movie
    {
        public string Id { get; }
        public string StreamId { get; }
        public string Name { get; }
        public string RawName { get; }
        public int? Year { get; }
        public List<string> Badges { get; }
        public string Poster { get; }
        public double? Rating { get; }
        public DateTimeOffset? Added { get; }
        public string Ext { get; }
        public string CategoryId { get; }
        public string Url { get; }
        /// <summary>Contenu pour adultes d'après le fournisseur (« is_adult » de Xtream) ; faux pour une playlist.</summary>
        public bool IsAdult { get; }
        /// <summary>Identification demandée par la playlist (« http-user-agent ») ; null : celle de l'app.</summary>
        public string UserAgent { get; }

        public Movie(string id, string streamId, string rawName, string poster, double? rating, DateTimeOffset? added,
                     string ext, string categoryId, int? year = null, string url = null, bool isAdult = false, string userAgent = null)
        {
            Id = id;
            StreamId = streamId;
            RawName = rawName ?? "";
            var cleaned = TextTools.CleanTitle(RawName);
            Name = cleaned.Name;
            Year = year ?? cleaned.Year;
            Badges = cleaned.Badges;
            Poster = poster;
            Rating = rating;
            Added = added;
            Ext = string.IsNullOrEmpty(ext) ? "mp4" : ext;
            CategoryId = categoryId ?? "";
            Url = url;
            IsAdult = isAdult;
            UserAgent = userAgent;
        }

        /// <summary>Film reconstruit depuis un favori ou l'historique.</summary>
        public static Movie FromRef(ContentRef r) =>
            new Movie(r.Id, r.NumericId, r.Name, r.Image, null, null, r.Ext ?? "mp4", r.CategoryId ?? r.Group ?? "", url: r.Url, isAdult: r.Adult,
                      userAgent: r.UserAgent);

        public ContentRef Ref(string group) => new ContentRef
        {
            Id = Id, Kind = ContentKind.Movie, Name = Name, Image = Poster, Group = group, Ext = Ext, Url = Url,
            UserAgent = UserAgent, Adult = IsAdult, CategoryId = CategoryId,
        };
    }

    /// <summary>Série (fiche résumée, telle qu'elle apparaît dans les listes).</summary>
    public sealed class Series
    {
        public string Id { get; }
        public string SeriesId { get; }
        public string Name { get; }
        public string RawName { get; }
        public int? Year { get; }
        public string Cover { get; }
        public string Plot { get; }
        public string Genre { get; }
        public double? Rating { get; }
        public string CategoryId { get; }
        public DateTimeOffset? LastModified { get; }
        /// <summary>Playlist M3U : épisodes déjà connus (regroupés d'après leur nom « S01 E02 »).</summary>
        public List<Episode> Episodes { get; }
        /// <summary>Contenu pour adultes d'après le fournisseur (« is_adult » de Xtream) ; faux pour une playlist.</summary>
        public bool IsAdult { get; }

        /// <param name="id">Identifiant déjà connu (série reconstruite depuis un favori), sinon déduit de la source.</param>
        public Series(string seriesId, string rawName, string cover, string plot, string genre, double? rating, string categoryId,
                      DateTimeOffset? lastModified, int? year = null, List<Episode> episodes = null, string id = null, bool isAdult = false)
        {
            Id = id ?? ((episodes == null ? "ser:" : "m3us:") + seriesId);
            SeriesId = seriesId;
            RawName = rawName ?? "";
            var cleaned = TextTools.CleanTitle(RawName);
            Name = cleaned.Name;
            Year = year ?? cleaned.Year;
            Cover = cover;
            Plot = plot;
            Genre = genre;
            Rating = rating;
            CategoryId = categoryId ?? "";
            LastModified = lastModified;
            Episodes = episodes;
            IsAdult = isAdult;
        }

        public ContentRef Ref(string group) => new ContentRef
        {
            Id = Id, Kind = ContentKind.Series, Name = Name, Image = Cover, Group = group, SeriesId = SeriesId, SeriesName = Name,
            Adult = IsAdult, CategoryId = CategoryId,
        };

        /// <summary>
        /// Série reconstruite depuis un favori (la fiche complète est rechargée à l'ouverture). Elle garde
        /// l'identifiant du favori : « m3us:… » pour une playlist, « ser:… » pour un compte Xtream.
        /// </summary>
        public static Series FromRef(ContentRef r) =>
            new Series(r.SeriesId ?? Ids.NumericPart(r.Id) ?? r.Id, r.Name, r.Image, null, null, null, r.CategoryId ?? r.Group ?? "", null,
                       id: r.Id, isAdult: r.Adult);
    }

    /// <summary>Épisode d'une série.</summary>
    public sealed class Episode
    {
        public string Id { get; }
        public string EpisodeId { get; }
        public string Title { get; }
        public int Season { get; }
        public int Number { get; }
        public string Ext { get; }
        public string Plot { get; }
        public string Image { get; }
        public int? DurationSecs { get; }
        public string Url { get; }
        /// <summary>Identification demandée par la playlist (« http-user-agent ») ; null : celle de l'app.</summary>
        public string UserAgent { get; }

        public Episode(string id, string episodeId, string title, int season, int number, string ext, string plot, string image,
                       int? durationSecs, string url, string userAgent = null)
        {
            Id = id;
            EpisodeId = episodeId;
            Title = title;
            Season = season;
            Number = number;
            Ext = string.IsNullOrEmpty(ext) ? "mkv" : ext;
            Plot = plot;
            Image = image;
            DurationSecs = durationSecs;
            Url = url;
            UserAgent = userAgent;
        }

        public string Label => string.Format(CultureInfo.InvariantCulture, "S{0:00}E{1:00}", Season, Number);

        /// <param name="adult">Série pour adultes : ses épisodes le sont aussi.</param>
        /// <param name="categoryId">Catégorie de la série.</param>
        public ContentRef Ref(string seriesId, string seriesName, string fallbackImage, bool adult = false, string categoryId = null) => new ContentRef
        {
            Id = Id, Kind = ContentKind.Episode, Name = Label + " · " + Title, Image = Image ?? fallbackImage, Group = seriesName,
            Ext = Ext, SeriesId = seriesId, SeriesName = seriesName, Season = Season, Episode = Number, Url = Url,
            UserAgent = UserAgent, Adult = adult, CategoryId = categoryId,
        };
    }

    /// <summary>Fiche complète d'une série : saisons et épisodes.</summary>
    public sealed class SeriesDetails
    {
        public SortedDictionary<int, List<Episode>> Seasons = new SortedDictionary<int, List<Episode>>();
        public string Plot;
        public string Cover;
        public string Backdrop;
        public string Genre;
        public double? Rating;
        public int? Year;
        public string Cast;
        public string Director;

        /// <summary>Saisons 1, 2… puis les épisodes spéciaux (saison 0) : ils ne passent plus en premier.</summary>
        public List<int> SeasonNumbers => Seasons.Keys.Where(k => k > 0).Concat(Seasons.Keys.Where(k => k <= 0)).ToList();

        /// <summary>Tous les épisodes dans l'ordre (saisons 1, 2… puis spéciaux ; numéro dans chaque saison).</summary>
        public List<Episode> AllEpisodes => SeasonNumbers.SelectMany(k => Seasons[k]).ToList();
    }

    /// <summary>Fiche complète d'un film.</summary>
    public sealed class MovieInfo
    {
        public string Plot;
        public string Cast;
        public string Director;
        public string Genre;
        public string ReleaseDate;
        public int? DurationSecs;
        public double? Rating;
        public string Cover;
        public string Backdrop;
        /// <summary>Identifiant YouTube de la bande-annonce.</summary>
        public string Trailer;

        public int? Year
        {
            get
            {
                if (ReleaseDate == null || ReleaseDate.Length < 4) return null;
                if (!int.TryParse(ReleaseDate.Substring(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y)) return null;
                return y >= 1900 && y <= 2100 ? y : (int?)null;
            }
        }
    }

    /// <summary>Programme du guide TV.</summary>
    public sealed class Programme
    {
        public DateTimeOffset Start { get; }
        public DateTimeOffset Stop { get; }
        public string Title { get; }
        public string Desc { get; }
        /// <summary>Le serveur dit que ce programme est enregistré (replay).</summary>
        public bool HasArchive => Archive == true;
        /// <summary>
        /// Replay d'après le serveur (« has_archive » de Xtream) : vrai, faux, ou null s'il ne le précise pas
        /// (guide XMLTV, réponse sans ce champ).
        /// </summary>
        public bool? Archive { get; }

        public Programme(DateTimeOffset start, DateTimeOffset stop, string title, string desc = null, bool? hasArchive = null)
        {
            Start = start;
            Stop = stop;
            Title = title;
            Desc = desc;
            Archive = hasArchive;
        }

        /// <summary>
        /// Programmes qui chevauchent [from, to] (fin après from, début avant to), triés par début, prêts pour une
        /// grille : un seul programme par heure de début (le premier donné), deux programmes du même titre qui se
        /// chevauchent n'en font qu'un, et un programme qui déborde sur le suivant s'arrête à son début (jamais deux
        /// blocs l'un sur l'autre). Programmes vides ou à l'envers ignorés. Liste neuve, jamais null.
        /// </summary>
        public static List<Programme> Window(IEnumerable<Programme> list, DateTimeOffset from, DateTimeOffset to)
        {
            var output = new List<Programme>();
            if (list == null || to <= from) return output;
            // Tri stable : à heure de début égale, l'ordre de la source décide
            var sorted = list.Where(p => p != null && p.Stop > p.Start).OrderBy(p => p.Start).ToList();
            var clean = new List<Programme>(sorted.Count);
            foreach (var p in sorted)
            {
                if (clean.Count > 0)
                {
                    var last = clean[clean.Count - 1];
                    if (p.Start == last.Start) continue;
                    if (p.Start < last.Stop)
                    {
                        // Même programme en double (deux sources du guide, une minute d'écart) : un seul bloc
                        if (string.Equals(p.Title?.Trim(), last.Title?.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            if (p.Stop > last.Stop) clean[clean.Count - 1] = last.With(last.Start, p.Stop);
                            continue;
                        }
                        clean[clean.Count - 1] = last.With(last.Start, p.Start);
                    }
                }
                clean.Add(p);
            }
            foreach (var p in clean)
                if (p.Stop > from && p.Start < to) output.Add(p);
            return output;
        }

        Programme With(DateTimeOffset start, DateTimeOffset stop) => new Programme(start, stop, Title, Desc, Archive);

        public bool IsNow(DateTimeOffset now) => Start <= now && now < Stop;

        /// <summary>Avancement 0…1 du programme en cours.</summary>
        public double Progress(DateTimeOffset now)
        {
            var total = (Stop - Start).TotalSeconds;
            if (total <= 0) return 0;
            return Math.Min(1, Math.Max(0, (now - Start).TotalSeconds / total));
        }

        /// <summary>Programme en cours et programme suivant d'une liste triée.</summary>
        public static (Programme Now, Programme Next) NowNext(IList<Programme> list, DateTimeOffset now)
        {
            if (list == null) return (null, null);
            for (int i = 0; i < list.Count; i++)
            {
                if (now >= list[i].Stop) continue;
                if (list[i].Start <= now) return (list[i], i + 1 < list.Count ? list[i + 1] : null);
                return (null, list[i]);
            }
            return (null, null);
        }
    }

    // ───────────────────────────── Identifiants ─────────────────────────────

    public static class Ids
    {
        public static string Live(string streamId) => "live:" + streamId;
        public static string Vod(string streamId) => "vod:" + streamId;
        public static string Episode(string episodeId) => "ep:" + episodeId;

        /// <summary>
        /// Replay d'un programme : « replay:101:1760000000 » (chaîne, début en secondes Unix UTC). Distinct de
        /// « live:101 » : jamais pris pour la chaîne (historique et favoris le refusent, pas de reprise).
        /// </summary>
        public static string Replay(string streamId, DateTimeOffset start) =>
            "replay:" + streamId + ":" + start.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        public static bool IsReplay(string id) => id != null && id.StartsWith("replay:", StringComparison.Ordinal);

        /// <summary>Partie numérique d'un identifiant typé ("vod:456" → "456"), sinon null.</summary>
        public static string NumericPart(string id)
        {
            if (id == null) return null;
            int colon = id.IndexOf(':');
            if (colon < 0) return null;
            var tail = id.Substring(colon + 1);
            return tail.Length > 0 && tail.All(IsAsciiDigit) ? tail : null;
        }

        public static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';

        /// <summary>
        /// Identifiant déduit d'une adresse (playlists M3U) : les adresses de type Xtream
        /// (…/live/user/pass/123.ts) donnent "live:123" — les mêmes favoris qu'avec le compte Xtream.
        /// Les autres donnent une empreinte de l'adresse, sans ses paramètres volatils (jeton, signature,
        /// échéance, identifiants : voir <see cref="StableUrl"/>) : avant, un « ?token=… » renouvelé à chaque
        /// rafraîchissement changeait l'identifiant, et favoris, reprises et « vus » étaient perdus.
        /// </summary>
        public static string FromUrl(string url) => FromUrl(url, true);

        /// <summary>Identifiant tel que calculé jusqu'à la version 1.4 (adresse entière, jetons compris).</summary>
        internal static string LegacyFromUrl(string url) => FromUrl(url, false);

        /// <summary>Paramètres d'adresse qui changent sans que le contenu change (jamais un identifiant de flux).</summary>
        static readonly HashSet<string> VolatileParameters = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "token", "auth", "auth_key", "authkey", "auth_token", "authtoken", "access_token", "play_token", "sign", "signature",
            "wmsauthsign", "hdnts", "hdnea", "expires", "expiry", "username", "password", "user", "pass",
        };

        /// <summary>
        /// Adresse sans ses parties volatiles : paramètres de <see cref="VolatileParameters"/> et identifiants
        /// « http://moi:secret@hote/… ». Inchangée (même texte) s'il n'y a rien à retirer.
        /// </summary>
        public static string StableUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url ?? "";
            var s = url;
            int scheme = s.IndexOf("://", StringComparison.Ordinal);
            if (scheme > 0)
            {
                int hostStart = scheme + 3;
                int end = s.IndexOfAny(new[] { '/', '?', '#' }, hostStart);
                int at = s.LastIndexOf('@', end < 0 ? s.Length - 1 : end - 1);
                if (at >= hostStart) s = s.Substring(0, hostStart) + s.Substring(at + 1);
            }
            int q = s.IndexOf('?');
            if (q < 0) return s;
            int hash = s.IndexOf('#', q);
            var query = hash >= 0 ? s.Substring(q + 1, hash - q - 1) : s.Substring(q + 1);
            var fragment = hash >= 0 ? s.Substring(hash) : "";
            var parts = query.Split('&');
            var kept = new List<string>(parts.Length);
            foreach (var p in parts)
            {
                int eq = p.IndexOf('=');
                var key = eq >= 0 ? p.Substring(0, eq) : p;
                try { key = Uri.UnescapeDataString(key); }
                catch (UriFormatException) { }
                if (!VolatileParameters.Contains(key.Trim())) kept.Add(p);
            }
            if (kept.Count == parts.Length) return s;
            return s.Substring(0, q) + (kept.Count > 0 ? "?" + string.Join("&", kept) : "") + fragment;
        }

        static string FromUrl(string url, bool stable)
        {
            url ??= "";
            int q = url.IndexOf('?');
            var path = q >= 0 ? url.Substring(0, q) : url;
            var parts = path.Split('/');
            // …/(live|movie|series)/user/pass/123(.ext)
            if (parts.Length >= 4)
            {
                var kind = parts[parts.Length - 4];
                var last = parts[parts.Length - 1];
                int dot = last.IndexOf('.');
                var num = dot >= 0 ? last.Substring(0, dot) : last;
                if (num.Length > 0 && num.All(IsAsciiDigit))
                {
                    switch (kind)
                    {
                        case "live": return Live(num);
                        case "movie": return Vod(num);
                        case "series": return Episode(num);
                        default:
                            // Forme courte des playlists Xtream : http://hote:port/user/pass/123
                            if (parts.Length == 6 && parts[0].StartsWith("http", StringComparison.Ordinal) && parts[1].Length == 0
                                && (last.EndsWith(".ts", StringComparison.Ordinal) || last.EndsWith(".m3u8", StringComparison.Ordinal) || dot < 0))
                                return Live(num);
                            break;
                    }
                }
            }
            return "u:" + Hash.Fnv1a64Hex(stable ? StableUrl(url) : url);
        }
    }

    public static class Hash
    {
        /// <summary>Empreinte courte et stable (FNV-1a 64 bits) — identifiants des entrées de playlist.</summary>
        public static string Fnv1a64Hex(string s)
        {
            ulong h = 0xcbf29ce484222325;
            foreach (var b in System.Text.Encoding.UTF8.GetBytes(s ?? ""))
            {
                h ^= b;
                unchecked { h *= 0x100000001b3; }
            }
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>SHA-256 d'un texte (UTF-8), en hexadécimal minuscule : empreinte des sources, la même dans toutes les apps FluxTV.</summary>
        public static string Sha256Hex(string s)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return string.Concat(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(s ?? "")).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
        }
    }
}
