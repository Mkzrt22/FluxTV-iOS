using System;
using System.Collections.Generic;
using System.Globalization;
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

        /// <summary>Empreinte de la démonstration.</summary>
        public const string DemoFingerprint = "demo";

        string fingerprint;

        /// <summary>
        /// Empreinte de la source : favoris, reprises, historique, « vus » et catégories masquées sont rangés sous elle. Règle
        /// commune aux apps FluxTV : SHA-256 de « hôte + saut de ligne + identifiant » pour un compte (la même pour son lien de
        /// playlist), de « hôte + chemin » pour une autre playlist (jamais ses paramètres : des jetons qui changent), « demo »
        /// pour la démonstration. Le mot de passe n'y entre jamais.
        /// </summary>
        public string Fingerprint
        {
            get
            {
                if (fingerprint != null) return fingerprint;
                if (Kind == SourceKind.Demo) return fingerprint = DemoFingerprint;
                var user = Credentials().User;
                return fingerprint = Hash.Sha256Hex(user.Length > 0 ? HostName(Address) + "\n" + user : HostName(Address) + PathOf(Address));
            }
        }

        /// <summary>
        /// Même abonnement, quelle que soit l'adresse (le fournisseur a changé de serveur) : même identifiant et même mot de
        /// passe ; pour une playlist sans identifiant, même chemin.
        /// </summary>
        public bool SameSubscription(Source other)
        {
            if (other == null || Kind == SourceKind.Demo || other.Kind == SourceKind.Demo) return false;
            var a = Credentials();
            var b = other.Credentials();
            if (a.User.Length > 0 || b.User.Length > 0) return a.User == b.User && a.Password.Length > 0 && a.Password == b.Password;
            var path = PathOf(Address);
            return path.Length > 1 && path == PathOf(other.Address);
        }

        /// <summary>
        /// Sans doute le même fournisseur, sous un autre mot de passe ou un nouveau lien : même identifiant, ou même site de
        /// playlist. Ce que le parent avait masqué doit le rester.
        /// </summary>
        public bool SameProvider(Source other)
        {
            if (other == null || Kind == SourceKind.Demo || other.Kind == SourceKind.Demo) return false;
            var user = Credentials().User;
            return SameSubscription(other) || (user.Length > 0 && user == other.Credentials().User)
                   || (HostName(Address).Length > 0 && HostName(Address) == HostName(other.Address));
        }

        /// <summary>Adresse du serveur, ou de la playlist.</summary>
        internal string Address => (Kind == SourceKind.Xtream ? Account.Server : PlaylistUrl) ?? "";

        /// <summary>Identifiant et mot de passe : ceux du compte, ou ceux que porte l'adresse de la playlist (vides : aucun).</summary>
        (string User, string Password) Credentials() =>
            Kind == SourceKind.Xtream ? (Account.Username, Account.Password)
            : Kind == SourceKind.Playlist ? XtreamAccount.CredentialsOf(PlaylistUrl) : ("", "");

        /// <summary>« http://www.Hote.tv:8080/x » → « hote.tv » (ni protocole, ni « www. », ni port).</summary>
        static string HostName(string url)
        {
            var host = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.ToLowerInvariant() : "";
            return host.StartsWith("www.", StringComparison.Ordinal) ? host.Substring(4) : host;
        }

        /// <summary>Chemin d'une adresse, sans ses paramètres (l'adresse entière sans eux si elle n'est pas lisible).</summary>
        static string PathOf(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.AbsolutePath : url.Split('?', '#')[0];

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
        /// <summary>
        /// Replay d'un programme (<see cref="Repository.ReplayItem"/>) : pas du direct (IsLive faux), mais rien à
        /// retenir non plus — ni historique des chaînes, ni reprise, ni « vu » ; sa référence « replay:… » est de
        /// genre Live (sans position) et refusée par l'historique et les favoris.
        /// </summary>
        public bool IsReplay;
        /// <summary>Replay : la chaîne (« live:101 »), pour revenir au direct ou afficher son nom.</summary>
        public string ChannelId;
        /// <summary>Replay : le programme rejoué (horaire, résumé).</summary>
        public Programme Programme;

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
            var current = Current(r, source).Url;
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

        /// <summary>
        /// Identification à envoyer pour lire un contenu, demandée par la playlist (« http-user-agent ») ; null : celle de
        /// l'app. Celle de la playlist en place passe d'abord (un film enregistré avant la 1.6.1 ne l'a pas gardée).
        /// </summary>
        public static string UserAgent(ContentRef r, Source source)
        {
            if (r == null) return null;
            var current = Current(r, source);
            return current.Url != null ? current.UserAgent : r.UserAgent;
        }

        /// <summary>Le même contenu dans la playlist chargée, sur le même serveur : son adresse (null : introuvable) et l'identification demandée.</summary>
        static (string Url, string UserAgent) Current(ContentRef r, Source source)
        {
            if (source == null || source.Kind != SourceKind.Playlist || r.Id == null) return (null, null);
            M3UCatalog cat;
            lock (knownGate)
            {
                if (knownKey != source.CacheKey || known == null || !known.TryGetTarget(out cat)) return (null, null);
            }
            (string Url, string UserAgent) found = (null, null);
            switch (r.Kind)
            {
                case ContentKind.Live:
                    if (cat.Live.FirstOrDefault(c => c.Id == r.Id) is LiveChannel ch) found = (ch.Url, ch.UserAgent);
                    break;
                case ContentKind.Movie:
                    if (cat.Movies.FirstOrDefault(m => m.Id == r.Id) is Movie movie) found = (movie.Url, movie.UserAgent);
                    break;
                case ContentKind.Episode:
                    foreach (var s in cat.Series)
                    {
                        var e = s.Episodes?.FirstOrDefault(x => x.Id == r.Id);
                        if (e == null) continue;
                        found = (e.Url, e.UserAgent);
                        break;
                    }
                    break;
            }
            if (found.Url == null) return (null, null);
            // Même serveur seulement : un autre fournisseur peut donner le même identifiant à autre chose
            return string.IsNullOrEmpty(r.Url) || SameHost(found.Url, r.Url) ? found : (null, null);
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

        /// <summary>Date d'écriture d'une entrée (UTC), null si elle n'existe pas.</summary>
        public DateTime? WrittenAt(string name)
        {
            var f = FileOf(name);
            try { return File.Exists(f) ? File.GetLastWriteTimeUtc(f) : (DateTime?)null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>Deux fichiers au contenu identique (faux si l'un des deux est illisible).</summary>
        public static bool SameContent(string a, string b)
        {
            try
            {
                using (var fa = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920))
                using (var fb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920))
                {
                    if (fa.Length != fb.Length) return false;
                    var ba = new byte[81920];
                    var bb = new byte[81920];
                    while (true)
                    {
                        int na = PrefixedStream.Fill(fa, ba), nb = PrefixedStream.Fill(fb, bb);
                        if (na != nb) return false;
                        if (na == 0) return true;
                        for (int i = 0; i < na; i++)
                            if (ba[i] != bb[i]) return false;
                    }
                }
            }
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
    /// Un seul téléchargement à la fois vers un même fichier du cache, dans toute l'app : deux dépôts de la même
    /// source (langue changée, nouvelle connexion au même compte) n'écrivent jamais le même fichier en même temps.
    /// </summary>
    static class FileGate
    {
        static readonly Dictionary<string, SemaphoreSlim> gates = new Dictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        public static async Task<IDisposable> EnterAsync(string path, CancellationToken cancel)
        {
            SemaphoreSlim gate;
            lock (gates)
                if (!gates.TryGetValue(path, out gate)) gates[path] = gate = new SemaphoreSlim(1, 1);
            await gate.WaitAsync(cancel).ConfigureAwait(false);
            return new Exit(gate);
        }

        sealed class Exit : IDisposable
        {
            SemaphoreSlim gate;
            public Exit(SemaphoreSlim gate) { this.gate = gate; }
            public void Dispose() => Interlocked.Exchange(ref gate, null)?.Release();
        }
    }

    /// <summary>Pourquoi le guide ne montre rien pour une chaîne (voir <see cref="Repository.GuideGapOf"/>).</summary>
    public enum GuideGap
    {
        /// <summary>Le guide a répondu : il ne dit rien de cette chaîne, ou de ce créneau.</summary>
        NotListed,
        /// <summary>Serveur muet ou page d'erreur : ce n'est pas « pas de programme », un nouvel essai a lieu bientôt.</summary>
        Unavailable,
        /// <summary>Playlist sans guide TV : son adresse peut être ajoutée.</summary>
        NoGuide,
    }

    /// <summary>
    /// Accès aux contenus d'une source, avec cache : la liste des chaînes (souvent plusieurs dizaines de milliers
    /// d'entrées) n'est retéléchargée qu'au plus toutes les 12 h, ou à la demande. Une liste dont la copie a plus de
    /// 12 h est rendue tout de suite, puis mise à jour en arrière-plan (<see cref="ListsUpdated"/>) : on n'attend
    /// le téléchargement que s'il n'y a aucune copie. Téléchargements, lectures du cache et analyses se font en
    /// arrière-plan, une même liste n'est jamais demandée deux fois en même temps, et les appels peuvent venir de
    /// n'importe quel fil.
    /// </summary>
    public sealed class Repository
    {
        public Source Source { get; }
        readonly DiskCache cache;

        static readonly TimeSpan CatalogMaxAge = TimeSpan.FromHours(12);
        static readonly TimeSpan EpgMaxAge = TimeSpan.FromMinutes(20);
        /// <summary>
        /// Guide XMLTV : retéléchargé (et relu) au plus toutes les 6 h — la fenêtre gardée en mémoire
        /// (<see cref="XmlTv.Window"/>) couvre les 12 h à venir pendant toute cette durée.
        /// </summary>
        static readonly TimeSpan GuideMaxAge = XmlTv.Lifetime;
        /// <summary>Guide d'une chaîne : nouvel essai 2 min après un échec.</summary>
        public static readonly TimeSpan GuideRetry = TimeSpan.FromMinutes(2);
        /// <summary>Guides lus au plus, pour une playlist qui en annonce plusieurs.</summary>
        const int GuideFilesMax = 5;
        /// <summary>Guide en grille d'une chaîne Xtream : programmes passés gardés (replay de la journée).</summary>
        static readonly TimeSpan GuidePast = TimeSpan.FromHours(24);
        /// <summary>Chaînes Xtream dont le guide en grille reste en mémoire (les moins récemment demandées partent).</summary>
        const int GuideChannelsMax = 200;
        /// <summary>Requêtes du guide en grille en même temps, toutes chaînes confondues : le serveur n'est pas inondé.</summary>
        const int GuideRequestsMax = 4;
        /// <summary>Programme d'une chaîne sur plusieurs jours : jours montrés après aujourd'hui.</summary>
        const int DaysAhead = 7;
        /// <summary>Chaînes dont le programme sur plusieurs jours reste en mémoire (les moins récemment ouvertes partent).</summary>
        const int DaysChannelsMax = 6;
        const string ServerClockName = "server-time.json";
        /// <summary>Nouvel essai après une réponse inutilisable ou un échec.</summary>
        static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(30);
        /// <summary>Annulation : attente maximale du nettoyage du téléchargement arrêté (fichiers partiels).</summary>
        static readonly TimeSpan CancelCleanup = TimeSpan.FromSeconds(1);

        public AccountInfo Account { get; private set; }

        /// <summary>
        /// Dernière erreur du guide TV (XMLTV d'une playlist), lisible et traduite : null si son dernier
        /// chargement a réussi, ou s'il n'y a pas de guide.
        /// </summary>
        public string LastGuideError { get; private set; }

        /// <summary>
        /// Playlist sans guide TV : ni annoncé par elle, ni ajouté avec la source (connu à la première demande de programmes).
        /// </summary>
        public bool NoGuide { get; private set; }

        /// <summary>
        /// Une mise à jour en arrière-plan (copie périmée rendue tout de suite, ou <see cref="RefreshStaleAsync"/>) a
        /// remplacé au moins une liste par une version différente. La nouvelle est déjà en mémoire : il suffit de la
        /// redemander, sans « force ». Levé sur n'importe quel fil, une seule fois pour des mises à jour simultanées.
        /// </summary>
        public event Action ListsUpdated;

        enum Mode
        {
            /// <summary>Copie du cache (même périmée : rendue tout de suite), téléchargement s'il n'y en a pas.</summary>
            Normal,
            /// <summary>Téléchargement (« Réessayer », connexion d'une nouvelle source).</summary>
            Force,
            /// <summary>Mise à jour : téléchargement seulement si la copie est périmée ; rien rendu si rien de neuf.</summary>
            Background,
        }

        const string PlaylistName = "playlist.m3u";
        const string LiveCategoriesName = "live_categories.json", LiveStreamsName = "live_streams.json";
        const string LiveKey = "live", VodCategoriesKey = "vod-categories", SeriesCategoriesKey = "series-categories",
                     AllMoviesKey = "movies", AllSeriesKey = "series", PlaylistKey = "playlist";

        static string MoviesKey(string category) => "movies/" + category;
        static string SeriesKey(string category) => "series/" + category;

        /// <summary>Liste demandée au moins une fois : sa valeur en mémoire (null si oubliée) et comment la recharger.</summary>
        sealed class Slot
        {
            public object Value;
            /// <summary>Moment où sa copie du cache devient périmée.</summary>
            public DateTime StaleAt = DateTime.MinValue;
            /// <summary>Dernier remplacement par une version téléchargée : un chargement commencé avant ne l'écrase pas.</summary>
            public long NewestAt;
            public Func<Mode, CancellationToken, Task<Got>> Load;
        }

        /// <summary>Résultat d'un chargement de liste.</summary>
        sealed class Got
        {
            public object Value;
            /// <summary>Copie périmée rendue : une mise à jour en arrière-plan est voulue.</summary>
            public bool Stale;
            /// <summary>Valeur tirée d'un nouveau téléchargement.</summary>
            public bool Downloaded;
            /// <summary>Mise à jour : une nouvelle version, différente, a pris la place de l'ancienne.</summary>
            public bool Replaced;
            public DateTime StaleAt = DateTime.MaxValue;
            /// <summary>Playlist dont la valeur est tirée (sources playlist et démo).</summary>
            public M3UCatalog From;
        }

        /// <summary>Entrée du cache chargée (liste Xtream).</summary>
        sealed class Part<T>
        {
            public List<T> List;
            public bool Stale, Downloaded, Replaced;
            public DateTime StaleAt = DateTime.MaxValue;
        }

        /// <summary>Résultat d'un téléchargement partagé.</summary>
        sealed class Fetched<TValue> where TValue : class
        {
            /// <summary>
            /// Valeur à utiliser. Null quand le téléchargement a été lancé par une mise à jour en arrière-plan et
            /// n'apporte rien : contenu identique, ou échec avec une ancienne copie (alors relue par qui en a besoin).
            /// </summary>
            public TValue Value;
            public bool Replaced;
            public DateTime StaleAt;
            public FluxException Error;
        }

        /// <summary>
        /// Lecture ou téléchargement d'une entrée du cache, partagé par tous les appels qui arrivent pendant qu'il
        /// tourne. Il n'est arrêté que si tous ceux qui l'attendent ont annulé (jamais s'il est attendu sans jeton),
        /// et un chargement abandonné n'est plus proposé aux appels suivants.
        /// </summary>
        abstract class SharedOp
        {
            public readonly CancellationTokenSource Cancel = new CancellationTokenSource();
            public int Waiters;
            public bool Pinned, Abandoned;
            public abstract bool IsDone { get; }
        }

        sealed class SharedOp<R> : SharedOp
        {
            public readonly TaskCompletionSource<R> Done = new TaskCompletionSource<R>(TaskCreationOptions.RunContinuationsAsynchronously);
            public override bool IsDone => Done.Task.IsCompleted;
        }

        readonly object gate = new object();
        readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>(StringComparer.Ordinal);
        readonly Dictionary<string, SharedOp> ops = new Dictionary<string, SharedOp>(StringComparer.Ordinal);
        /// <summary>Mises à jour en arrière-plan en cours, une par liste.</summary>
        readonly Dictionary<string, Task> updating = new Dictionary<string, Task>(StringComparer.Ordinal);
        /// <summary>Mises à jour en cours (et lot de <see cref="RefreshStaleAsync"/>) : l'avis part quand il n'y en a plus.</summary>
        int updatingCount;
        bool updatePending;
        /// <summary>Nouvelle version reçue pendant que la mémoire était libérée : signalée au retour de veille.</summary>
        bool missedUpdate;
        /// <summary>Change quand les listes en mémoire sont oubliées : un chargement plus ancien ne les remet pas.</summary>
        int generation;
        /// <summary>Change à « Actualiser » et à la déconnexion : les mises à jour lancées avant ne préviennent plus.</summary>
        int epoch;
        long clock;
        /// <summary>« Actualiser » demandé : chaque entrée du cache est retéléchargée une fois, même fraîche.</summary>
        bool refreshRequested;
        readonly HashSet<string> refreshed = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Entrées dont le dernier téléchargement a raté (l'ancienne copie sert), et pourquoi.</summary>
        readonly Dictionary<string, FluxException> kept = new Dictionary<string, FluxException>(StringComparer.Ordinal);

        /// <summary>Programmes en cours et à venir d'une chaîne Xtream ; Failed : pas de réponse, la dernière connue sert.</summary>
        readonly Dictionary<string, (DateTimeOffset At, List<Programme> List, bool Failed)> epg = new Dictionary<string, (DateTimeOffset, List<Programme>, bool)>();
        readonly Dictionary<string, Task<List<Programme>>> epgInFlight = new Dictionary<string, Task<List<Programme>>>();
        Dictionary<string, List<Programme>> xmltv;
        /// <summary>Guide en mémoire : lu à ce moment-là, à relire à partir de xmltvNext.</summary>
        DateTimeOffset xmltvParsedAt, xmltvNext;
        Task xmltvTask;
        /// <summary>Dernier chargement du guide raté (aucune adresse n'a répondu utilement).</summary>
        bool xmltvFailed;
        /// <summary>Playlist remplacée : le guide est relu (chaînes ajoutées) à sa prochaine demande.</summary>
        volatile bool guideOutdated;

        /// <summary>Guide en grille d'une chaîne Xtream (get_simple_data_table), gardé en mémoire.</summary>
        sealed class GuideEntry
        {
            public List<Programme> List;
            /// <summary>À redemander à partir de ce moment (20 min après la réponse, 2 min après un échec).</summary>
            public DateTimeOffset Until;
            /// <summary>Le serveur n'a pas répondu à la dernière demande.</summary>
            public bool Failed;
            /// <summary>Dernière demande (les moins récentes partent quand il y en a trop).</summary>
            public long Used;
        }

        readonly object guideGate = new object();
        readonly Dictionary<string, GuideEntry> guides = new Dictionary<string, GuideEntry>(StringComparer.Ordinal);
        /// <summary>Programme sur plusieurs jours des dernières chaînes ouvertes (<see cref="DaysAsync"/>), par identifiant.</summary>
        readonly Dictionary<string, GuideEntry> days = new Dictionary<string, GuideEntry>(StringComparer.Ordinal);
        long guideClock;
        readonly SemaphoreSlim guideRequests = new SemaphoreSlim(GuideRequestsMax, GuideRequestsMax);
        /// <summary>Fuseau du serveur enregistré à la dernière vérification du compte (lu une fois).</summary>
        AccountInfo savedClock;
        bool savedClockRead;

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
                foreach (var slot in slots.Values) slot.Value = null;
            }
            epg.Clear();
            epgInFlight.Clear();
            lock (guideGate)
            {
                guides.Clear();
                days.Clear();
            }
            xmltv = null;
            xmltvTask = null;
            xmltvParsedAt = default;
            xmltvNext = default;
            xmltvFailed = false;
            guideOutdated = false;
        }

        /// <summary>Déconnexion : téléchargements en cours arrêtés, cache disque effacé, listes oubliées.</summary>
        public void ClearCache()
        {
            List<SharedOp> running;
            lock (gate)
            {
                epoch++;
                running = ops.Values.ToList();
                ops.Clear();
                foreach (var op in running) op.Abandoned = true;
            }
            // Rien n'est réécrit dans le cache effacé par un téléchargement qui finirait après
            foreach (var op in running) Stop(op);
            cache.Clear();
            ForgetLists();
            lock (gate)
            {
                slots.Clear();
                refreshRequested = false;
                refreshed.Clear();
                kept.Clear();
                missedUpdate = false;
                savedClock = null;
                savedClockRead = false;
            }
            LastGuideError = null;
            NoGuide = false;
            PlaybackResolver.Forget(Source);
        }

        /// <summary>
        /// « Actualiser les listes » : oublie toutes les listes en mémoire (playlist, chaînes, catégories,
        /// films, séries, guide), et chacune sera retéléchargée à sa prochaine demande, même si sa copie a
        /// moins de 12 h (cette demande attend le téléchargement). Le cache disque n'est pas effacé : si le
        /// serveur ne répond pas ou renvoie une page d'erreur, l'ancienne copie sert.
        /// </summary>
        public void RequestRefresh()
        {
            ForgetLists();
            lock (gate)
            {
                epoch++;
                refreshRequested = true;
                refreshed.Clear();
                kept.Clear();
                missedUpdate = false;
            }
        }

        /// <summary>
        /// Pourquoi les chaînes n'ont pas pu être actualisées : le dernier téléchargement a raté et <see cref="LiveAsync"/>
        /// a rendu l'ancienne liste, sans erreur. Null si elles sont à jour.
        /// </summary>
        public FluxException LiveRefreshError
        {
            get
            {
                lock (gate)
                    foreach (var name in Source.Kind == SourceKind.Xtream ? new[] { LiveStreamsName, LiveCategoriesName } : new[] { PlaylistName })
                        if (kept.TryGetValue(name, out var error)) return error;
                return null;
            }
        }

        /// <summary>
        /// Libère la mémoire (app en arrière-plan) : les listes seront relues du cache disque à leur prochaine
        /// demande, sans téléchargement si leur copie est encore valable.
        /// </summary>
        public void ReleaseMemory() => ForgetLists();

        /// <summary>À télécharger : demandé, absent ou trop vieux, ou pas encore retéléchargé depuis « Actualiser ».</summary>
        bool NeedsDownload(string name, TimeSpan maxAge, bool force) => force || !cache.IsFresh(name, maxAge) || RefreshPending(name);

        bool RefreshPending(string name)
        {
            lock (gate) return refreshRequested && !refreshed.Contains(name);
        }

        void MarkAttempted(string name)
        {
            lock (gate)
            {
                if (refreshRequested) refreshed.Add(name);
                kept.Remove(name);
            }
        }

        /// <summary>Date à donner à une entrée gardée faute de mieux : elle sera redemandée dans une demi-heure.</summary>
        static DateTime RetrySoon(TimeSpan maxAge) => DateTime.UtcNow - maxAge + RetryDelay;

        static DateTime Earliest(DateTime a, DateTime b) => a < b ? a : b;

        // ───────────────────────────── Compte ─────────────────────────────

        /// <summary>
        /// Vérifie le compte Xtream (échéance, connexions…). Sans effet pour une playlist. Compte expiré,
        /// banni ou désactivé : <see cref="Account"/> est gardé, et l'erreur (AccountInactive) le porte.
        /// Annulé : OperationCanceledException, <see cref="Account"/> inchangé.
        /// </summary>
        public async Task<AccountInfo> CheckAccountAsync(CancellationToken cancel = default)
        {
            if (Source.Kind != SourceKind.Xtream) return null;
            cancel.ThrowIfCancellationRequested();
            var info = XtreamParse.Account(await RawAsync(null, TimeSpan.FromSeconds(20), cancel));
            // Certains panels refusent la connexion d'un compte expiré : son état explique mieux le refus
            if (!info.Authenticated && !IsInactiveStatus(info.Status)) throw new FluxException(FluxError.AuthRefused);
            Account = info;
            RememberServerClock(info);
            if (!info.IsActive) throw new FluxException(FluxError.AccountInactive, info.Status ?? "inactif", account: info);
            return info;
        }

        static bool IsInactiveStatus(string status) =>
            status != null && (status.Equals("expired", StringComparison.OrdinalIgnoreCase)
                               || status.Equals("banned", StringComparison.OrdinalIgnoreCase)
                               || status.Equals("disabled", StringComparison.OrdinalIgnoreCase));

        // ───────────────────────────── Listes ─────────────────────────────

        /// <summary>
        /// Chaînes en direct. Copie de plus de 12 h : rendue tout de suite et mise à jour en arrière-plan.
        /// <paramref name="force"/> : téléchargées (l'ancienne copie sert si le serveur échoue). Annulé :
        /// OperationCanceledException, cache inchangé.
        /// </summary>
        public Task<LiveCatalog> LiveAsync(bool force = false, CancellationToken cancel = default) =>
            ListAsync<LiveCatalog>(LiveKey, force, cancel, LoadLiveAsync);

        public Task<List<Category>> VodCategoriesAsync(bool force = false, CancellationToken cancel = default) =>
            ListAsync<List<Category>>(VodCategoriesKey, force, cancel, (mode, c) => Source.Kind == SourceKind.Xtream
                ? XtreamListAsync<Category>("vod_categories.json", mode, "get_vod_categories", TimeSpan.FromSeconds(45), XtreamParse.Categories, c)
                : FromPlaylistAsync(mode == Mode.Force, c, p => p.VodCategories));

        public Task<List<Movie>> MoviesAsync(string category, bool force = false) =>
            ListAsync<List<Movie>>(MoviesKey(category), force, CancellationToken.None, (mode, c) => Source.Kind == SourceKind.Xtream
                ? XtreamListAsync<Movie>("vod_" + category + ".json", mode, "get_vod_streams", TimeSpan.FromSeconds(90), XtreamParse.VodStreams, c,
                    ("category_id", category))
                : FromPlaylistAsync(false, c, p => p.Movies.Where(x => x.CategoryId == category).ToList()));

        /// <summary>Tous les films (recherche, nouveautés). Une seule requête, mise en cache.</summary>
        public Task<List<Movie>> AllMoviesAsync(bool force = false) =>
            ListAsync<List<Movie>>(AllMoviesKey, force, CancellationToken.None, (mode, c) => Source.Kind == SourceKind.Xtream
                ? XtreamListAsync<Movie>("vod_all.json", mode, "get_vod_streams", TimeSpan.FromSeconds(180), XtreamParse.VodStreams, c)
                : FromPlaylistAsync(false, c, p => p.Movies));

        public Task<List<Category>> SeriesCategoriesAsync(bool force = false, CancellationToken cancel = default) =>
            ListAsync<List<Category>>(SeriesCategoriesKey, force, cancel, (mode, c) => Source.Kind == SourceKind.Xtream
                ? XtreamListAsync<Category>("series_categories.json", mode, "get_series_categories", TimeSpan.FromSeconds(45), XtreamParse.Categories, c)
                : FromPlaylistAsync(mode == Mode.Force, c, p => p.SeriesCategories));

        public Task<List<Series>> SeriesAsync(string category, bool force = false) =>
            ListAsync<List<Series>>(SeriesKey(category), force, CancellationToken.None, (mode, c) => Source.Kind == SourceKind.Xtream
                ? XtreamListAsync<Series>("series_" + category + ".json", mode, "get_series", TimeSpan.FromSeconds(90), XtreamParse.SeriesList, c,
                    ("category_id", category))
                : FromPlaylistAsync(false, c, p => p.Series.Where(x => x.CategoryId == category).ToList()));

        public Task<List<Series>> AllSeriesAsync(bool force = false) =>
            ListAsync<List<Series>>(AllSeriesKey, force, CancellationToken.None, (mode, c) => Source.Kind == SourceKind.Xtream
                ? XtreamListAsync<Series>("series_all.json", mode, "get_series", TimeSpan.FromSeconds(180), XtreamParse.SeriesList, c)
                : FromPlaylistAsync(false, c, p => p.Series));

        /// <summary>
        /// Met à jour en arrière-plan, l'une après l'autre, les listes déjà demandées dont la copie est périmée
        /// (retour de veille ; rien pour la démo). <see cref="ListsUpdated"/> est levé une fois à la fin si l'une
        /// d'elles a changé, ou si une nouvelle version est arrivée pendant que la mémoire était libérée. Un échec
        /// garde l'ancienne liste, avec un nouvel essai une demi-heure plus tard. Ne lève jamais.
        /// </summary>
        public Task RefreshStaleAsync()
        {
            if (Source.Kind == SourceKind.Demo) return Task.CompletedTask;
            lock (gate) updatingCount++;
            return Task.Run(async () =>
            {
                try
                {
                    // Chaque liste regarde la date de sa copie : rien n'est téléchargé si elle est encore fraîche
                    List<string> keys;
                    lock (gate) keys = slots.Keys.Where(k => k == TargetOf(k)).ToList();
                    foreach (var key in keys)
                        await UpdateInBackground(key).ConfigureAwait(false);
                }
                catch (Exception) { }
                finally
                {
                    lock (gate)
                        if (missedUpdate)
                        {
                            missedUpdate = false;
                            updatePending = true;
                        }
                    EndUpdate();
                }
            });
        }

        /// <summary>
        /// Liste gardée en mémoire, sinon chargée. Copie gardée trop longtemps ou copie périmée du cache : rendue
        /// tout de suite, et mise à jour en arrière-plan.
        /// </summary>
        async Task<T> ListAsync<T>(string key, bool force, CancellationToken cancel, Func<Mode, CancellationToken, Task<Got>> load) where T : class
        {
            cancel.ThrowIfCancellationRequested();
            Slot slot;
            object known = null;
            bool expired = false;
            int gen;
            long started;
            lock (gate)
            {
                slot = SlotOf(key, load);
                if (!force && slot.Value != null)
                {
                    known = slot.Value;
                    expired = DateTime.UtcNow > ExpiryOf(slot);
                }
                gen = generation;
                started = ++clock;
            }
            if (known != null)
            {
                // App ouverte depuis plus de 12 h : la liste sert encore, sa mise à jour se fait derrière
                if (expired) _ = UpdateInBackground(TargetOf(key));
                return (T)known;
            }
            var got = await load(force ? Mode.Force : Mode.Normal, cancel).ConfigureAwait(false);
            Keep(slot, got, gen, started);
            if (got.Stale) _ = UpdateInBackground(TargetOf(key));
            return (T)got.Value;
        }

        /// <summary>Emplacement d'une liste (créé à sa première demande). Sous le verrou.</summary>
        Slot SlotOf(string key, Func<Mode, CancellationToken, Task<Got>> load)
        {
            if (!slots.TryGetValue(key, out var slot)) slots[key] = slot = new Slot { Load = load };
            return slot;
        }

        /// <summary>Validité d'une liste en mémoire : celle de sa copie du cache (de la playlist, pour une playlist). Sous le verrou.</summary>
        DateTime ExpiryOf(Slot slot)
        {
            if (Source.Kind == SourceKind.Xtream) return slot.StaleAt;
            return slots.TryGetValue(PlaylistKey, out var p) ? p.StaleAt : DateTime.MaxValue;
        }

        /// <summary>Liste à mettre à jour pour en rafraîchir une autre : la playlist, pour tout ce qui en est tiré.</summary>
        string TargetOf(string key) => Source.Kind == SourceKind.Xtream ? key : PlaylistKey;

        M3UCatalog PlaylistValue() => slots.TryGetValue(PlaylistKey, out var p) ? p.Value as M3UCatalog : null;

        /// <summary>
        /// Garde une liste chargée, sauf si les listes ont été oubliées entre-temps, si une version téléchargée
        /// l'a remplacée depuis le début de ce chargement, ou si elle vient d'une playlist remplacée depuis.
        /// </summary>
        void Keep(Slot slot, Got got, int gen, long started)
        {
            if (got.Value == null) return;
            lock (gate)
            {
                if (gen != generation || slot.NewestAt > started) return;
                if (got.From != null && !ReferenceEquals(PlaylistValue(), got.From)) return;
                slot.Value = got.Value;
                slot.StaleAt = got.StaleAt;
                if (got.Downloaded) slot.NewestAt = ++clock;
            }
        }

        async Task<Got> LoadLiveAsync(Mode mode, CancellationToken cancel)
        {
            if (Source.Kind != SourceKind.Xtream)
                return await FromPlaylistAsync(mode == Mode.Force, cancel,
                    p => new LiveCatalog { Categories = p.LiveCategories, Channels = p.Live }).ConfigureAwait(false);
            Task<Part<Category>> Categories(Mode m) =>
                XtreamEntryAsync<Category>(LiveCategoriesName, m, "get_live_categories", TimeSpan.FromSeconds(45), XtreamParse.Categories, cancel);
            Task<Part<LiveChannel>> Channels(Mode m) =>
                XtreamEntryAsync<LiveChannel>(LiveStreamsName, m, "get_live_streams", TimeSpan.FromSeconds(90), XtreamParse.LiveStreams, cancel);
            var cats = await Categories(mode).ConfigureAwait(false);
            var channels = await Channels(mode).ConfigureAwait(false);
            var replaced = cats.Replaced || channels.Replaced;
            if (mode == Mode.Background)
            {
                if (!replaced) return new Got { StaleAt = Earliest(cats.StaleAt, channels.StaleAt) };
                // Une seule des deux listes a changé : l'autre est relue du cache
                if (cats.List == null) cats = await Categories(Mode.Normal).ConfigureAwait(false);
                if (channels.List == null) channels = await Channels(Mode.Normal).ConfigureAwait(false);
            }
            var c = cats.List;
            var ch = channels.List;
            var live = await Task.Run(() =>
            {
                // Copie : la liste lue peut être partagée avec un autre appel en cours
                var all = c.ToList();
                // Chaînes sans catégorie connue : regroupées dans « Autres »
                var known = new HashSet<string>(all.Select(x => x.Id));
                if (ch.Any(x => !known.Contains(x.CategoryId))) all.Add(new Category("", Tr.T("Autres", "Other")));
                return new LiveCatalog { Categories = all, Channels = ch };
            }).ConfigureAwait(false);
            return new Got
            {
                Value = live,
                Stale = cats.Stale || channels.Stale,
                Downloaded = cats.Downloaded || channels.Downloaded || replaced,
                Replaced = replaced,
                StaleAt = Earliest(cats.StaleAt, channels.StaleAt),
            };
        }

        async Task<Got> XtreamListAsync<T>(string name, Mode mode, string action, TimeSpan timeout, ListParser<T> parse,
                                           CancellationToken cancel, params (string, string)[] parameters)
        {
            var part = await XtreamEntryAsync(name, mode, action, timeout, parse, cancel, parameters).ConfigureAwait(false);
            return new Got { Value = part.List, Stale = part.Stale, Downloaded = part.Downloaded || part.Replaced, Replaced = part.Replaced, StaleAt = part.StaleAt };
        }

        async Task<Got> FromPlaylistAsync(bool force, CancellationToken cancel, Func<M3UCatalog, object> pick)
        {
            var p = await PlaylistAsync(force, cancel).ConfigureAwait(false);
            var cat = (M3UCatalog)p.Value;
            return new Got { Value = pick(cat), Stale = p.Stale, StaleAt = p.StaleAt, From = cat };
        }

        // ───────────────────────────── Mises à jour en arrière-plan ─────────────────────────────

        /// <summary>Met une liste à jour en arrière-plan (une seule mise à jour à la fois par liste). Ne lève jamais.</summary>
        Task UpdateInBackground(string key)
        {
            if (Source.Kind == SourceKind.Demo) return Task.CompletedTask;
            lock (gate)
            {
                if (updating.TryGetValue(key, out var running)) return running;
                if (!slots.ContainsKey(key)) return Task.CompletedTask;
                updatingCount++;
                var task = Task.Run(() => UpdateAsync(key));
                updating[key] = task;
                return task;
            }
        }

        async Task UpdateAsync(string key)
        {
            bool replaced = false;
            try { replaced = await RefreshSlotAsync(key).ConfigureAwait(false); }
            catch (Exception) { }
            lock (gate)
            {
                updating.Remove(key);
                if (replaced) updatePending = true;
            }
            EndUpdate();
        }

        /// <summary>Fin d'une mise à jour : l'avis part quand toutes celles en cours sont finies.</summary>
        void EndUpdate()
        {
            bool raise;
            lock (gate)
            {
                raise = --updatingCount == 0 && updatePending;
                if (raise) updatePending = false;
            }
            if (!raise) return;
            // Un abonné en erreur n'arrête rien
            try { ListsUpdated?.Invoke(); }
            catch (Exception) { }
        }

        /// <summary>Recharge une liste en arrière-plan ; vrai si une nouvelle version, différente, l'a remplacée en mémoire.</summary>
        async Task<bool> RefreshSlotAsync(string key)
        {
            Slot slot;
            int gen, ep;
            lock (gate)
            {
                if (!slots.TryGetValue(key, out slot)) return false;
                gen = generation;
                ep = epoch;
            }
            Got got;
            try { got = await slot.Load(Mode.Background, CancellationToken.None).ConfigureAwait(false); }
            catch (Exception)
            {
                // Échec sans ancienne copie : nouvel essai dans une demi-heure, pas à chaque demande
                lock (gate) if (gen == generation) slot.StaleAt = DateTime.UtcNow + RetryDelay;
                return false;
            }
            var cat = got.Replaced ? got.Value as M3UCatalog : null;
            if (cat != null && IsEpoch(ep)) PlaybackResolver.Remember(Source, cat);
            lock (gate)
            {
                // « Actualiser » ou déconnexion entre-temps : l'app recharge déjà tout
                if (ep != epoch) return false;
                if (gen != generation)
                {
                    // Mémoire libérée entre-temps (app en arrière-plan) : signalé au retour
                    if (got.Replaced) missedUpdate = true;
                    return false;
                }
                slot.StaleAt = got.StaleAt;
                if (!got.Replaced || got.Value == null) return false;
                if (key == PlaylistKey) return AdoptPlaylist(slot, cat, got.StaleAt, gen, long.MaxValue, true);
                slot.Value = got.Value;
                slot.NewestAt = ++clock;
                return true;
            }
        }

        bool IsEpoch(int ep) { lock (gate) return ep == epoch; }

        // ───────────────────────────── Chargements partagés ─────────────────────────────

        /// <summary>
        /// Rejoint le chargement en cours de cette entrée, ou le lance. Le jeton n'arrête que cet appel ; le
        /// chargement lui-même n'est arrêté que si plus personne ne l'attend.
        /// </summary>
        async Task<R> SharedAsync<R>(string key, Func<CancellationToken, Task<R>> start, CancellationToken cancel)
        {
            SharedOp<R> op;
            bool owner = false;
            lock (gate)
            {
                ops.TryGetValue(key, out var found);
                op = found as SharedOp<R>;
                if (op == null || op.Abandoned || op.IsDone)
                {
                    op = new SharedOp<R>();
                    ops[key] = op;
                    owner = true;
                }
                if (cancel.CanBeCanceled) op.Waiters++;
                else op.Pinned = true;
            }
            if (owner) _ = RunSharedAsync(key, op, start);
            return await WaitAsync(key, op, cancel).ConfigureAwait(false);
        }

        async Task RunSharedAsync<R>(string key, SharedOp<R> op, Func<CancellationToken, Task<R>> start)
        {
            try
            {
                // Hors du fil de l'appelant : rien de ce travail ne revient sur le fil de l'interface
                var result = await Task.Run(() => start(op.Cancel.Token)).ConfigureAwait(false);
                op.Done.TrySetResult(result);
            }
            catch (OperationCanceledException)
            {
                op.Done.TrySetCanceled();
            }
            catch (Exception e)
            {
                op.Done.TrySetException(e);
                // Plus personne ne l'attend peut-être : erreur marquée comme vue
                _ = op.Done.Task.ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            finally
            {
                lock (gate)
                    if (ops.TryGetValue(key, out var current) && ReferenceEquals(current, op)) ops.Remove(key);
            }
        }

        async Task<R> WaitAsync<R>(string key, SharedOp<R> op, CancellationToken cancel)
        {
            if (!cancel.CanBeCanceled) return await op.Done.Task.ConfigureAwait(false);
            var stop = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancel.Register(() => stop.TrySetResult(true)))
            {
                if (await Task.WhenAny(op.Done.Task, stop.Task).ConfigureAwait(false) != op.Done.Task)
                {
                    // Dernier à l'attendre : téléchargement arrêté, et son nettoyage (fichiers partiels) attendu un instant
                    if (Leave(key, op)) await Task.WhenAny(op.Done.Task, Task.Delay(CancelCleanup)).ConfigureAwait(false);
                    throw new OperationCanceledException(cancel);
                }
            }
            return await op.Done.Task.ConfigureAwait(false);
        }

        /// <summary>Un appel annulé n'attend plus : le chargement est arrêté si plus personne ne l'attend (vrai alors).</summary>
        bool Leave(string key, SharedOp op)
        {
            lock (gate)
            {
                op.Waiters--;
                if (op.Waiters > 0 || op.Pinned || op.Abandoned || op.IsDone) return false;
                op.Abandoned = true;
                if (ops.TryGetValue(key, out var current) && ReferenceEquals(current, op)) ops.Remove(key);
            }
            Stop(op);
            return true;
        }

        static void Stop(SharedOp op)
        {
            try { op.Cancel.Cancel(); }
            catch (AggregateException) { }
            catch (ObjectDisposedException) { }
        }

        /// <summary>Même contenu que la copie du cache : elle redevient fraîche, la liste en mémoire reste.</summary>
        Fetched<TValue> Unchanged<TValue>(string name, CancellationToken cancel) where TValue : class
        {
            cancel.ThrowIfCancellationRequested();
            cache.Touch(name, DateTime.UtcNow);
            return new Fetched<TValue> { StaleAt = DateTime.UtcNow + CatalogMaxAge };
        }

        /// <summary>
        /// Échec (hors ligne, serveur en panne, réponse inutilisable) avec une ancienne copie : elle reste, et le
        /// prochain essai a lieu dans une demi-heure, pas à chaque demande. Relue seulement si on en a besoin.
        /// <paramref name="same"/> : réponse aussi vide que l'ancienne (source sans chaînes…), ce n'est pas un échec.
        /// </summary>
        async Task<Fetched<TValue>> KeepOldAsync<TValue>(string name, FluxException error, bool needValue, Func<TValue> readOld, bool same = false) where TValue : class
        {
            cache.Touch(name, RetrySoon(CatalogMaxAge));
            if (!same) lock (gate) kept[name] = error;
            var result = new Fetched<TValue> { Error = error, StaleAt = DateTime.UtcNow + RetryDelay };
            if (!needValue) return result;
            result.Value = await Task.Run(readOld).ConfigureAwait(false);
            if (result.Value == null) throw error;
            return result;
        }

        // ───────────────────────────── Playlist ─────────────────────────────

        /// <summary>Playlist en mémoire, sinon lue du cache (même périmée) ou téléchargée (sources playlist et démo).</summary>
        async Task<Got> PlaylistAsync(bool force, CancellationToken cancel)
        {
            Slot slot;
            int gen;
            long started;
            lock (gate)
            {
                slot = SlotOf(PlaylistKey, LoadPlaylistEntryAsync);
                if (Source.Kind == SourceKind.Demo && slot.Value == null)
                {
                    slot.Value = Demo.Catalog;
                    slot.StaleAt = DateTime.MaxValue;
                }
                var known = force && Source.Kind != SourceKind.Demo ? null : slot.Value as M3UCatalog;
                if (known != null) return new Got { Value = known, Stale = DateTime.UtcNow > slot.StaleAt, StaleAt = slot.StaleAt, From = known };
                gen = generation;
                started = ++clock;
            }
            var got = await LoadPlaylistEntryAsync(force ? Mode.Force : Mode.Normal, cancel).ConfigureAwait(false);
            var cat = (M3UCatalog)got.Value;
            PlaybackResolver.Remember(Source, cat);
            lock (gate) AdoptPlaylist(slot, cat, got.StaleAt, gen, started, got.Downloaded);
            got.From = cat;
            return got;
        }

        /// <summary>
        /// Playlist gardée en mémoire ; les listes tirées de l'ancienne sont refaites à leur prochaine demande, et le
        /// guide est relu (chaînes ajoutées ou retirées). Sous le verrou.
        /// </summary>
        bool AdoptPlaylist(Slot slot, M3UCatalog cat, DateTime staleAt, int gen, long started, bool downloaded)
        {
            if (gen != generation || slot.NewestAt > started) return false;
            var old = slot.Value as M3UCatalog;
            slot.Value = cat;
            slot.StaleAt = staleAt;
            if (downloaded) slot.NewestAt = ++clock;
            if (old != null && !ReferenceEquals(old, cat))
            {
                foreach (var other in slots)
                    if (other.Key != PlaylistKey) other.Value.Value = null;
                guideOutdated = true;
            }
            return true;
        }

        /// <summary>Chargement de la playlist selon le mode (voir <see cref="Mode"/>).</summary>
        async Task<Got> LoadPlaylistEntryAsync(Mode mode, CancellationToken cancel)
        {
            if (Source.Kind == SourceKind.Demo) return new Got { Value = mode == Mode.Background ? null : Demo.Catalog };
            var written = cache.WrittenAt(PlaylistName);
            bool pending = RefreshPending(PlaylistName);
            var staleAt = written.HasValue ? written.Value + CatalogMaxAge : DateTime.MinValue;
            bool stale = written.HasValue && DateTime.UtcNow > staleAt;
            if (mode == Mode.Background)
            {
                if (written.HasValue && !stale && !pending) return new Got { StaleAt = staleAt };
                var d = await SharedAsync("d:" + PlaylistName, c => DownloadPlaylistAsync(false, c), CancellationToken.None).ConfigureAwait(false);
                return new Got { Value = d.Replaced ? d.Value : null, Replaced = d.Replaced, Downloaded = d.Replaced, StaleAt = d.StaleAt };
            }
            if (mode == Mode.Normal && written.HasValue && !pending)
            {
                var cached = await SharedAsync("r:" + PlaylistName, c => ReadPlaylistCacheAsync(), cancel).ConfigureAwait(false);
                if (cached != null) return new Got { Value = cached, Stale = stale, StaleAt = staleAt };
                // Copie illisible : retéléchargée
            }
            var f = await SharedAsync("d:" + PlaylistName, c => DownloadPlaylistAsync(true, c), cancel).ConfigureAwait(false);
            if (f.Value != null) return new Got { Value = f.Value, Downloaded = f.Replaced, StaleAt = f.StaleAt };
            // Téléchargement lancé par une mise à jour en arrière-plan : rien de neuf, ou échec ; l'ancienne copie sert
            var old = await SharedAsync("r:" + PlaylistName, c => ReadPlaylistCacheAsync(), cancel).ConfigureAwait(false);
            if (old != null) return new Got { Value = old, StaleAt = f.StaleAt };
            throw f.Error ?? new FluxException(FluxError.EmptyPlaylist);
        }

        /// <summary>Playlist du cache (même périmée), prête à servir ; null si elle est illisible ou vide.</summary>
        Task<M3UCatalog> ReadPlaylistCacheAsync()
        {
            var file = cache.PathOf(PlaylistName);
            return Task.Run(() =>
            {
                var cat = ReadPlaylist(file);
                return cat.IsEmpty ? null : Finish(cat);
            });
        }

        /// <summary>Adresse du guide saisie avec la source, à la place de celle annoncée par la playlist.</summary>
        M3UCatalog Finish(M3UCatalog cat)
        {
            if (!string.IsNullOrEmpty(Source.EpgUrl)) cat.EpgUrl = Source.EpgUrl;
            return cat;
        }

        /// <summary>
        /// Téléchargée à part, puis vérifiée : une page d'erreur du serveur ne remplace jamais une playlist qui
        /// marche (elle restait en cache 12 h). Hors ligne, la dernière playlist connue fait l'affaire.
        /// </summary>
        async Task<Fetched<M3UCatalog>> DownloadPlaylistAsync(bool needValue, CancellationToken cancel)
        {
            const string name = PlaylistName;
            var file = cache.PathOf(name);
            using (await FileGate.EnterAsync(file, cancel).ConfigureAwait(false))
            {
                var fresh = cache.PathOf("playlist.new");
                bool hadOld = cache.Exists(name), cancelled = false;
                FluxException error;
                try
                {
                    await HttpLoader.DownloadAsync(Source.PlaylistUrl, fresh, TimeSpan.FromSeconds(120), cancel).ConfigureAwait(false);
                    if (!needValue && hadOld && await Task.Run(() => DiskCache.SameContent(fresh, file)).ConfigureAwait(false))
                        return Unchanged<M3UCatalog>(name, cancel);
                    var read = await Task.Run(() => ReadPlaylist(fresh)).ConfigureAwait(false);
                    cancel.ThrowIfCancellationRequested();
                    if (!read.IsEmpty)
                    {
                        cache.Replace(name, fresh);
                        return new Fetched<M3UCatalog> { Value = Finish(read), Replaced = true, StaleAt = DateTime.UtcNow + CatalogMaxAge };
                    }
                    if (!hadOld) throw new FluxException(FluxError.EmptyPlaylist);
                    // Réponse inutilisable : l'ancienne playlist reste
                    error = new FluxException(FluxError.EmptyPlaylist);
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    throw;
                }
                catch (FluxException e)
                {
                    if (!hadOld) throw;
                    error = e;
                }
                finally
                {
                    cache.Delete("playlist.new");
                    if (!cancelled) MarkAttempted(name);
                }
                return await KeepOldAsync(name, error, needValue, () =>
                {
                    var old = ReadPlaylist(file);
                    return old.IsEmpty ? null : Finish(old);
                }).ConfigureAwait(false);
            }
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

        // ───────────────────────────── Listes Xtream ─────────────────────────────

        /// <summary>
        /// Liste Xtream selon le mode (voir <see cref="Mode"/>) : lecture du cache ou téléchargement, partagés avec
        /// les appels qui arrivent pendant qu'ils tournent (une recherche tapée vite ne relance rien).
        /// </summary>
        async Task<Part<T>> XtreamEntryAsync<T>(string name, Mode mode, string action, TimeSpan timeout, ListParser<T> parse,
                                                CancellationToken cancel, params (string, string)[] parameters)
        {
            if (Source.Account == null) throw new FluxException(FluxError.BadAddress);
            var file = cache.PathOf(name);
            var written = cache.WrittenAt(name);
            bool pending = RefreshPending(name);
            var staleAt = written.HasValue ? written.Value + CatalogMaxAge : DateTime.MinValue;
            bool stale = written.HasValue && DateTime.UtcNow > staleAt;
            Task<ParsedList<T>> Read(CancellationToken c) => Task.Run(() => ParseFile(file, parse));
            if (mode == Mode.Background)
            {
                if (written.HasValue && !stale && !pending) return new Part<T> { StaleAt = staleAt };
                var d = await SharedAsync("d:" + name, c => DownloadListAsync(name, action, timeout, parse, parameters, false, c), CancellationToken.None)
                    .ConfigureAwait(false);
                return new Part<T> { List = d.Replaced ? d.Value : null, Replaced = d.Replaced, StaleAt = d.StaleAt };
            }
            if (mode == Mode.Normal && written.HasValue && !pending)
            {
                var cached = await SharedAsync("r:" + name, c => Read(c), cancel).ConfigureAwait(false);
                if (cached != null && cached.Scan.Complete) return new Part<T> { List = cached.List, Stale = stale, StaleAt = staleAt };
                // Copie illisible ou coupée (app tuée pendant une écriture) : retéléchargée
            }
            var f = await SharedAsync("d:" + name, c => DownloadListAsync(name, action, timeout, parse, parameters, true, c), cancel).ConfigureAwait(false);
            if (f.Value != null) return new Part<T> { List = f.Value, Downloaded = f.Replaced, StaleAt = f.StaleAt };
            // Téléchargement lancé par une mise à jour en arrière-plan : rien de neuf, ou échec ; l'ancienne copie sert
            var old = await SharedAsync("r:" + name, c => Read(c), cancel).ConfigureAwait(false);
            if (old != null) return new Part<T> { List = old.List, StaleAt = f.StaleAt };
            throw f.Error ?? new FluxException(FluxError.UnexpectedResponse);
        }

        /// <summary>
        /// Liste Xtream (catégories, chaînes, films, séries) téléchargée sur le disque, lue élément par élément, et
        /// gardée seulement si elle est complète et non vide. Une page d'erreur (HTML avec le code 200), un JSON coupé
        /// ou une liste vide ne remplacent plus la liste qui marche (avant : 0 chaîne pendant 12 h, même aux
        /// lancements suivants) ; l'ancienne sert, et un nouvel essai a lieu une demi-heure plus tard. Hors ligne,
        /// l'ancienne aussi. Annulé : rien n'est changé dans le cache.
        /// </summary>
        async Task<Fetched<List<T>>> DownloadListAsync<T>(string name, string action, TimeSpan timeout, ListParser<T> parse,
                                                          (string, string)[] parameters, bool needValue, CancellationToken cancel)
        {
            var account = Source.Account;
            if (account == null) throw new FluxException(FluxError.BadAddress);
            var file = cache.PathOf(name);
            using (await FileGate.EnterAsync(file, cancel).ConfigureAwait(false))
            {
                var fresh = cache.PathOf(name + ".new");
                bool hadOld = cache.Exists(name), cancelled = false, same = false;
                FluxException error;
                try
                {
                    await HttpLoader.DownloadAsync(account.ApiUrl(action, parameters), fresh, timeout, cancel).ConfigureAwait(false);
                    if (!needValue && hadOld && await Task.Run(() => DiskCache.SameContent(fresh, file)).ConfigureAwait(false))
                        return Unchanged<List<T>>(name, cancel);
                    var read = await Task.Run(() => ParseFile(fresh, parse)).ConfigureAwait(false);
                    cancel.ThrowIfCancellationRequested();
                    if (read != null && read.Scan.Complete && (read.List.Count > 0 || !hadOld))
                    {
                        cache.Replace(name, fresh);
                        return new Fetched<List<T>> { Value = read.List, Replaced = true, StaleAt = DateTime.UtcNow + CatalogMaxAge };
                    }
                    if (!hadOld)
                    {
                        // Pas d'ancienne liste : une page d'erreur est signalée, une liste coupée est rendue telle
                        // quelle (sans être gardée : elle sera redemandée)
                        if (read == null || (!read.Scan.IsJson && !read.Scan.Blank)) throw new FluxException(FluxError.UnexpectedResponse);
                        return new Fetched<List<T>> { Value = read.List, StaleAt = DateTime.UtcNow + RetryDelay };
                    }
                    same = await Task.Run(() => DiskCache.SameContent(fresh, file)).ConfigureAwait(false);
                    error = new FluxException(FluxError.UnexpectedResponse);
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    throw;
                }
                catch (FluxException e)
                {
                    if (!hadOld) throw;
                    error = e;
                }
                finally
                {
                    cache.Delete(name + ".new");
                    if (!cancelled) MarkAttempted(name);
                }
                return await KeepOldAsync(name, error, needValue, () => ParseFile(file, parse)?.List, same).ConfigureAwait(false);
            }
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

        // ───────────────────────────── Fiches ─────────────────────────────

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

        /// <summary>
        /// Programmes d'une chaîne (en cours et à venir). Rechargés au plus toutes les 20 min ; 2 min après un échec
        /// (<see cref="ProgrammesFailed"/>), la dernière réponse servant en attendant.
        /// </summary>
        public async Task<List<Programme>> ProgrammesAsync(LiveChannel channel)
        {
            var now = DateTimeOffset.UtcNow;
            if (Source.Kind == SourceKind.Demo) return Demo.Programmes(channel.Id, now);
            if (channel.StreamId != null && Source.Kind == SourceKind.Xtream)
            {
                var sid = channel.StreamId;
                epg.TryGetValue(sid, out var e);
                var known = e.List ?? new List<Programme>();
                if (e.List != null && (e.Failed ? now - e.At < GuideRetry
                                       : now - e.At < EpgMaxAge && (known.Count == 0 || known[known.Count - 1].Stop > now)))
                    return known;
                if (epgInFlight.TryGetValue(sid, out var running)) return await running ?? known;
                int gen = Generation;
                var task = FetchShortEpgAsync(sid);
                epgInFlight[sid] = task;
                var list = await task;
                if (IsCurrent(gen))
                {
                    epgInFlight.Remove(sid);
                    epg[sid] = (now, list ?? known, list == null);
                }
                return list ?? known;
            }
            // Playlist : guide XMLTV
            await LoadXmltvIfNeededAsync();
            return InGuide(channel) ?? new List<Programme>();
        }

        /// <summary>Programmes en cours et à venir d'une chaîne Xtream ; null si le serveur ne répond pas (ou par une page d'erreur).</summary>
        async Task<List<Programme>> FetchShortEpgAsync(string sid)
        {
            try
            {
                var list = XtreamParse.EpgListings(await RawAsync("get_short_epg", TimeSpan.FromSeconds(15), ("stream_id", sid), ("limit", "10")),
                    out bool readable, out _);
                return readable ? list : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Jusqu'à quand des programmes reçus à l'instant suffisent : 20 min, ou la fin du dernier s'il finit avant ; 2 min
        /// au moins, et 2 min après un échec (<see cref="ProgrammesFailed"/>).
        /// </summary>
        public static DateTimeOffset ProgrammesUntil(List<Programme> list, bool failed, DateTimeOffset now)
        {
            var soon = now + GuideRetry;
            if (failed) return soon;
            var until = now + EpgMaxAge;
            if (list != null && list.Count > 0 && list[list.Count - 1].Stop < until) until = list[list.Count - 1].Stop;
            return until > soon ? until : soon;
        }

        /// <summary>Le serveur n'a pas répondu à la dernière demande de <see cref="ProgrammesAsync"/> : à refaire bientôt.</summary>
        public bool ProgrammesFailed(LiveChannel channel) =>
            Source.Kind == SourceKind.Xtream
                ? channel?.StreamId != null && epg.TryGetValue(channel.StreamId, out var e) && e.Failed
                : GuideGapOf(channel) == GuideGap.Unavailable;

        /// <summary>
        /// Programmes d'une chaîne de playlist dans le guide XMLTV en mémoire : par son identifiant (« tvg-id »), sinon par
        /// son nom. Null si le guide ne la connaît pas.
        /// </summary>
        List<Programme> InGuide(LiveChannel channel)
        {
            var guide = xmltv;
            if (guide == null || guide.Count == 0) return null;
            if (channel.TvgId != null && guide.TryGetValue(XmlTv.Key(channel.TvgId), out var list)) return list;
            return guide.TryGetValue(XmlTv.NameKey(channel.RawName), out list) ? list : null;
        }

        /// <summary>
        /// Pourquoi <see cref="GuideAsync"/> n'a rien rendu pour cette chaîne (à demander juste après elle) : le guide n'en
        /// dit rien, le serveur n'a pas répondu, ou la playlist n'a pas de guide.
        /// </summary>
        public GuideGap GuideGapOf(LiveChannel channel)
        {
            if (Source.Kind == SourceKind.Playlist)
                return NoGuide ? GuideGap.NoGuide : xmltvFailed && (xmltv == null || xmltv.Count == 0) ? GuideGap.Unavailable : GuideGap.NotListed;
            if (Source.Kind != SourceKind.Xtream || channel?.StreamId == null) return GuideGap.NotListed;
            lock (guideGate) return guides.TryGetValue(channel.StreamId, out var e) && e.Failed ? GuideGap.Unavailable : GuideGap.NotListed;
        }

        /// <summary>
        /// Guide TV en grille : programmes de la chaîne qui chevauchent [<paramref name="from"/>, <paramref name="to"/>],
        /// triés, sans doublon ni chevauchement (voir <see cref="Programme.Window"/>). Liste neuve à chaque appel.
        /// <list type="bullet">
        /// <item>Compte Xtream : get_simple_data_table (programmes passés compris, avec « has_archive »), gardé 20 min
        /// par chaîne — de 24 h avant à 18 h après le moment de la réponse, résumés raccourcis, 200 chaînes au plus —,
        /// une seule requête à la fois par chaîne et 4 au plus en tout ; get_short_epg si le serveur ne connaît pas
        /// get_simple_data_table. Échec : la dernière réponse si elle existe, nouvel essai 2 min plus tard.</item>
        /// <item>Playlist : le guide XMLTV en mémoire, de 2 h avant maintenant à 12 h après au moins (voir
        /// <see cref="XmlTv.Window"/>), chargé au premier besoin comme pour <see cref="ProgrammesAsync"/>.</item>
        /// <item>Démo : les programmes fictifs de la démo, répétés sur toute la fenêtre (8 jours autour de maintenant au plus).</item>
        /// </list>
        /// Jamais d'erreur (liste vide : <see cref="GuideGapOf"/> dit pourquoi) sauf l'annulation par <paramref name="cancel"/> : OperationCanceledException,
        /// et la requête continue si un autre appel l'attend encore. À appeler depuis le fil de l'interface, comme
        /// <see cref="ProgrammesAsync"/> (le guide XMLTV y est lu et remplacé).
        /// </summary>
        public async Task<List<Programme>> GuideAsync(LiveChannel channel, DateTimeOffset from, DateTimeOffset to, CancellationToken cancel = default)
        {
            cancel.ThrowIfCancellationRequested();
            if (channel == null || to <= from) return new List<Programme>();
            var now = DateTimeOffset.UtcNow;
            switch (Source.Kind)
            {
                case SourceKind.Demo:
                    return DemoGuide(channel.Id, now, from, to);
                case SourceKind.Xtream:
                    if (channel.StreamId == null) return new List<Programme>();
                    return Programme.Window(await XtreamGuideAsync(channel.StreamId, now, cancel), from, to);
                default:
                    try { await Cancellable(LoadXmltvIfNeededAsync(), cancel); }
                    catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
                    catch (Exception) { return new List<Programme>(); }
                    return Programme.Window(InGuide(channel), from, to);
            }
        }

        /// <summary>Guide d'une chaîne Xtream : la copie en mémoire si elle a moins de 20 min, sinon la réponse du serveur.</summary>
        async Task<List<Programme>> XtreamGuideAsync(string sid, DateTimeOffset now, CancellationToken cancel)
        {
            GuideEntry known;
            lock (guideGate)
            {
                if (guides.TryGetValue(sid, out known))
                {
                    known.Used = ++guideClock;
                    if (now < known.Until) return known.List;
                }
            }
            int gen = Generation;
            try
            {
                return await SharedAsync("guide:" + sid, token => FetchGuideAsync(sid, gen, token), cancel).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
            // Requête arrêtée par une déconnexion, erreur imprévue : rien de neuf
            catch (Exception) { return known?.List ?? new List<Programme>(); }
        }

        async Task<List<Programme>> FetchGuideAsync(string sid, int gen, CancellationToken cancel)
        {
            var answer = await AskGuideAsync(sid, cancel).ConfigureAwait(false);
            var at = DateTimeOffset.UtcNow;
            return Keep(guides, sid, KeptGuide(answer, at), at, IsCurrent(gen), GuideChannelsMax);
        }

        /// <summary>
        /// Programmes d'une chaîne Xtream, passés compris, sur tous les jours que le serveur donne ; null s'il ne répond pas (ou
        /// par une page d'erreur).
        /// </summary>
        async Task<List<Programme>> AskGuideAsync(string sid, CancellationToken cancel)
        {
            await guideRequests.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                var answer = XtreamParse.EpgListings(
                    await RawAsync("get_simple_data_table", TimeSpan.FromSeconds(30), cancel, ("stream_id", sid)).ConfigureAwait(false),
                    out bool readable, out bool listed);
                // Action inconnue du serveur (il renvoie alors l'état du compte) : le programme court, c'est mieux que rien
                if (readable && !listed)
                    answer = XtreamParse.EpgListings(
                        await RawAsync("get_short_epg", TimeSpan.FromSeconds(15), cancel, ("stream_id", sid), ("limit", "40")).ConfigureAwait(false),
                        out readable, out _);
                return readable ? answer : null;
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
            // Serveur injoignable, page d'erreur : nouvel essai dans 2 min, la dernière réponse sert en attendant
            catch (Exception) { return null; }
            finally { guideRequests.Release(); }
        }

        /// <summary>
        /// Range un guide reçu (<paramref name="list"/> ; null : pas de réponse, l'ancien reste) et rend celui qui sert. Les
        /// chaînes les moins récemment demandées partent au-delà de <paramref name="max"/>.
        /// </summary>
        /// <param name="current">Faux : listes oubliées entre-temps (« Actualiser »), rien n'est rangé.</param>
        List<Programme> Keep(Dictionary<string, GuideEntry> store, string key, List<Programme> list, DateTimeOffset at, bool current, int max)
        {
            lock (guideGate)
            {
                store.TryGetValue(key, out var old);
                var result = list ?? old?.List ?? new List<Programme>();
                if (!current) return result;
                store[key] = new GuideEntry
                {
                    List = result, Until = at + (list != null ? EpgMaxAge : GuideRetry), Failed = list == null, Used = ++guideClock,
                };
                while (store.Count > max)
                {
                    string oldest = null;
                    long used = long.MaxValue;
                    foreach (var kv in store)
                        if (kv.Value.Used < used) { used = kv.Value.Used; oldest = kv.Key; }
                    store.Remove(oldest);
                }
                return result;
            }
        }

        /// <summary>Partie gardée en mémoire du guide d'une chaîne Xtream : de 24 h avant à 18 h après, résumés raccourcis.</summary>
        static List<Programme> KeptGuide(List<Programme> list, DateTimeOffset now) =>
            list == null ? null : Clipped(Programme.Window(list, now - GuidePast, XmlTv.Window(now).To), XmlTv.DescriptionMax);

        static List<Programme> Clipped(List<Programme> list, int max)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p.Desc != null && p.Desc.Length > max) list[i] = new Programme(p.Start, p.Stop, p.Title, XmlTv.Clip(p.Desc, max), p.Archive);
            }
            return list;
        }

        // ───────────────────────────── Programme d'une chaîne, jour par jour ─────────────────────────────

        /// <summary>
        /// Période du programme d'une chaîne : les jours que le fournisseur garde en replay (7 au plus), la journée en cours,
        /// puis les 7 jours suivants (jours de l'appareil).
        /// </summary>
        public static (DateTimeOffset From, DateTimeOffset To) DaysWindow(LiveChannel channel, DateTimeOffset now)
        {
            var today = now.ToLocalTime().Date;
            // Avant 6 h, la soirée d'hier fait encore partie du « programme du jour »
            var from = now.AddHours(-6);
            var midnight = Midnight(today);
            if (midnight < from) from = midnight;
            int past = channel?.ReplayDays ?? 0;
            if (past > 0) from = now.AddDays(-past);
            return (from, Midnight(today.AddDays(DaysAhead + 1)));
        }

        /// <summary>Minuit d'un jour, heure de l'appareil (changement d'heure compris).</summary>
        public static DateTimeOffset Midnight(DateTime day) => new DateTimeOffset(DateTime.SpecifyKind(day.Date, DateTimeKind.Local));

        /// <summary>
        /// Programmes de la chaîne déjà en mémoire, sur la période de <see cref="DaysWindow"/> : rien n'est demandé. La journée
        /// en cours s'affiche ainsi tout de suite, pendant que <see cref="DaysAsync"/> cherche les autres. Liste vide si rien n'est connu.
        /// </summary>
        public List<Programme> KnownDays(LiveChannel channel)
        {
            var now = DateTimeOffset.UtcNow;
            if (channel == null) return new List<Programme>();
            var (from, to) = DaysWindow(channel, now);
            List<Programme> known = null;
            switch (Source.Kind)
            {
                case SourceKind.Demo: return DemoGuide(channel.Id, now, from, to);
                case SourceKind.Xtream:
                    if (channel.StreamId == null) return new List<Programme>();
                    lock (guideGate)
                    {
                        if (days.TryGetValue(channel.Id, out var e)) known = e.List;
                        if ((known == null || known.Count == 0) && guides.TryGetValue(channel.StreamId, out e)) known = e.List;
                    }
                    if (known == null || known.Count == 0) known = epg.TryGetValue(channel.StreamId, out var s) ? s.List : null;
                    break;
                default:
                    lock (guideGate) known = days.TryGetValue(channel.Id, out var d) ? d.List : null;
                    if (known == null || known.Count == 0) known = InGuide(channel);
                    break;
            }
            return InDays(channel, known, from, to);
        }

        /// <summary>
        /// Programme d'une chaîne sur plusieurs jours (<see cref="DaysWindow"/>), trié, sans doublon ni chevauchement, résumés
        /// entiers. Compte Xtream : la réponse complète du serveur, gardée 20 min. Playlist : le guide XMLTV du cache, relu pour
        /// cette seule chaîne (celui gardé en mémoire pour toutes les chaînes s'arrête à la journée). Gardé pour les
        /// dernières chaînes ouvertes seulement. Mêmes règles que <see cref="GuideAsync"/> : jamais d'erreur (liste vide :
        /// <see cref="GuideGapOf"/>) sauf l'annulation, à appeler depuis le fil de l'interface.
        /// </summary>
        public async Task<List<Programme>> DaysAsync(LiveChannel channel, CancellationToken cancel = default)
        {
            cancel.ThrowIfCancellationRequested();
            if (channel == null) return new List<Programme>();
            var now = DateTimeOffset.UtcNow;
            var (from, to) = DaysWindow(channel, now);
            switch (Source.Kind)
            {
                case SourceKind.Demo:
                    return DemoGuide(channel.Id, now, from, to);
                case SourceKind.Xtream:
                    if (channel.StreamId == null) return new List<Programme>();
                    break;
                default:
                    try { await Cancellable(LoadXmltvIfNeededAsync(), cancel); }
                    catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
                    catch (Exception) { return new List<Programme>(); }
                    break;
            }
            List<Programme> known;
            lock (guideGate)
            {
                if (days.TryGetValue(channel.Id, out var e))
                {
                    e.Used = ++guideClock;
                    if (now < e.Until) return InDays(channel, e.List, from, to);
                }
                known = e?.List;
            }
            int gen = Generation;
            try
            {
                known = await SharedAsync("days:" + channel.Id,
                    token => Source.Kind == SourceKind.Xtream ? FetchDaysAsync(channel, gen, token) : Task.FromResult(ReadDays(channel, gen, token)), cancel);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
            // Lecture arrêtée par une déconnexion, erreur imprévue : rien de neuf
            catch (Exception) { }
            var list = InDays(channel, known, from, to);
            // Rien de mieux que ce que le guide en mémoire sait déjà
            return list.Count > 0 ? list : KnownDays(channel);
        }

        async Task<List<Programme>> FetchDaysAsync(LiveChannel channel, int gen, CancellationToken cancel)
        {
            var answer = await AskGuideAsync(channel.StreamId, cancel).ConfigureAwait(false);
            var at = DateTimeOffset.UtcNow;
            bool current = IsCurrent(gen);
            // La même réponse sert au guide en grille
            Keep(guides, channel.StreamId, KeptGuide(answer, at), at, current, GuideChannelsMax);
            var (from, to) = DaysWindow(channel, at);
            return Keep(days, channel.Id, answer == null ? null : Clipped(Programme.Window(answer, from, to), XmlTv.FullDescriptionMax), at, current, DaysChannelsMax);
        }

        /// <summary>
        /// Programme d'une chaîne de playlist dans les guides du cache : celui du premier guide où elle a encore quelque chose à
        /// venir, sinon du premier qui la connaît.
        /// </summary>
        List<Programme> ReadDays(LiveChannel channel, int gen, CancellationToken cancel)
        {
            var at = DateTimeOffset.UtcNow;
            var (from, to) = DaysWindow(channel, at);
            List<Programme> found = null;
            for (int i = 0; i < GuideFilesMax; i++)
            {
                if (!cache.Exists(GuideFileName(i))) continue;
                var read = Programme.Window(XmlTv.ChannelInFile(cache.PathOf(GuideFileName(i)), channel.TvgId, channel.RawName, from, to, cancel), from, to);
                if (read.Count == 0) continue;
                if (found == null) found = read;
                if (read[read.Count - 1].Stop <= at) continue;
                found = read;
                break;
            }
            return Keep(days, channel.Id, found ?? new List<Programme>(), at, IsCurrent(gen), DaysChannelsMax);
        }

        /// <summary>Programmes de la période, sans celui commencé avant les jours gardés en replay : il ne peut plus se revoir.</summary>
        static List<Programme> InDays(LiveChannel channel, List<Programme> list, DateTimeOffset from, DateTimeOffset to)
        {
            var shown = Programme.Window(list, from, to);
            if (channel.HasReplay && shown.Count > 0 && shown[0].Start < from) shown.RemoveAt(0);
            return shown;
        }

        /// <summary>
        /// Démo : les programmes de <see cref="Demo.Programmes"/> (les mêmes que dans le lecteur), répétés avant et
        /// après pour couvrir toute la fenêtre, bornée à 8 jours autour de maintenant.
        /// </summary>
        static List<Programme> DemoGuide(string channelId, DateTimeOffset now, DateTimeOffset from, DateTimeOffset to)
        {
            var limit = TimeSpan.FromDays(8);
            if (from < now - limit) from = now - limit;
            if (to > now + limit) to = now + limit;
            var basis = (Demo.Programmes(channelId, now) ?? new List<Programme>())
                .Where(p => p != null && p.Stop > p.Start).OrderBy(p => p.Start).ToList();
            if (basis.Count == 0 || to <= from) return new List<Programme>();
            var first = basis[0].Start;
            long period = (basis.Max(p => p.Stop) - first).Ticks;
            long k0 = (long)Math.Floor((from - first).Ticks / (double)period) - 1;
            long k1 = (long)Math.Ceiling((to - first).Ticks / (double)period);
            var all = new List<Programme>();
            for (long k = k0; k <= k1 && all.Count < 5000; k++)
            {
                var shift = TimeSpan.FromTicks(period * k);
                foreach (var p in basis)
                    all.Add(k == 0 ? p : new Programme(p.Start + shift, p.Stop + shift, p.Title, p.Desc, p.Archive));
            }
            return Programme.Window(all, from, to);
        }

        /// <summary>Attend une tâche partagée sans l'arrêter : l'appel annulé lève OperationCanceledException, elle continue.</summary>
        static async Task Cancellable(Task task, CancellationToken cancel)
        {
            if (!cancel.CanBeCanceled || task.IsCompleted)
            {
                await task;
                return;
            }
            var stop = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (cancel.Register(() => stop.TrySetResult(true)))
            {
                if (await Task.WhenAny(task, stop.Task) != task)
                {
                    _ = task.ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                    throw new OperationCanceledException(cancel);
                }
            }
            await task;
        }

        // ───────────────────────────── Replay ─────────────────────────────

        /// <summary>
        /// Programme rejouable (<see cref="Catchup.CanReplay"/>) : chaîne avec replay d'un compte Xtream, ou d'une playlist qui
        /// annonce comment le lire. Rien n'est demandé au serveur.
        /// </summary>
        public bool CanReplay(LiveChannel channel, Programme p) => CanReplay(channel, p, DateTimeOffset.UtcNow);

        internal bool CanReplay(LiveChannel channel, Programme p, DateTimeOffset now) => HasReplay(channel) && Catchup.CanReplay(channel, p, now);

        /// <summary>Cette source sait lire le replay de la chaîne.</summary>
        public bool HasReplay(LiveChannel channel)
        {
            if (channel == null || !channel.HasReplay) return false;
            return Source.Kind == SourceKind.Xtream ? Source.Account != null && channel.StreamId != null
                                                    : Source.Kind == SourceKind.Playlist && channel.ReplayTemplate != null && !string.IsNullOrEmpty(channel.Url);
        }

        /// <summary>
        /// Lecture en replay d'un programme (<see cref="CanReplay"/> à vérifier d'abord). Compte Xtream : adresse timeshift du
        /// serveur, début à la minute dans SON fuseau (<see cref="ServerOffsetAt"/>, heure d'été comprise), durée en minutes
        /// depuis cette minute (<see cref="Catchup.Minutes"/>). Playlist : adresse fabriquée d'après ce qu'elle annonce
        /// (<see cref="Catchup.Url"/>). Élément non live (IsLive faux : barre de progression, avance),
        /// <see cref="PlayItem.IsReplay"/> vrai ; titre : le programme ; sous-titre « Chaîne · 20:00–21:00 » ; image : le
        /// logo. Sa référence est de genre Live avec l'identifiant « replay:&lt;chaîne&gt;:&lt;début Unix UTC&gt; »
        /// (<see cref="Ids.Replay"/>) : jamais dans l'historique des chaînes, les favoris ni les reprises
        /// (<see cref="LibraryData"/> la refuse, et une référence Live n'a pas de position). Null si la source, la chaîne ou
        /// le programme ne conviennent pas.
        /// </summary>
        public PlayItem ReplayItem(LiveChannel channel, Programme p) => ReplayItem(channel, p, DateTimeOffset.UtcNow);

        internal PlayItem ReplayItem(LiveChannel channel, Programme p, DateTimeOffset now)
        {
            if (p == null || p.Stop <= p.Start || channel == null) return null;
            string url = null;
            if (Source.Kind == SourceKind.Xtream)
            {
                if (Source.Account != null && channel.StreamId != null)
                    url = Source.Account.TimeshiftUrl(channel.StreamId, p.Start, Catchup.Minutes(p.Start, p.Stop), ServerOffsetAt(p.Start));
            }
            else if (Source.Kind == SourceKind.Playlist) url = Catchup.Url(channel.Url, channel.ReplayTemplate, p.Start, p.Stop, now);
            if (url == null) return null;
            return new PlayItem
            {
                Ref = new ContentRef
                {
                    Id = Ids.Replay(channel.StreamId ?? channel.Id, p.Start), Kind = ContentKind.Live, Name = p.Title, Image = channel.Logo,
                    Group = channel.Name, TvgId = channel.TvgId, Num = channel.Num, Adult = channel.IsAdult, CategoryId = channel.CategoryId,
                },
                Url = url,
                Title = p.Title,
                Subtitle = channel.Name + " · " + Format.Hour(p.Start) + "–" + Format.Hour(p.Stop),
                Artwork = channel.Logo,
                IsLive = false,
                IsReplay = true,
                UserAgent = channel.UserAgent,
                ChannelId = channel.Id,
                Programme = p,
            };
        }

        /// <summary>
        /// Décalage horaire du serveur Xtream à ce moment, heure d'été comprise (voir <see cref="ServerTime.Offset"/>),
        /// d'après le compte vérifié, sinon d'après la dernière vérification gardée dans le cache (dépôt refait après
        /// un changement de langue, démarrage hors ligne). Inconnu : UTC.
        /// </summary>
        public TimeSpan ServerOffsetAt(DateTimeOffset at)
        {
            var info = Account;
            if (info == null || (info.ServerTimeZone == null && info.ServerOffset == null)) info = SavedClock() ?? info;
            return info?.OffsetAt(at) ?? TimeSpan.Zero;
        }

        /// <summary>Fuseau du serveur gardé dans le cache (s'il a changé seulement) pour les dépôts refaits sans vérification.</summary>
        void RememberServerClock(AccountInfo info)
        {
            if (info.ServerTimeZone == null && info.ServerOffset == null) return;
            var saved = SavedClock();
            if (saved != null && saved.ServerTimeZone == info.ServerTimeZone && saved.ServerOffset == info.ServerOffset) return;
            var json = "{\"timezone\":" + Json.Quote(info.ServerTimeZone)
                       + ",\"offset\":" + (info.ServerOffset is TimeSpan o ? ((long)o.TotalMinutes).ToString(CultureInfo.InvariantCulture) : "null")
                       + ",\"at\":" + (info.ServerNow is DateTimeOffset n ? n.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) : "null") + "}";
            cache.Write(ServerClockName, Encoding.UTF8.GetBytes(json));
            var copy = new AccountInfo { ServerTimeZone = info.ServerTimeZone, ServerOffset = info.ServerOffset, ServerNow = info.ServerNow };
            lock (gate)
            {
                savedClock = copy;
                savedClockRead = true;
            }
        }

        AccountInfo SavedClock()
        {
            lock (gate)
                if (savedClockRead) return savedClock;
            AccountInfo info = null;
            var bytes = cache.ReadAny(ServerClockName);
            var o = bytes == null ? null : Json.ParseObject(HttpLoader.Decode(bytes));
            if (o != null)
            {
                var minutes = o.Long("offset");
                info = new AccountInfo
                {
                    ServerTimeZone = o.Str("timezone"),
                    ServerOffset = minutes != null && Math.Abs(minutes.Value) <= 14 * 60 ? TimeSpan.FromMinutes(minutes.Value) : (TimeSpan?)null,
                    ServerNow = o.UnixDate("at"),
                };
            }
            lock (gate)
            {
                if (!savedClockRead)
                {
                    savedClock = info;
                    savedClockRead = true;
                }
                return savedClock;
            }
        }

        /// <summary>
        /// Guide XMLTV en mémoire, chargé au premier besoin. Il a une durée de vie (6 h, une demi-heure après un
        /// échec) : passé ce délai, ou si la playlist a changé, il est rechargé en arrière-plan et l'actuel sert en
        /// attendant. Avant, un premier échec figeait un guide vide, et « Actualiser » le faisait disparaître
        /// jusqu'au redémarrage.
        /// </summary>
        async Task LoadXmltvIfNeededAsync()
        {
            var known = xmltv;
            if (known != null)
            {
                if (DateTimeOffset.UtcNow < xmltvNext && !guideOutdated) return;
                guideOutdated = false;
                if (known.Count > 0)
                {
                    // Le guide en mémoire sert pendant sa mise à jour
                    _ = StartXmltv().ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                    return;
                }
                // Rien à montrer (échec, guide vide) : le nouvel essai est attendu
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
            M3UCatalog p = null;
            try { p = (M3UCatalog)(await PlaylistAsync(false, CancellationToken.None)).Value; }
            // Sans playlist, pas de guide (l'erreur est affichée avec les chaînes) : nouvel essai bientôt
            catch (Exception) { }
            bool failed = p == null, soon = failed;
            var urls = M3U.GuideUrls(p?.EpgUrl);
            // Adresse d'une autre sorte (« ftp:// ») : essayée telle quelle, pour que l'erreur soit dite
            if (urls.Count == 0 && !string.IsNullOrEmpty(p?.EpgUrl)) urls.Add(p.EpgUrl);
            if (urls.Count > GuideFilesMax) urls.RemoveRange(GuideFilesMax, urls.Count - GuideFilesMax);
            if (urls.Count > 0)
            {
                // Chaînes cherchées par leur identifiant, et par leur nom pour celles qui n'en ont pas (ou pas le même)
                HashSet<string> wanted = null, names = null;
                await Task.Run(() =>
                {
                    wanted = new HashSet<string>(p.Live.Where(c => c.TvgId != null).Select(c => c.TvgId), StringComparer.Ordinal);
                    names = new HashSet<string>(p.Live.Select(c => XmlTv.NameKey(c.RawName)).Where(n => n.Length > 0), StringComparer.Ordinal);
                });
                var files = new List<GuideFile>();
                for (int i = 0; i < urls.Count; i++) files.Add(await FetchGuideFileAsync(GuideFileName(i), urls[i], wanted, names, now));
                failed = files.All(f => f.Failed);
                soon = files.All(f => f.Offline);
                // Échec : le guide déjà en mémoire, encore récent, sert en attendant (pas relu pour rien)
                if (failed && xmltv != null && IsCurrent(gen) && now - xmltvParsedAt < GuideMaxAge)
                    guide = xmltv;
                else
                    foreach (var f in files)
                    {
                        var read = f.Read;
                        if (read == null && cache.Exists(f.Name))
                        {
                            var file = cache.PathOf(f.Name);
                            read = await Task.Run(() => XmlTv.ParseFile(file, wanted, now, names));
                        }
                        if (read == null) continue;
                        // Une chaîne garde le programme du premier guide qui la connaît
                        if (guide == null) guide = read;
                        else
                            foreach (var kv in read)
                                if (!guide.ContainsKey(kv.Key)) guide[kv.Key] = kv.Value;
                    }
                if (failed) error = files.Select(f => f.Error).FirstOrDefault(e => e != null);
                if (error == null && (guide == null || guide.Count == 0)) error = NoProgrammesMessage();
            }
            if (!IsCurrent(gen)) return;
            // Guides retirés de la playlist (ou de la source) : leurs copies aussi
            if (p != null)
                for (int i = urls.Count; i < GuideFilesMax; i++)
                {
                    cache.Delete(GuideFileName(i));
                    cache.Delete(GuideFileName(i) + ".src");
                }
            if (guide != null && !ReferenceEquals(guide, xmltv))
            {
                xmltv = guide;
                xmltvParsedAt = now;
                // Programmes sur plusieurs jours : à relire dans le nouveau guide
                lock (guideGate) days.Clear();
            }
            if (xmltv == null || (p != null && urls.Count == 0)) xmltv = new Dictionary<string, List<Programme>>(StringComparer.Ordinal);
            NoGuide = p != null && urls.Count == 0;
            LastGuideError = error;
            xmltvFailed = failed;
            // Pas de connexion : l'échec est immédiat, le nouvel essai peut l'être presque autant
            xmltvNext = now + (!failed ? GuideMaxAge : soon ? GuideRetry : RetryDelay);
        }

        /// <summary>Un des guides de la playlist, après son téléchargement s'il en fallait un.</summary>
        sealed class GuideFile
        {
            public string Name;
            /// <summary>Programmes de la réponse ; null : à lire dans la copie du cache (encore valable, ou ancienne après un échec).</summary>
            public Dictionary<string, List<Programme>> Read;
            public string Error;
            /// <summary>Pas de réponse utile ; <see cref="Offline"/> : pas de connexion du tout.</summary>
            public bool Failed, Offline;
        }

        static string GuideFileName(int index) => index == 0 ? "epg.xml" : "epg-" + (index + 1) + ".xml";

        /// <summary>
        /// Télécharge un guide si sa copie est absente ou trop vieille, ou si elle vient d'une autre adresse (guide ajouté
        /// ou corrigé avec « Changer de source » : la playlist, et donc le cache, sont les mêmes).
        /// </summary>
        async Task<GuideFile> FetchGuideFileAsync(string name, string url, ISet<string> wanted, ISet<string> names, DateTimeOffset now)
        {
            var result = new GuideFile { Name = name };
            var origin = Hash.Fnv1a64Hex(url);
            var known = cache.ReadAny(name + ".src");
            if (!NeedsDownload(name, GuideMaxAge, known == null || Encoding.ASCII.GetString(known) != origin)) return result;
            // Écrit directement sur le disque, puis vérifié : une page d'erreur reçue à la place du
            // guide ne remplace pas celui qui marche. Un seul téléchargement du guide à la fois.
            using (await FileGate.EnterAsync(cache.PathOf(name), CancellationToken.None))
            {
                var part = name.Replace(".xml", ".new");
                var fresh = cache.PathOf(part);
                try
                {
                    await HttpLoader.DownloadAsync(url, fresh, TimeSpan.FromSeconds(180));
                    var read = await Task.Run(() => XmlTv.ParseFile(fresh, wanted, now, names));
                    if (read.Count > 0 || !cache.Exists(name))
                    {
                        cache.Replace(name, fresh);
                        cache.Write(name + ".src", Encoding.ASCII.GetBytes(origin));
                        result.Read = read;
                    }
                    else
                    {
                        // Rien d'utile dans la réponse : l'ancien guide reste, nouvel essai dans une demi-heure
                        cache.Touch(name, RetrySoon(GuideMaxAge));
                        result.Error = NoProgrammesMessage();
                        result.Failed = true;
                    }
                }
                catch (FluxException e)
                {
                    result.Error = e.Kind == FluxError.BadAddress
                        ? Tr.T("L’adresse du guide TV n’est pas valide (exemple\u00A0: http://mon-fournisseur.com/guide.xml).",
                               "The TV guide address isn’t valid (example: http://my-provider.com/guide.xml).")
                        : Tr.T("Le guide TV n’a pas pu être téléchargé. ", "The TV guide couldn’t be downloaded. ") + FluxException.MessageOf(e);
                    result.Failed = true;
                    result.Offline = e.Kind == FluxError.Offline || e.Kind == FluxError.Network;
                }
                finally
                {
                    cache.Delete(part);
                    MarkAttempted(name);
                }
            }
            return result;
        }

        static string NoProgrammesMessage() =>
            Tr.T("Le guide TV ne contient aucun programme pour les chaînes de ta playlist (vérifie son adresse).",
                 "The TV guide has no programmes for your playlist’s channels (check its address).");

        // ───────────────────────────── Outils ─────────────────────────────

        Task<string> RawAsync(string action, TimeSpan timeout, params (string, string)[] parameters) =>
            RawAsync(action, timeout, CancellationToken.None, parameters);

        Task<string> RawAsync(string action, TimeSpan timeout, CancellationToken cancel, params (string, string)[] parameters)
        {
            var account = Source.Account;
            if (account == null) throw new FluxException(FluxError.BadAddress);
            return HttpLoader.TextAsync(account.ApiUrl(action, parameters), timeout, cancel);
        }

        /// <summary>Réponse brute (octets), telle qu'elle ira dans le cache.</summary>
        Task<byte[]> RawBytesAsync(string action, TimeSpan timeout, params (string, string)[] parameters)
        {
            var account = Source.Account;
            if (account == null) throw new FluxException(FluxError.BadAddress);
            return HttpLoader.BytesAsync(account.ApiUrl(action, parameters), timeout);
        }
    }
}
