using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FluxTV.Core
{
    public enum SourceKind { Xtream, Playlist, Demo }

    /// <summary>Source des contenus choisie par l'utilisateur.</summary>
    public sealed class Source : IEquatable<Source>
    {
        public SourceKind Kind { get; }
        public XtreamAccount Account { get; }
        public string PlaylistUrl { get; }
        public string EpgUrl { get; }

        Source(SourceKind kind, XtreamAccount account, string playlistUrl, string epgUrl)
        {
            Kind = kind;
            Account = account;
            PlaylistUrl = playlistUrl;
            EpgUrl = epgUrl;
        }

        public static Source Xtream(XtreamAccount a) => new Source(SourceKind.Xtream, a, null, null);
        public static Source Playlist(string url, string epg) => new Source(SourceKind.Playlist, null, url, GuideAddress(epg));
        public static readonly Source Demo = new Source(SourceKind.Demo, null, null, null);

        /// <summary>
        /// Adresse du guide TV telle que tapée, avec « http:// » ajouté s'il manque, comme pour la playlist
        /// (avant, « guide.example/epg.xml » donnait un guide vide à jamais, sans message). Null si vide.
        /// </summary>
        public static string GuideAddress(string epg)
        {
            if (string.IsNullOrWhiteSpace(epg)) return null;
            var e = epg.Trim();
            if (e.IndexOf("://", StringComparison.Ordinal) < 0) e = "http://" + e;
            return e;
        }

        public string DisplayName
        {
            get
            {
                switch (Kind)
                {
                    case SourceKind.Xtream: return Uri.TryCreate(Account.Server, UriKind.Absolute, out var u) ? u.Host : Account.Server;
                    case SourceKind.Playlist: return Uri.TryCreate(PlaylistUrl, UriKind.Absolute, out var p) ? p.Host : "Playlist";
                    default: return Tr.T("Démonstration", "Demo");
                }
            }
        }

        /// <summary>Dossier de cache propre à cette source (jamais d'identifiants en clair dans le nom).</summary>
        public string CacheKey
        {
            get
            {
                switch (Kind)
                {
                    case SourceKind.Xtream: return "x-" + Hash.Fnv1a64Hex(Account.Server + "\u001F" + Account.Username);
                    case SourceKind.Playlist: return "p-" + Hash.Fnv1a64Hex(PlaylistUrl);
                    default: return "demo";
                }
            }
        }

        public bool Equals(Source o) =>
            o != null && o.Kind == Kind && Equals(o.Account, Account) && o.PlaylistUrl == PlaylistUrl && o.EpgUrl == EpgUrl;
        public override bool Equals(object obj) => Equals(obj as Source);
        public override int GetHashCode() => CacheKey.GetHashCode();

        public string ToJson()
        {
            switch (Kind)
            {
                case SourceKind.Xtream:
                    return "{\"kind\":\"xtream\",\"server\":" + Json.Quote(Account.Server) + ",\"username\":" + Json.Quote(Account.Username)
                           + ",\"password\":" + Json.Quote(Account.Password) + "}";
                case SourceKind.Playlist:
                    return "{\"kind\":\"playlist\",\"url\":" + Json.Quote(PlaylistUrl) + ",\"epg\":" + Json.Quote(EpgUrl) + "}";
                default:
                    return "{\"kind\":\"demo\"}";
            }
        }

        public static Source FromJson(string json)
        {
            var o = Json.ParseObject(json);
            switch (o?.Str("kind"))
            {
                case "xtream":
                    // Mot de passe lu tel quel (Str retire les espaces aux extrémités)
                    var a = new XtreamAccount(o.Str("server"), o.Str("username"), o.TryGetValue("password", out var pw) && pw is string ps ? ps : o.Str("password"));
                    return a.IsComplete ? Xtream(a) : null;
                case "playlist":
                    return o.Str("url") == null ? null : Playlist(o.Str("url"), o.Str("epg"));
                case "demo":
                    return Demo;
                default:
                    return null;
            }
        }
    }

    /// <summary>Chaînes en direct d'une source.</summary>
    public sealed class LiveCatalog
    {
        public List<Category> Categories = new List<Category>();
        public List<LiveChannel> Channels = new List<LiveChannel>();

        public Category Category(string id) => Categories.FirstOrDefault(c => c.Id == id);
    }

    /// <summary>Ce que le lecteur doit lire.</summary>
    public sealed class PlayItem
    {
        public ContentRef Ref;
        public string Url;
        public string Title;
        public string Subtitle;
        public string Artwork;
        public bool IsLive;
        public string UserAgent;
        /// <summary>Position de départ (reprise), en secondes.</summary>
        public double? StartAt;

        public PlayItem With(double? startAt)
        {
            var copy = (PlayItem)MemberwiseClone();
            copy.StartAt = startAt;
            return copy;
        }
    }

    public static class PlaybackResolver
    {
        static readonly object knownGate = new object();
        static string knownKey;
        static WeakReference<M3UCatalog> known;

        /// <summary>Playlist chargée : ses adresses actuelles passent avant celles enregistrées avec les favoris et les reprises.</summary>
        internal static void Remember(Source source, M3UCatalog catalog)
        {
            if (source == null || catalog == null || source.Kind != SourceKind.Playlist) return;
            lock (knownGate)
            {
                knownKey = source.CacheKey;
                known = new WeakReference<M3UCatalog>(catalog);
            }
        }

        internal static void Forget(Source source)
        {
            if (source == null) return;
            lock (knownGate)
            {
                if (knownKey != source.CacheKey) return;
                knownKey = null;
                known = null;
            }
        }

        /// <summary>
        /// Adresse de lecture d'un contenu enregistré (favori, historique, reprise). Elle est résolue d'abord
        /// avec la source actuelle, l'adresse enregistrée ne servant qu'en dernier recours : avant, l'ancienne
        /// adresse (ancien jeton, ancien mot de passe) était rejouée et la lecture échouait.
        /// </summary>
        public static string Url(ContentRef r, Source source, string liveExtension = "m3u8")
        {
            if (r == null) return null;
            // Playlist : l'adresse actuelle du même contenu, sur le même serveur
            var current = CurrentUrl(r, source);
            if (current != null) return current;
            var account = source?.Account;
            var num = r.NumericId;
            // Compte Xtream : un contenu enregistré avec une adresse de ce même serveur (ancienne playlist du
            // compte, ancien mot de passe) est relu avec le compte courant
            if (!string.IsNullOrEmpty(r.Url) && !(account != null && num != null && IsXtreamId(r) && SameHost(r.Url, account.Server)))
                return r.Url;
            if (account == null || num == null) return null;
            switch (r.Kind)
            {
                case ContentKind.Live: return account.LiveUrl(num, liveExtension);
                case ContentKind.Movie: return account.MovieUrl(num, r.Ext ?? "mp4");
                case ContentKind.Episode: return account.EpisodeUrl(num, r.Ext ?? "mkv");
                default: return null;
            }
        }

        static bool IsXtreamId(ContentRef r) =>
            r.Id != null
            && ((r.Kind == ContentKind.Live && r.Id.StartsWith("live:", StringComparison.Ordinal))
                || (r.Kind == ContentKind.Movie && r.Id.StartsWith("vod:", StringComparison.Ordinal))
                || (r.Kind == ContentKind.Episode && r.Id.StartsWith("ep:", StringComparison.Ordinal)));

        static bool SameHost(string a, string b) =>
            Uri.TryCreate(a, UriKind.Absolute, out var ua) && Uri.TryCreate(b, UriKind.Absolute, out var ub)
            && string.Equals(ua.Host, ub.Host, StringComparison.OrdinalIgnoreCase);

        static string CurrentUrl(ContentRef r, Source source)
        {
            if (source == null || source.Kind != SourceKind.Playlist || r.Id == null) return null;
            M3UCatalog cat;
            lock (knownGate)
            {
                if (knownKey != source.CacheKey || known == null || !known.TryGetTarget(out cat)) return null;
            }
            string url = null;
            switch (r.Kind)
            {
                case ContentKind.Live:
                    url = cat.Live.FirstOrDefault(c => c.Id == r.Id)?.Url;
                    break;
                case ContentKind.Movie:
                    url = cat.Movies.FirstOrDefault(m => m.Id == r.Id)?.Url;
                    break;
                case ContentKind.Episode:
                    foreach (var s in cat.Series)
                    {
                        var e = s.Episodes?.FirstOrDefault(x => x.Id == r.Id);
                        if (e == null) continue;
                        url = e.Url;
                        break;
                    }
                    break;
            }
            if (url == null) return null;
            // Même serveur seulement : un autre fournisseur peut donner le même identifiant à autre chose
            return string.IsNullOrEmpty(r.Url) || SameHost(url, r.Url) ? url : null;
        }
    }

    /// <summary>Petit cache disque (réponses du serveur, playlists) par source.</summary>
    public sealed class DiskCache
    {
        readonly string directory;

        public DiskCache(string baseDirectory, string ns)
        {
            directory = Path.Combine(baseDirectory, "FluxTV", ns);
        }

        string FileOf(string name) => Path.Combine(directory, name.Replace('/', '_').Replace('\\', '_'));

        /// <summary>Données encore fraîches (plus récentes que maxAge).</summary>
        public byte[] Read(string name, TimeSpan maxAge)
        {
            var f = FileOf(name);
            try
            {
                if (!File.Exists(f) || DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > maxAge) return null;
                return File.ReadAllBytes(f);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>Chemin du fichier d'une entrée : les gros contenus s'y lisent et s'y écrivent en flux.</summary>
        public string PathOf(string name) => FileOf(name);

        public bool Exists(string name)
        {
            try { return File.Exists(FileOf(name)); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>L'entrée existe et a moins de maxAge.</summary>
        public bool IsFresh(string name, TimeSpan maxAge)
        {
            var f = FileOf(name);
            try { return File.Exists(f) && DateTime.UtcNow - File.GetLastWriteTimeUtc(f) <= maxAge; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>Remplace une entrée par un fichier déjà écrit (téléchargement vérifié), d'un seul coup.</summary>
        public void Replace(string name, string sourcePath)
        {
            try { SafeFile.Replace(sourcePath, FileOf(name)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Change la date d'une entrée (elle sera redemandée plus tôt ou plus tard).</summary>
        public void Touch(string name, DateTime utc)
        {
            try { var f = FileOf(name); if (File.Exists(f)) File.SetLastWriteTimeUtc(f, utc); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Delete(string name)
        {
            try { var f = FileOf(name); if (File.Exists(f)) File.Delete(f); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Données, même périmées (secours hors ligne).</summary>
        public byte[] ReadAny(string name)
        {
            var f = FileOf(name);
            try { return File.Exists(f) ? File.ReadAllBytes(f) : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>
        /// Écrit une entrée à côté puis la met en place d'un coup : une app tuée pendant l'écriture ne laisse
        /// plus un fichier tronqué, jugé frais pendant 12 h.
        /// </summary>
        public void Write(string name, byte[] data)
        {
            try { SafeFile.Write(FileOf(name), data ?? new byte[0]); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Clear()
        {
            try { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Accès aux contenus d'une source, avec cache : la liste des chaînes (souvent plusieurs dizaines
    /// de milliers d'entrées) n'est rechargée qu'au plus toutes les 12 h, ou à la demande. Les appels
    /// viennent du fil de l'interface ; téléchargements, lectures du cache et analyses se font en
    /// arrière-plan, et une même liste n'est jamais demandée deux fois en même temps.
    /// </summary>
    public sealed class Repository
    {
        public Source Source { get; }
        readonly DiskCache cache;

        static readonly TimeSpan CatalogMaxAge = TimeSpan.FromHours(12);
        static readonly TimeSpan EpgMaxAge = TimeSpan.FromMinutes(20);
        /// <summary>Guide XMLTV : retéléchargé (et relu) au plus toutes les 6 h.</summary>
        static readonly TimeSpan GuideMaxAge = TimeSpan.FromHours(6);
        /// <summary>Nouvel essai après une réponse inutilisable ou un échec.</summary>
        static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(30);

        public AccountInfo Account { get; private set; }

        /// <summary>
        /// Dernière erreur du guide TV (XMLTV d'une playlist), lisible et traduite : null si son dernier
        /// chargement a réussi, ou s'il n'y a pas de guide.
        /// </summary>
        public string LastGuideError { get; private set; }

        M3UCatalog playlist;
        LiveCatalog liveCache;
        List<Category> vodCategoriesCache, seriesCategoriesCache;
        readonly Dictionary<string, List<Movie>> moviesByCategory = new Dictionary<string, List<Movie>>();
        readonly Dictionary<string, List<Series>> seriesByCategory = new Dictionary<string, List<Series>>();
        List<Movie> allMoviesCache;
        List<Series> allSeriesCache;
        readonly Dictionary<string, (DateTimeOffset At, List<Programme> List)> epg = new Dictionary<string, (DateTimeOffset, List<Programme>)>();
        readonly Dictionary<string, Task<List<Programme>>> epgInFlight = new Dictionary<string, Task<List<Programme>>>();
        Dictionary<string, List<Programme>> xmltv;
        /// <summary>Guide en mémoire : lu à ce moment-là, à relire à partir de xmltvNext.</summary>
        DateTimeOffset xmltvParsedAt, xmltvNext;
        Task xmltvTask;
        Task<M3UCatalog> playlistTask;
        bool playlistTaskDownloads;

        readonly object gate = new object();
        /// <summary>Change quand les listes en mémoire sont oubliées : un chargement plus ancien ne les remet pas.</summary>
        int generation;
        /// <summary>« Actualiser » demandé : chaque entrée du cache est retéléchargée une fois, même fraîche.</summary>
        bool refreshRequested;
        readonly HashSet<string> refreshed = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Listes en cours de chargement (une recherche tapée vite ne relance pas le téléchargement).</summary>
        readonly Dictionary<string, (Task Task, bool Downloads)> inFlight = new Dictionary<string, (Task, bool)>(StringComparer.Ordinal);

        public Repository(Source source, string cacheBase)
        {
            Source = source;
            cache = new DiskCache(cacheBase, source.CacheKey);
        }

        int Generation { get { lock (gate) return generation; } }

        bool IsCurrent(int gen) { lock (gate) return gen == generation; }

        /// <summary>Oublie les listes gardées en mémoire (le cache disque reste).</summary>
        void ForgetLists()
        {
            lock (gate)
            {
                generation++;
                inFlight.Clear();
            }
            playlist = null;
            playlistTask = null;
            liveCache = null;
            vodCategoriesCache = null;
            seriesCategoriesCache = null;
            moviesByCategory.Clear();
            seriesByCategory.Clear();
            allMoviesCache = null;
            allSeriesCache = null;
            epg.Clear();
            epgInFlight.Clear();
            xmltv = null;
            xmltvTask = null;
            xmltvParsedAt = default;
            xmltvNext = default;
        }

        /// <summary>Déconnexion : cache disque effacé, listes oubliées.</summary>
        public void ClearCache()
        {
            cache.Clear();
            ForgetLists();
            lock (gate)
            {
                refreshRequested = false;
                refreshed.Clear();
            }
            LastGuideError = null;
            PlaybackResolver.Forget(Source);
        }

        /// <summary>
        /// « Actualiser les listes » : oublie toutes les listes en mémoire (playlist, chaînes, catégories,
        /// films, séries, guide), et chacune sera retéléchargée à sa prochaine demande, même si sa copie a
        /// moins de 12 h. Le cache disque n'est pas effacé : si le serveur ne répond pas ou renvoie une page
        /// d'erreur, l'ancienne copie sert.
        /// </summary>
        public void RequestRefresh()
        {
            ForgetLists();
            lock (gate)
            {
                refreshRequested = true;
                refreshed.Clear();
            }
        }

        /// <summary>
        /// Libère la mémoire (app en arrière-plan) : les listes seront relues du cache disque à leur prochaine
        /// demande, sans téléchargement.
        /// </summary>
        public void ReleaseMemory() => ForgetLists();

        /// <summary>À télécharger : demandé, absent ou trop vieux, ou pas encore retéléchargé depuis « Actualiser ».</summary>
        bool NeedsDownload(string name, TimeSpan maxAge, bool force)
        {
            if (force || !cache.IsFresh(name, maxAge)) return true;
            lock (gate) return refreshRequested && !refreshed.Contains(name);
        }

        void MarkAttempted(string name)
        {
            lock (gate) if (refreshRequested) refreshed.Add(name);
        }

        /// <summary>Date à donner à une entrée gardée faute de mieux : elle sera redemandée dans une demi-heure.</summary>
        static DateTime RetrySoon(TimeSpan maxAge) => DateTime.UtcNow - maxAge + RetryDelay;

        // ───────────────────────────── Compte ─────────────────────────────

        /// <summary>
        /// Vérifie le compte Xtream (échéance, connexions…). Sans effet pour une playlist. Compte expiré,
        /// banni ou désactivé : <see cref="Account"/> est gardé, et l'erreur (AccountInactive) le porte.
        /// </summary>
        public async Task<AccountInfo> CheckAccountAsync()
        {
            if (Source.Kind != SourceKind.Xtream) return null;
            var info = XtreamParse.Account(await RawAsync(null, TimeSpan.FromSeconds(20)));
            // Certains panels refusent la connexion d'un compte expiré : son état explique mieux le refus
            if (!info.Authenticated && !IsInactiveStatus(info.Status)) throw new FluxException(FluxError.AuthRefused);
            Account = info;
            if (!info.IsActive) throw new FluxException(FluxError.AccountInactive, info.Status ?? "inactif", account: info);
            return info;
        }

        static bool IsInactiveStatus(string status) =>
            status != null && (status.Equals("expired", StringComparison.OrdinalIgnoreCase)
                               || status.Equals("banned", StringComparison.OrdinalIgnoreCase)
                               || status.Equals("disabled", StringComparison.OrdinalIgnoreCase));

        // ───────────────────────────── Playlist ─────────────────────────────

        const string PlaylistName = "playlist.m3u";

        Task<M3UCatalog> LoadPlaylistAsync(bool force)
        {
            if (Source.Kind == SourceKind.Demo) return Task.FromResult(Demo.Catalog);
            if (!force && playlist != null) return Task.FromResult(playlist);
            var running = playlistTask;
            // Un chargement en cours sert aussi une demande forcée s'il télécharge déjà : jamais deux
            // téléchargements de la même playlist en même temps (« Actualiser » pendant qu'une page charge)
            if (running != null && !running.IsCompleted && (!force || playlistTaskDownloads)) return running;
            bool download = NeedsDownload(PlaylistName, CatalogMaxAge, force);
            var task = FetchPlaylistAsync(download, Generation);
            playlistTask = task.IsCompleted ? null : task;
            playlistTaskDownloads = download;
            return task;
        }

        async Task<M3UCatalog> FetchPlaylistAsync(bool download, int gen)
        {
            const string name = PlaylistName;
            M3UCatalog cat = null;
            if (download)
            {
                // Téléchargée à part, puis vérifiée : une page d'erreur du serveur ne remplace
                // jamais une playlist qui marche (elle restait en cache 12 h)
                var fresh = cache.PathOf("playlist.new");
                try
                {
                    await HttpLoader.DownloadAsync(Source.PlaylistUrl, fresh, TimeSpan.FromSeconds(120));
                    var read = await Task.Run(() => ReadPlaylist(fresh));
                    if (!read.IsEmpty)
                    {
                        cache.Replace(name, fresh);
                        cat = read;
                    }
                    else if (!cache.Exists(name)) throw new FluxException(FluxError.EmptyPlaylist);
                    // Réponse inutilisable : l'ancienne playlist reste, nouvel essai dans une demi-heure
                    else cache.Touch(name, RetrySoon(CatalogMaxAge));
                }
                catch (FluxException)
                {
                    // Hors ligne : la dernière playlist connue fait l'affaire
                    if (!cache.Exists(name)) throw;
                }
                finally
                {
                    cache.Delete("playlist.new");
                    MarkAttempted(name);
                }
            }
            if (cat == null)
            {
                var file = cache.PathOf(name);
                cat = await Task.Run(() => ReadPlaylist(file));
            }
            if (!string.IsNullOrEmpty(Source.EpgUrl)) cat.EpgUrl = Source.EpgUrl;
            if (cat.IsEmpty) throw new FluxException(FluxError.EmptyPlaylist);
            PlaybackResolver.Remember(Source, cat);
            if (IsCurrent(gen)) playlist = cat;
            return cat;
        }

        /// <summary>Playlist lue en flux depuis le disque (gzip, BOM et Latin-1 gérés), jamais chargée en entier.</summary>
        static M3UCatalog ReadPlaylist(string path)
        {
            try
            {
                using (var reader = Gzip.OpenText(path))
                    return M3U.Catalog(reader);
            }
            catch (IOException) { return new M3UCatalog(); }
            catch (UnauthorizedAccessException) { return new M3UCatalog(); }
            catch (InvalidDataException) { return new M3UCatalog(); }
        }

        // ───────────────────────────── Direct ─────────────────────────────

        public async Task<LiveCatalog> LiveAsync(bool force = false)
        {
            if (!force && liveCache != null) return liveCache;
            int gen = Generation;
            LiveCatalog l;
            if (Source.Kind == SourceKind.Xtream)
            {
                var cats = await XtreamListAsync<Category>("live_categories.json", force, "get_live_categories", TimeSpan.FromSeconds(45), XtreamParse.Categories);
                var channels = await XtreamListAsync<LiveChannel>("live_streams.json", force, "get_live_streams", TimeSpan.FromSeconds(90), XtreamParse.LiveStreams);
                l = await Task.Run(() =>
                {
                    // Copie : la liste lue peut être partagée avec un autre appel en cours
                    var all = cats.ToList();
                    // Chaînes sans catégorie connue : regroupées dans « Autres »
                    var known = new HashSet<string>(all.Select(c => c.Id));
                    if (channels.Any(c => !known.Contains(c.CategoryId))) all.Add(new Category("", Tr.T("Autres", "Other")));
                    return new LiveCatalog { Categories = all, Channels = channels };
                });
            }
            else
            {
                var p = await LoadPlaylistAsync(force);
                l = new LiveCatalog { Categories = p.LiveCategories, Channels = p.Live };
            }
            if (IsCurrent(gen)) liveCache = l;
            return l;
        }

        // ───────────────────────────── Films ─────────────────────────────

        public async Task<List<Category>> VodCategoriesAsync(bool force = false)
        {
            if (!force && vodCategoriesCache != null) return vodCategoriesCache;
            int gen = Generation;
            List<Category> cats;
            if (Source.Kind == SourceKind.Xtream)
                cats = await XtreamListAsync<Category>("vod_categories.json", force, "get_vod_categories", TimeSpan.FromSeconds(45), XtreamParse.Categories);
            else
                cats = (await LoadPlaylistAsync(force)).VodCategories;
            if (IsCurrent(gen)) vodCategoriesCache = cats;
            return cats;
        }

        public async Task<List<Movie>> MoviesAsync(string category, bool force = false)
        {
            if (!force && moviesByCategory.TryGetValue(category, out var m)) return m;
            int gen = Generation;
            List<Movie> list;
            if (Source.Kind == SourceKind.Xtream)
                list = await XtreamListAsync<Movie>("vod_" + category + ".json", force, "get_vod_streams", TimeSpan.FromSeconds(90),
                    XtreamParse.VodStreams, ("category_id", category));
            else
                list = (await LoadPlaylistAsync(false)).Movies.Where(x => x.CategoryId == category).ToList();
            if (IsCurrent(gen)) moviesByCategory[category] = list;
            return list;
        }

        /// <summary>Tous les films (recherche, nouveautés). Une seule requête, mise en cache.</summary>
        public async Task<List<Movie>> AllMoviesAsync(bool force = false)
        {
            if (!force && allMoviesCache != null) return allMoviesCache;
            int gen = Generation;
            List<Movie> list;
            if (Source.Kind == SourceKind.Xtream)
                list = await XtreamListAsync<Movie>("vod_all.json", force, "get_vod_streams", TimeSpan.FromSeconds(180), XtreamParse.VodStreams);
            else
                list = (await LoadPlaylistAsync(false)).Movies;
            if (IsCurrent(gen)) allMoviesCache = list;
            return list;
        }

        public async Task<MovieInfo> MovieInfoAsync(Movie movie)
        {
            if (Source.Kind == SourceKind.Demo) return Demo.MovieInfos.TryGetValue(movie.Id, out var d) ? d : null;
            if (Source.Kind != SourceKind.Xtream || movie.StreamId == null || movie.Url != null) return null;
            var name = "vodinfo_" + movie.StreamId + ".json";
            if (!NeedsDownload(name, TimeSpan.FromDays(7), false))
            {
                var cached = await Task.Run(() => ReadMovieInfo(name));
                if (cached != null) return cached;
            }
            try
            {
                var data = await RawBytesAsync("get_vod_info", TimeSpan.FromSeconds(45), ("vod_id", movie.StreamId));
                return await Task.Run(() =>
                {
                    var info = XtreamParse.VodInfo(HttpLoader.Decode(data));
                    // Réponse sans fiche : jamais gardée, l'ancienne sert si elle existe
                    if (info != null) cache.Write(name, data);
                    return info ?? ReadMovieInfo(name);
                });
            }
            catch (FluxException)
            {
                // Hors ligne : la dernière fiche connue, même ancienne
                var old = await Task.Run(() => ReadMovieInfo(name));
                if (old == null) throw;
                return old;
            }
            finally
            {
                MarkAttempted(name);
            }
        }

        MovieInfo ReadMovieInfo(string name)
        {
            var bytes = cache.ReadAny(name);
            return bytes == null ? null : XtreamParse.VodInfo(HttpLoader.Decode(bytes));
        }

        // ───────────────────────────── Séries ─────────────────────────────

        public async Task<List<Category>> SeriesCategoriesAsync(bool force = false)
        {
            if (!force && seriesCategoriesCache != null) return seriesCategoriesCache;
            int gen = Generation;
            List<Category> cats;
            if (Source.Kind == SourceKind.Xtream)
                cats = await XtreamListAsync<Category>("series_categories.json", force, "get_series_categories", TimeSpan.FromSeconds(45), XtreamParse.Categories);
            else
                cats = (await LoadPlaylistAsync(force)).SeriesCategories;
            if (IsCurrent(gen)) seriesCategoriesCache = cats;
            return cats;
        }

        public async Task<List<Series>> SeriesAsync(string category, bool force = false)
        {
            if (!force && seriesByCategory.TryGetValue(category, out var s)) return s;
            int gen = Generation;
            List<Series> list;
            if (Source.Kind == SourceKind.Xtream)
                list = await XtreamListAsync<Series>("series_" + category + ".json", force, "get_series", TimeSpan.FromSeconds(90),
                    XtreamParse.SeriesList, ("category_id", category));
            else
                list = (await LoadPlaylistAsync(false)).Series.Where(x => x.CategoryId == category).ToList();
            if (IsCurrent(gen)) seriesByCategory[category] = list;
            return list;
        }

        public async Task<List<Series>> AllSeriesAsync(bool force = false)
        {
            if (!force && allSeriesCache != null) return allSeriesCache;
            int gen = Generation;
            List<Series> list;
            if (Source.Kind == SourceKind.Xtream)
                list = await XtreamListAsync<Series>("series_all.json", force, "get_series", TimeSpan.FromSeconds(180), XtreamParse.SeriesList);
            else
                list = (await LoadPlaylistAsync(false)).Series;
            if (IsCurrent(gen)) allSeriesCache = list;
            return list;
        }

        public async Task<SeriesDetails> SeriesDetailsAsync(Series s)
        {
            if (s.Episodes != null) return M3U.Details(s);
            var name = "seriesinfo_" + s.SeriesId + ".json";
            SeriesDetails d = null;
            if (!NeedsDownload(name, TimeSpan.FromHours(6), false))
                d = await Task.Run(() => ReadSeriesInfo(name));
            if (d == null)
            {
                try
                {
                    var data = await RawBytesAsync("get_series_info", TimeSpan.FromSeconds(45), ("series_id", s.SeriesId));
                    d = await Task.Run(() =>
                    {
                        var read = XtreamParse.SeriesInfo(HttpLoader.Decode(data));
                        // Fiche sans aucun épisode (réponse vide ou d'erreur) : jamais gardée (avant, « Aucun
                        // épisode » restait 6 h), et l'ancienne sert si elle existe
                        if (read.Seasons.Count > 0)
                        {
                            cache.Write(name, data);
                            return read;
                        }
                        return ReadSeriesInfo(name) ?? read;
                    });
                }
                catch (FluxException)
                {
                    // Hors ligne : la dernière fiche connue, même ancienne
                    d = await Task.Run(() => ReadSeriesInfo(name));
                    if (d == null) throw;
                }
                finally
                {
                    MarkAttempted(name);
                }
            }
            d.Cover ??= s.Cover;
            d.Plot ??= s.Plot;
            return d;
        }

        /// <summary>Fiche de série du cache (même ancienne), si elle a des épisodes.</summary>
        SeriesDetails ReadSeriesInfo(string name)
        {
            var bytes = cache.ReadAny(name);
            if (bytes == null) return null;
            var d = XtreamParse.SeriesInfo(HttpLoader.Decode(bytes));
            return d.Seasons.Count > 0 ? d : null;
        }

        // ───────────────────────────── Guide TV ─────────────────────────────

        /// <summary>Programmes d'une chaîne (en cours et à venir). Rechargés au plus toutes les 20 min.</summary>
        public async Task<List<Programme>> ProgrammesAsync(LiveChannel channel)
        {
            var now = DateTimeOffset.UtcNow;
            if (Source.Kind == SourceKind.Demo) return Demo.Programmes(channel.Id, now);
            if (channel.StreamId != null && Source.Kind == SourceKind.Xtream)
            {
                var sid = channel.StreamId;
                if (epg.TryGetValue(sid, out var e) && now - e.At < EpgMaxAge
                    && (e.List.Count == 0 || e.List[e.List.Count - 1].Stop > now))
                    return e.List;
                if (epgInFlight.TryGetValue(sid, out var running)) return await running;
                int gen = Generation;
                var task = FetchShortEpgAsync(sid);
                epgInFlight[sid] = task;
                var list = await task;
                if (IsCurrent(gen))
                {
                    epgInFlight.Remove(sid);
                    epg[sid] = (now, list);
                }
                return list;
            }
            // Playlist : guide XMLTV
            if (channel.TvgId == null) return new List<Programme>();
            await LoadXmltvIfNeededAsync();
            var guide = xmltv;
            return guide != null && guide.TryGetValue(XmlTv.Key(channel.TvgId), out var l) ? l : new List<Programme>();
        }

        async Task<List<Programme>> FetchShortEpgAsync(string sid)
        {
            try
            {
                return XtreamParse.EpgListings(await RawAsync("get_short_epg", TimeSpan.FromSeconds(15), ("stream_id", sid), ("limit", "10")));
            }
            catch (Exception)
            {
                return new List<Programme>();
            }
        }

        /// <summary>Programme complet (replay inclus) pour le guide ; d'une playlist : la journée en cours au moins.</summary>
        public async Task<List<Programme>> FullProgrammesAsync(LiveChannel channel)
        {
            if (channel.StreamId != null && Source.Kind == SourceKind.Xtream)
            {
                try { return XtreamParse.EpgListings(await RawAsync("get_simple_data_table", TimeSpan.FromSeconds(30), ("stream_id", channel.StreamId))); }
                catch (Exception) { return new List<Programme>(); }
            }
            return await ProgrammesAsync(channel);
        }

        /// <summary>
        /// Guide XMLTV en mémoire, chargé au premier besoin. Il a une durée de vie (6 h, une demi-heure après un
        /// échec) : passé ce délai, il est rechargé en arrière-plan et l'actuel sert en attendant. Avant, un
        /// premier échec figeait un guide vide, et « Actualiser » le faisait disparaître jusqu'au redémarrage.
        /// </summary>
        async Task LoadXmltvIfNeededAsync()
        {
            if (xmltv != null)
            {
                if (DateTimeOffset.UtcNow >= xmltvNext)
                    _ = StartXmltv().ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                return;
            }
            await StartXmltv();
        }

        Task StartXmltv()
        {
            var running = xmltvTask;
            if (running != null && !running.IsCompleted) return running;
            var task = FetchXmltvAsync(Generation);
            xmltvTask = task.IsCompleted ? null : task;
            return task;
        }

        async Task FetchXmltvAsync(int gen)
        {
            var now = DateTimeOffset.UtcNow;
            Dictionary<string, List<Programme>> guide = null;
            string error = null;
            bool failed = false;
            M3UCatalog p = null;
            try { p = await LoadPlaylistAsync(false); }
            // Sans playlist, pas de guide (l'erreur est affichée avec les chaînes) : nouvel essai bientôt
            catch (Exception) { failed = true; }
            if (p != null && !string.IsNullOrEmpty(p.EpgUrl))
            {
                var wanted = new HashSet<string>(p.Live.Where(c => c.TvgId != null).Select(c => c.TvgId), StringComparer.Ordinal);
                const string name = "epg.xml";
                if (NeedsDownload(name, GuideMaxAge, false))
                {
                    // Écrit directement sur le disque, puis vérifié : une page d'erreur reçue à la place du
                    // guide ne remplace pas celui qui marche
                    var fresh = cache.PathOf("epg.new");
                    try
                    {
                        await HttpLoader.DownloadAsync(p.EpgUrl, fresh, TimeSpan.FromSeconds(180));
                        var read = await Task.Run(() => XmlTv.ParseFile(fresh, wanted, now));
                        if (read.Count > 0 || !cache.Exists(name))
                        {
                            cache.Replace(name, fresh);
                            guide = read;
                        }
                        else
                        {
                            // Rien d'utile dans la réponse : l'ancien guide reste, nouvel essai dans une demi-heure
                            cache.Touch(name, RetrySoon(GuideMaxAge));
                            error = NoProgrammesMessage();
                            failed = true;
                        }
                    }
                    catch (FluxException e)
                    {
                        error = e.Kind == FluxError.BadAddress
                            ? Tr.T("L’adresse du guide TV n’est pas valide (exemple : http://mon-fournisseur.com/guide.xml).",
                                   "The TV guide address isn't valid (example: http://my-provider.com/guide.xml).")
                            : Tr.T("Le guide TV n’a pas pu être téléchargé. ", "The TV guide couldn't be downloaded. ") + FluxException.MessageOf(e);
                        failed = true;
                    }
                    finally
                    {
                        cache.Delete("epg.new");
                        MarkAttempted(name);
                    }
                }
                if (guide == null)
                {
                    // Échec : le guide déjà en mémoire, encore récent, sert en attendant (pas relu pour rien)
                    if (failed && xmltv != null && IsCurrent(gen) && now - xmltvParsedAt < GuideMaxAge)
                        guide = xmltv;
                    else if (cache.Exists(name))
                    {
                        var file = cache.PathOf(name);
                        guide = await Task.Run(() => XmlTv.ParseFile(file, wanted, now));
                    }
                }
                if (error == null && (guide == null || guide.Count == 0)) error = NoProgrammesMessage();
            }
            if (!IsCurrent(gen)) return;
            if (guide != null && !ReferenceEquals(guide, xmltv))
            {
                xmltv = guide;
                xmltvParsedAt = now;
            }
            if (xmltv == null) xmltv = new Dictionary<string, List<Programme>>(StringComparer.Ordinal);
            LastGuideError = error;
            xmltvNext = now + (failed ? RetryDelay : GuideMaxAge);
        }

        static string NoProgrammesMessage() =>
            Tr.T("Le guide TV ne contient aucun programme pour les chaînes de ta playlist (vérifie son adresse).",
                 "The TV guide has no programmes for your playlist's channels (check its address).");

        // ───────────────────────────── Outils ─────────────────────────────

        Task<string> RawAsync(string action, TimeSpan timeout, params (string, string)[] parameters)
        {
            var account = Source.Account;
            if (account == null) throw new FluxException(FluxError.BadAddress);
            return HttpLoader.TextAsync(account.ApiUrl(action, parameters), timeout);
        }

        /// <summary>Réponse brute (octets), telle qu'elle ira dans le cache.</summary>
        Task<byte[]> RawBytesAsync(string action, TimeSpan timeout, params (string, string)[] parameters)
        {
            var account = Source.Account;
            if (account == null) throw new FluxException(FluxError.BadAddress);
            return HttpLoader.BytesAsync(account.ApiUrl(action, parameters), timeout);
        }

        delegate List<T> ListParser<T>(Stream input, out JsonScan scan);

        sealed class ParsedList<T>
        {
            public List<T> List;
            public JsonScan Scan;
        }

        /// <summary>Liste Xtream lue en flux depuis un fichier (gzip géré) ; null si le fichier est illisible.</summary>
        static ParsedList<T> ParseFile<T>(string path, ListParser<T> parse)
        {
            try
            {
                using (var input = Gzip.OpenFile(path))
                {
                    var list = parse(input, out var scan);
                    return new ParsedList<T> { List = list, Scan = scan };
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (InvalidDataException) { return null; }
        }

        /// <summary>
        /// Liste Xtream partagée : un deuxième appel pendant le chargement attend le premier (une demande
        /// forcée aussi, si le chargement en cours télécharge déjà).
        /// </summary>
        Task<List<T>> XtreamListAsync<T>(string name, bool force, string action, TimeSpan timeout, ListParser<T> parse,
                                         params (string, string)[] parameters)
        {
            lock (gate)
            {
                if (inFlight.TryGetValue(name, out var running) && running.Task is Task<List<T>> same && !same.IsCompleted
                    && (!force || running.Downloads))
                    return same;
            }
            bool download = NeedsDownload(name, CatalogMaxAge, force);
            var task = FetchListAsync(name, download, action, timeout, parse, parameters);
            if (task.IsCompleted) return task;
            lock (gate) inFlight[name] = (task, download);
            task.ContinueWith(t =>
            {
                lock (gate)
                {
                    if (inFlight.TryGetValue(name, out var current) && ReferenceEquals(current.Task, t)) inFlight.Remove(name);
                }
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return task;
        }

        /// <summary>
        /// Liste Xtream (catégories, chaînes, films, séries) : depuis le cache si elle est fraîche, sinon
        /// téléchargée sur le disque, lue élément par élément, et gardée seulement si elle est complète et non
        /// vide. Une page d'erreur (HTML avec le code 200), un JSON coupé ou une liste vide ne remplacent plus
        /// la liste qui marche (avant : 0 chaîne pendant 12 h, même aux lancements suivants) ; l'ancienne
        /// sert, et un nouvel essai a lieu une demi-heure plus tard. Hors ligne, l'ancienne aussi.
        /// </summary>
        async Task<List<T>> FetchListAsync<T>(string name, bool download, string action, TimeSpan timeout, ListParser<T> parse,
                                              (string, string)[] parameters)
        {
            var account = Source.Account;
            if (account == null) throw new FluxException(FluxError.BadAddress);
            var file = cache.PathOf(name);
            if (!download)
            {
                var cached = await Task.Run(() => ParseFile(file, parse));
                if (cached != null && cached.Scan.Complete) return cached.List;
            }
            var fresh = cache.PathOf(name + ".new");
            bool hadOld = cache.Exists(name);
            try
            {
                await HttpLoader.DownloadAsync(account.ApiUrl(action, parameters), fresh, timeout);
                var read = await Task.Run(() => ParseFile(fresh, parse));
                if (read != null && read.Scan.Complete && (read.List.Count > 0 || !hadOld))
                {
                    cache.Replace(name, fresh);
                    return read.List;
                }
                if (hadOld)
                {
                    cache.Touch(name, RetrySoon(CatalogMaxAge));
                    var old = await Task.Run(() => ParseFile(file, parse));
                    if (old != null) return old.List;
                }
                // Pas d'ancienne liste : une page d'erreur est signalée, une liste coupée est rendue telle
                // quelle (sans être gardée : elle sera redemandée)
                if (read == null || (!read.Scan.IsJson && !read.Scan.Blank)) throw new FluxException(FluxError.UnexpectedResponse);
                return read.List;
            }
            catch (FluxException)
            {
                if (!hadOld) throw;
                var old = await Task.Run(() => ParseFile(file, parse));
                if (old == null) throw;
                return old.List;
            }
            finally
            {
                cache.Delete(name + ".new");
                MarkAttempted(name);
            }
        }
    }
}
