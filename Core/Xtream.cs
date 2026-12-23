using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FluxTV.Core
{
    /// <summary>Compte Xtream Codes (serveur, nom d'utilisateur, mot de passe).</summary>
    public sealed class XtreamAccount : IEquatable<XtreamAccount>
    {
        public string Server { get; }
        public string Username { get; }
        public string Password { get; }

        public XtreamAccount(string server, string username, string password)
        {
            Server = NormalizeServer(server);
            Username = (username ?? "").Trim();
            // Espaces retirées aux extrémités, comme sur iPhone et Android : une espace tapée en trop au clavier
            // de la manette est bien plus fréquente qu'un mot de passe qui commence ou finit par une espace
            Password = (password ?? "").Trim();
        }

        public bool IsComplete => Server.Length > 0 && Username.Length > 0 && Password.Length > 0;

        public bool Equals(XtreamAccount o) => o != null && o.Server == Server && o.Username == Username && o.Password == Password;
        public override bool Equals(object obj) => Equals(obj as XtreamAccount);
        public override int GetHashCode() => (Server + "\u001F" + Username).GetHashCode();

        /// <summary>
        /// Adresse du serveur telle que tapée → « http(s)://hote:port ». Accepte « hote:port », une adresse
        /// avec « / » final, ou une adresse complète collée (…/player_api.php, …/get.php?…).
        /// </summary>
        public static string NormalizeServer(string raw)
        {
            var s = (raw ?? "").Trim();
            if (s.Length == 0) return "";
            if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                s = "http://" + s;
            if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || string.IsNullOrEmpty(u.Host)) return s.TrimEnd('/');
            var path = u.AbsolutePath;
            // Pages connues retirées (le serveur peut être installé dans un sous-dossier)
            foreach (var page in new[] { "/player_api.php", "/get.php", "/xmltv.php", "/panel_api.php" })
                if (path.EndsWith(page, StringComparison.OrdinalIgnoreCase)) path = path.Substring(0, path.Length - page.Length);
            path = path.TrimEnd('/');
            // Port gardé s'il était écrit (même « :80 ») : Uri.Authority omet les ports par défaut
            var hostPort = s.Substring(s.IndexOf("://", StringComparison.Ordinal) + 3).Split('/', '?', '#')[0];
            var hasPort = hostPort.LastIndexOf(':') > hostPort.LastIndexOf(']');
            return u.Scheme + "://" + u.Host + (hasPort ? ":" + u.Port.ToString(CultureInfo.InvariantCulture) : "") + path;
        }

        /// <summary>
        /// Lien de playlist Xtream collé à la place d'un compte
        /// (http://hote:port/get.php?username=…&amp;password=…&amp;type=m3u_plus) → compte Xtream.
        /// </summary>
        public static XtreamAccount FromPlaylistUrl(string raw)
        {
            var s = (raw ?? "").Trim();
            if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || string.IsNullOrEmpty(u.Query)) return null;
            var q = QueryItems(u.Query);
            q.TryGetValue("username", out var user);
            q.TryGetValue("password", out var pass);
            if (string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass)) return null;
            var path = u.AbsolutePath.ToLowerInvariant();
            if (!path.EndsWith("get.php", StringComparison.Ordinal) && !path.EndsWith("player_api.php", StringComparison.Ordinal)
                && !path.EndsWith("xmltv.php", StringComparison.Ordinal))
                return null;
            return new XtreamAccount(s, user, pass);
        }

        /// <summary>Identifiant et mot de passe portés par une adresse (« …?username=…&amp;password=… ») ; vides s'il n'y en a pas.</summary>
        internal static (string User, string Password) CredentialsOf(string url)
        {
            if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out var u) || string.IsNullOrEmpty(u.Query)) return ("", "");
            var q = QueryItems(u.Query);
            q.TryGetValue("username", out var user);
            q.TryGetValue("password", out var password);
            return ((user ?? "").Trim(), (password ?? "").Trim());
        }

        static Dictionary<string, string> QueryItems(string query)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in query.TrimStart('?').Split('&'))
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                var k = Uri.UnescapeDataString(eq >= 0 ? part.Substring(0, eq) : part);
                var v = eq >= 0 ? Uri.UnescapeDataString(part.Substring(eq + 1)) : "";
                if (!d.ContainsKey(k)) d[k] = v;
            }
            return d;
        }

        // ───────────────────────────── Adresses ─────────────────────────────

        static string Enc(string s) => Uri.EscapeDataString(s ?? "");

        /// <summary>player_api.php?username=…&amp;password=…&amp;action=…</summary>
        public string ApiUrl(string action, params (string Key, string Value)[] parameters)
        {
            var sb = new StringBuilder(Server).Append("/player_api.php?username=").Append(Enc(Username)).Append("&password=").Append(Enc(Password));
            if (!string.IsNullOrEmpty(action)) sb.Append("&action=").Append(Enc(action));
            foreach (var (k, v) in parameters) sb.Append('&').Append(Enc(k)).Append('=').Append(Enc(v));
            return sb.ToString();
        }

        public string LiveUrl(string streamId, string ext = "ts") =>
            $"{Server}/live/{Enc(Username)}/{Enc(Password)}/{streamId}.{(string.IsNullOrEmpty(ext) ? "ts" : ext)}";

        public string MovieUrl(string streamId, string ext) =>
            $"{Server}/movie/{Enc(Username)}/{Enc(Password)}/{streamId}.{(string.IsNullOrEmpty(ext) ? "mp4" : ext)}";

        public string EpisodeUrl(string episodeId, string ext) =>
            $"{Server}/series/{Enc(Username)}/{Enc(Password)}/{episodeId}.{(string.IsNullOrEmpty(ext) ? "mkv" : ext)}";

        /// <summary>
        /// Replay d'un programme passé (ou commencé). L'heure de début s'exprime dans le fuseau DU SERVEUR, à la
        /// minute : <paramref name="serverOffset"/> est son décalage à ce moment-là (voir <see cref="AccountInfo.OffsetAt"/>).
        /// </summary>
        public string TimeshiftUrl(string streamId, DateTimeOffset start, int minutes, TimeSpan serverOffset) =>
            $"{Server}/timeshift/{Enc(Username)}/{Enc(Password)}/{Math.Max(1, minutes)}/" +
            $"{start.ToOffset(serverOffset).ToString("yyyy-MM-dd:HH-mm", CultureInfo.InvariantCulture)}/{streamId}.ts";

        /// <summary>Lien EPG complet (XMLTV) du serveur.</summary>
        public string XmltvUrl => $"{Server}/xmltv.php?username={Enc(Username)}&password={Enc(Password)}";
    }

    /// <summary>État du compte renvoyé par le serveur.</summary>
    public sealed class AccountInfo
    {
        public bool Authenticated;
        public string Status;
        public DateTimeOffset? Expiry;
        public bool IsTrial;
        public int? MaxConnections;
        public int? ActiveConnections;
        public List<string> AllowedFormats = new List<string>();
        /// <summary>Fuseau du serveur (« Europe/Paris »), d'après server_info.timezone.</summary>
        public string ServerTimeZone;
        /// <summary>Heure du serveur à la vérification (server_info.timestamp_now).</summary>
        public DateTimeOffset? ServerNow;
        /// <summary>
        /// Décalage de l'heure locale du serveur à la vérification (server_info.time_now moins timestamp_now, au quart
        /// d'heure près) : null s'il ne les donne pas.
        /// </summary>
        public TimeSpan? ServerOffset;

        public bool IsActive => Authenticated && (Status == null || Status.Equals("active", StringComparison.OrdinalIgnoreCase));

        /// <summary>Décalage horaire du serveur à ce moment (heure d'été comprise) : voir <see cref="ServerTime.Offset"/>.</summary>
        public TimeSpan OffsetAt(DateTimeOffset at) => ServerTime.Offset(ServerTimeZone, ServerOffset, ServerNow, at);

        /// <summary>Jours restants (null = illimité).</summary>
        public int? DaysLeft(DateTimeOffset now)
        {
            if (Expiry == null) return null;
            return Math.Max(0, (int)Math.Ceiling((Expiry.Value - now).TotalDays));
        }

        /// <summary>Format du direct : HLS (m3u8) si le serveur l'autorise — le plus sûr pour le lecteur de la Xbox —, sinon TS.</summary>
        public string LiveExtension
        {
            get
            {
                var f = AllowedFormats.Select(x => x.ToLowerInvariant()).ToList();
                if (f.Count == 0 || f.Contains("m3u8")) return "m3u8";
                return "ts";
            }
        }
    }

    /// <summary>
    /// Fuseau horaire d'un serveur Xtream : ses adresses de replay donnent l'heure de début dans CE fuseau, heure
    /// d'été comprise. Le nom annoncé (« Europe/Paris ») est lu avec les fuseaux du système s'il les connaît (noms
    /// IANA sur .NET récent, noms Windows partout), sinon avec une table des fuseaux courants (décalage standard,
    /// heure d'été européenne ou nord-américaine) : .NET Native, sur la Xbox, ne connaît pas les noms IANA.
    /// </summary>
    public static class ServerTime
    {
        enum Summer { None, Europe, NorthAmerica }

        static readonly TimeSpan Hour = TimeSpan.FromHours(1);

        /// <summary>Fuseaux courants des serveurs : décalage standard (minutes) et règle d'heure d'été.</summary>
        static readonly Dictionary<string, (int Minutes, Summer Rule)> Table = BuildTable(
            (0, Summer.Europe, "Europe/London Europe/Dublin Europe/Lisbon Europe/Belfast Europe/Guernsey Europe/Isle_of_Man Europe/Jersey " +
                               "Atlantic/Canary Atlantic/Madeira Atlantic/Faroe Atlantic/Faeroe GB Eire Portugal WET"),
            (60, Summer.Europe, "Europe/Paris Europe/Berlin Europe/Madrid Europe/Rome Europe/Amsterdam Europe/Brussels Europe/Vienna " +
                                "Europe/Zurich Europe/Stockholm Europe/Oslo Europe/Copenhagen Europe/Prague Europe/Warsaw Europe/Budapest " +
                                "Europe/Belgrade Europe/Zagreb Europe/Ljubljana Europe/Bratislava Europe/Luxembourg Europe/Monaco " +
                                "Europe/Malta Europe/Andorra Europe/Tirane Europe/Sarajevo Europe/Skopje Europe/Podgorica Europe/Gibraltar " +
                                "Europe/Vaduz Europe/San_Marino Europe/Vatican Europe/Busingen Africa/Ceuta Arctic/Longyearbyen Poland CET MET"),
            (120, Summer.Europe, "Europe/Athens Europe/Helsinki Europe/Kiev Europe/Kyiv Europe/Bucharest Europe/Sofia Europe/Riga " +
                                 "Europe/Tallinn Europe/Vilnius Europe/Chisinau Europe/Mariehamn Europe/Uzhgorod Europe/Zaporozhye " +
                                 "Europe/Nicosia Asia/Nicosia Asia/Famagusta EET"),
            (-210, Summer.NorthAmerica, "America/St_Johns Canada/Newfoundland"),
            (-240, Summer.NorthAmerica, "America/Halifax Atlantic/Bermuda Canada/Atlantic"),
            (-300, Summer.NorthAmerica, "America/New_York America/Detroit America/Toronto America/Montreal America/Nassau America/Indianapolis " +
                                        "America/Indiana/Indianapolis America/Kentucky/Louisville US/Eastern Canada/Eastern EST5EDT"),
            (-360, Summer.NorthAmerica, "America/Chicago America/Indiana/Knox US/Central CST6CDT"),
            (-420, Summer.NorthAmerica, "America/Denver America/Boise US/Mountain MST7MDT"),
            (-480, Summer.NorthAmerica, "America/Los_Angeles America/Tijuana US/Pacific PST8PDT"),
            (-540, Summer.NorthAmerica, "America/Anchorage US/Alaska"),
            // Manitoba, Alberta et Colombie-Britannique : heure d'été toute l'année depuis le 1er novembre 2026 (tzdata 2026e)
            (-300, Summer.None, "America/Winnipeg Canada/Central"),
            (-360, Summer.None, "America/Edmonton Canada/Mountain"),
            (-420, Summer.None, "America/Vancouver Canada/Pacific"),
            // Maroc : UTC toute l'année (tzdata 2026e)
            (0, Summer.None, "UTC GMT UT UCT Z Zulu Universal Greenwich GMT0 Etc/UTC Etc/GMT Etc/UCT Etc/Universal Etc/Zulu Etc/GMT0 " +
                             "Etc/Greenwich Africa/Abidjan Africa/Accra Africa/Dakar Atlantic/Reykjavik Iceland Africa/Casablanca"),
            (60, Summer.None, "Africa/Lagos Africa/Algiers Africa/Tunis Africa/Kinshasa Africa/Douala"),
            (120, Summer.None, "Africa/Johannesburg Africa/Tripoli Africa/Khartoum Africa/Maputo Europe/Kaliningrad"),
            (180, Summer.None, "Europe/Istanbul Asia/Istanbul Turkey Europe/Moscow Europe/Minsk Europe/Simferopol Asia/Riyadh Asia/Baghdad " +
                               "Asia/Qatar Asia/Kuwait Asia/Bahrain Asia/Aden Asia/Amman Asia/Damascus Africa/Nairobi Africa/Addis_Ababa"),
            (210, Summer.None, "Asia/Tehran Iran"),
            (240, Summer.None, "Asia/Dubai Asia/Muscat Asia/Baku Asia/Tbilisi Asia/Yerevan Europe/Samara Indian/Mauritius"),
            (300, Summer.None, "Asia/Karachi Asia/Tashkent Asia/Yekaterinburg Indian/Maldives"),
            (330, Summer.None, "Asia/Kolkata Asia/Calcutta Asia/Colombo"),
            (345, Summer.None, "Asia/Kathmandu Asia/Katmandu"),
            (360, Summer.None, "Asia/Dhaka"),
            (420, Summer.None, "Asia/Bangkok Asia/Jakarta Asia/Ho_Chi_Minh Asia/Saigon"),
            (480, Summer.None, "Asia/Shanghai Asia/Hong_Kong Asia/Singapore Asia/Kuala_Lumpur Asia/Manila Asia/Taipei Australia/Perth PRC"),
            (540, Summer.None, "Asia/Tokyo Asia/Seoul Japan"),
            (-180, Summer.None, "America/Sao_Paulo America/Argentina/Buenos_Aires America/Buenos_Aires America/Montevideo"),
            (-240, Summer.None, "America/Caracas America/Puerto_Rico America/Santo_Domingo America/La_Paz"),
            (-300, Summer.None, "America/Bogota America/Lima America/Panama America/Jamaica America/Cancun"),
            (-360, Summer.None, "America/Mexico_City America/Regina America/Guatemala America/Costa_Rica"),
            (-420, Summer.None, "America/Phoenix"),
            (-600, Summer.None, "Pacific/Honolulu US/Hawaii"));

        /// <summary>Noms connus de la table (essais : comparée aux fuseaux du système).</summary>
        internal static IEnumerable<string> TableZones => Table.Keys;

        static Dictionary<string, (int, Summer)> BuildTable(params (int Minutes, Summer Rule, string Names)[] groups)
        {
            var table = new Dictionary<string, (int, Summer)>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in groups)
                foreach (var name in g.Names.Split(' '))
                    table[name] = (g.Minutes, g.Rule);
            return table;
        }

        /// <summary>« UTC+2 », « GMT-03:30 », « +01:00 » ; « Etc/GMT-3 » à la manière POSIX (signe inversé : UTC+3).</summary>
        static readonly Regex FixedName = new Regex(@"^(Etc/)?(?:UTC|GMT|UT)?\s*([+-])(\d{1,2})(?::?(\d{2}))?$",
                                                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly Dictionary<string, Func<DateTimeOffset, TimeSpan>> known =
            new Dictionary<string, Func<DateTimeOffset, TimeSpan>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Décalage du serveur au moment <paramref name="at"/>. Le fuseau nommé donne l'heure d'été ; mais si le
        /// serveur a envoyé son heure (<paramref name="reported"/>, mesurée à <paramref name="reportedAt"/>) et
        /// qu'elle contredit ce nom, c'est elle qui fait foi (c'est avec elle qu'il lit l'heure des replays). Rien
        /// de connu : UTC.
        /// </summary>
        public static TimeSpan Offset(string zone, TimeSpan? reported, DateTimeOffset? reportedAt, DateTimeOffset at)
        {
            var rules = Rules(zone);
            if (rules != null && (reported == null || reportedAt == null || SafeOffset(rules, reportedAt.Value) == reported.Value))
                return SafeOffset(rules, at);
            return reported ?? TimeSpan.Zero;
        }

        static TimeSpan SafeOffset(Func<DateTimeOffset, TimeSpan> rules, DateTimeOffset at)
        {
            try { return rules(at); }
            catch (ArgumentException) { return TimeSpan.Zero; }
        }

        /// <summary>Règles d'un fuseau : celles du système d'abord, puis la table, puis un décalage fixe écrit dans le nom.</summary>
        static Func<DateTimeOffset, TimeSpan> Rules(string zone)
        {
            zone = zone?.Trim();
            if (string.IsNullOrEmpty(zone)) return null;
            lock (known)
                if (known.TryGetValue(zone, out var found)) return found;
            var rules = SystemRules(zone) ?? BuiltinRules(zone);
            lock (known) known[zone] = rules;
            return rules;
        }

        static Func<DateTimeOffset, TimeSpan> SystemRules(string zone)
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(zone);
                return at => tz.GetUtcOffset(at);
            }
            // Nom inconnu du système (TimeZoneNotFoundException…), données illisibles, accès refusé
            catch (Exception) { return null; }
        }

        /// <summary>Règles de la table ou du nom seulement (sans le système) ; null si le nom n'y est pas.</summary>
        internal static Func<DateTimeOffset, TimeSpan> BuiltinRules(string zone)
        {
            zone = zone?.Trim();
            if (string.IsNullOrEmpty(zone)) return null;
            if (Table.TryGetValue(zone, out var z))
            {
                var standard = TimeSpan.FromMinutes(z.Minutes);
                switch (z.Rule)
                {
                    case Summer.Europe: return at => standard + (EuropeanSummer(at) ? Hour : TimeSpan.Zero);
                    case Summer.NorthAmerica: return at => standard + (AmericanSummer(at, standard) ? Hour : TimeSpan.Zero);
                    default: return at => standard;
                }
            }
            var m = FixedName.Match(zone);
            if (!m.Success) return null;
            int h = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            int min = m.Groups[4].Success ? int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) : 0;
            if (h > 14 || min >= 60) return null;
            var offset = new TimeSpan(h, min, 0);
            bool negative = m.Groups[2].Value == "-";
            if (m.Groups[1].Success) negative = !negative;
            if (negative) offset = offset.Negate();
            return at => offset;
        }

        /// <summary>Heure d'été européenne : du dernier dimanche de mars au dernier dimanche d'octobre, à 1 h UTC.</summary>
        static bool EuropeanSummer(DateTimeOffset at)
        {
            var utc = at.UtcDateTime;
            return utc >= LastSunday(utc.Year, 3).AddHours(1) && utc < LastSunday(utc.Year, 10).AddHours(1);
        }

        /// <summary>Heure d'été nord-américaine : du 2e dimanche de mars au 1er dimanche de novembre, à 2 h (heure locale).</summary>
        static bool AmericanSummer(DateTimeOffset at, TimeSpan standard)
        {
            var utc = at.UtcDateTime;
            var start = NthSunday(utc.Year, 3, 2).AddHours(2) - standard;
            var end = NthSunday(utc.Year, 11, 1).AddHours(2) - standard - Hour;
            return utc >= start && utc < end;
        }

        static DateTime LastSunday(int year, int month)
        {
            var d = new DateTime(year, month, DateTime.DaysInMonth(year, month), 0, 0, 0, DateTimeKind.Utc);
            return d.AddDays(-(int)d.DayOfWeek);
        }

        static DateTime NthSunday(int year, int month, int n)
        {
            var d = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
            return d.AddDays(((7 - (int)d.DayOfWeek) % 7) + 7 * (n - 1));
        }
    }

    /// <summary>Analyse des réponses player_api.php (fonctions pures : testées sans réseau).</summary>
    public static class XtreamParse
    {
        public static AccountInfo Account(string json)
        {
            var root = Json.ParseObject(json);
            var ui = root?.Obj("user_info");
            if (ui == null) throw new FluxException(FluxError.UnexpectedResponse);
            var si = root.Obj("server_info");
            var serverNow = si?.UnixDate("timestamp_now");
            return new AccountInfo
            {
                Authenticated = ui.Flag("auth"),
                Status = ui.Str("status"),
                Expiry = ui.UnixDate("exp_date"),
                IsTrial = ui.Flag("is_trial"),
                MaxConnections = ui.Int("max_connections"),
                ActiveConnections = ui.Int("active_cons"),
                AllowedFormats = (ui.Arr("allowed_output_formats") ?? new List<object>()).OfType<string>().ToList(),
                ServerTimeZone = si?.Str("timezone"),
                ServerNow = serverNow,
                ServerOffset = ReportedOffset(si?.Str("time_now"), serverNow),
            };
        }

        /// <summary>
        /// Décalage de l'heure locale du serveur (« 2025-10-09 10:53:20 ») sur son heure UTC du même instant,
        /// arrondi au quart d'heure ; null s'il manque l'une des deux ou si l'écart n'est pas un décalage possible.
        /// </summary>
        internal static TimeSpan? ReportedOffset(string localNow, DateTimeOffset? utcNow)
        {
            if (localNow == null || utcNow == null) return null;
            if (!DateTime.TryParseExact(localNow.Trim(), new[] { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH:mm:ss" },
                                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
                return null;
            var quarters = Math.Round((local - utcNow.Value.UtcDateTime).TotalMinutes / 15);
            if (Math.Abs(quarters) > 14 * 4) return null;
            return TimeSpan.FromMinutes(quarters * 15);
        }

        // Listes : lues élément par élément. Les versions « Stream » lisent un fichier du cache en flux et
        // disent si la liste est complète ; celles qui prennent un texte servent aux petites réponses.

        public static List<Category> Categories(string json) => FromText(json, Categories);
        public static List<LiveChannel> LiveStreams(string json) => FromText(json, LiveStreams);
        public static List<Movie> VodStreams(string json) => FromText(json, VodStreams);
        public static List<Series> SeriesList(string json) => FromText(json, SeriesList);

        delegate List<T> StreamParser<T>(System.IO.Stream input, out JsonScan scan);

        static List<T> FromText<T>(string json, StreamParser<T> parse)
        {
            using (var input = new System.IO.MemoryStream(Encoding.UTF8.GetBytes(json ?? "")))
                return parse(input, out _);
        }

        /// <summary>
        /// Une seule copie des textes répétés (catégorie, extension) : avec 200 000 films, autant de
        /// chaînes identiques en moins en mémoire.
        /// </summary>
        static string Shared(Dictionary<string, string> pool, string s)
        {
            if (s == null) return null;
            if (pool.TryGetValue(s, out var known)) return known;
            if (pool.Count < 10000) pool[s] = s;
            return s;
        }

        public static List<Category> Categories(System.IO.Stream input, out JsonScan scan)
        {
            var output = new List<Category>();
            var seen = new HashSet<string>();
            scan = Json.EachObject(input, o =>
            {
                var id = o.Str("category_id");
                var name = o.Str("category_name");
                if (id == null || name == null || !seen.Add(id)) return;
                output.Add(new Category(id, name));
            });
            return output;
        }

        public static List<LiveChannel> LiveStreams(System.IO.Stream input, out JsonScan scan)
        {
            var output = new List<LiveChannel>();
            var pool = new Dictionary<string, string>(StringComparer.Ordinal);
            scan = Json.EachObject(input, o =>
            {
                var sid = o.Str("stream_id");
                if (sid == null) return;
                var archive = o.Flag("tv_archive");
                output.Add(new LiveChannel(
                    Ids.Live(sid), sid,
                    o.Str("name") ?? Tr.T("Sans nom", "Untitled"),
                    ValidImage(o.Str("stream_icon")),
                    Shared(pool, o.Str("category_id") ?? ""),
                    o.Str("epg_channel_id"),
                    o.Int("num") ?? 0,
                    archive ? Math.Max(1, o.Int("tv_archive_duration") ?? 1) : 0,
                    isAdult: o.Flag("is_adult")));
            });
            return output;
        }

        public static List<Movie> VodStreams(System.IO.Stream input, out JsonScan scan)
        {
            var output = new List<Movie>();
            var pool = new Dictionary<string, string>(StringComparer.Ordinal);
            scan = Json.EachObject(input, o =>
            {
                var sid = o.Str("stream_id");
                if (sid == null) return;
                var year = o.Int("year");
                output.Add(new Movie(
                    Ids.Vod(sid), sid,
                    o.Str("name") ?? o.Str("title") ?? Tr.T("Sans titre", "Untitled"),
                    ValidImage(o.Str("stream_icon")) ?? ValidImage(o.Str("cover")),
                    o.Rating("rating"),
                    o.UnixDate("added"),
                    Shared(pool, o.Str("container_extension") ?? "mp4"),
                    Shared(pool, o.Str("category_id") ?? ""),
                    year >= 1900 && year <= 2100 ? year : null,
                    isAdult: o.Flag("is_adult")));
            });
            return output;
        }

        public static List<Series> SeriesList(System.IO.Stream input, out JsonScan scan)
        {
            var output = new List<Series>();
            var pool = new Dictionary<string, string>(StringComparer.Ordinal);
            scan = Json.EachObject(input, o =>
            {
                var sid = o.Str("series_id");
                if (sid == null) return;
                output.Add(new Series(
                    sid,
                    o.Str("name") ?? o.Str("title") ?? Tr.T("Sans titre", "Untitled"),
                    ValidImage(o.Str("cover")),
                    o.Str("plot"),
                    Shared(pool, o.Str("genre")),
                    o.Rating("rating"),
                    Shared(pool, o.Str("category_id") ?? ""),
                    o.UnixDate("last_modified"),
                    YearOf(o.Str("releaseDate") ?? o.Str("release_date") ?? o.Str("year")),
                    isAdult: o.Flag("is_adult")));
            });
            return output;
        }

        static int? YearOf(string s)
        {
            if (s == null || s.Length < 4) return null;
            if (!int.TryParse(s.Substring(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y)) return null;
            return y >= 1900 && y <= 2100 ? y : (int?)null;
        }

        /// <summary>
        /// Saisons et épisodes. Selon les panels, "episodes" est un objet {"1":[…]} OU un tableau
        /// [[…],[…]] (voire [] vide) : les deux sont gérés.
        /// </summary>
        public static SeriesDetails SeriesInfo(string json)
        {
            var root = Json.ParseObject(json) ?? new Dictionary<string, object>();
            var details = new SeriesDetails();

            void Add(Dictionary<string, object> o, int fallbackSeason, int index)
            {
                var epId = o.Str("id");
                if (epId == null) return;
                var info = o.Obj("info") ?? new Dictionary<string, object>();
                var season = o.Int("season") ?? fallbackSeason;
                var ep = new Episode(
                    Ids.Episode(epId), epId,
                    CleanEpisodeTitle(o.Str("title") ?? Tr.T("Épisode ", "Episode ") + (index + 1)),
                    season,
                    o.Int("episode_num") ?? index + 1,
                    o.Str("container_extension") ?? "mkv",
                    info.Str("plot") ?? info.Str("description"),
                    ValidImage(info.Str("movie_image")) ?? ValidImage(info.Str("cover_big")),
                    info.Int("duration_secs") ?? ParseDuration(info.Str("duration")),
                    null);
                if (!details.Seasons.TryGetValue(season, out var list)) details.Seasons[season] = list = new List<Episode>();
                list.Add(ep);
            }

            root.TryGetValue("episodes", out var episodes);
            if (episodes is Dictionary<string, object> dict)
            {
                foreach (var kv in dict)
                {
                    if (!int.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var num) || !(kv.Value is List<object> list)) continue;
                    for (int i = 0; i < list.Count; i++)
                        if (list[i] is Dictionary<string, object> o) Add(o, num, i);
                }
            }
            else if (episodes is List<object> arr)
            {
                for (int s = 0; s < arr.Count; s++)
                {
                    if (arr[s] is List<object> list)
                    {
                        for (int i = 0; i < list.Count; i++)
                            if (list[i] is Dictionary<string, object> o) Add(o, s + 1, i);
                    }
                    else if (arr[s] is Dictionary<string, object> o)
                    {
                        Add(o, 1, s);
                    }
                }
            }
            // Même numéro d'épisode en double (fichiers de secours) : on garde le premier
            foreach (var k in details.Seasons.Keys.ToList())
            {
                var seen = new HashSet<int>();
                details.Seasons[k] = details.Seasons[k].OrderBy(e => e.Number).Where(e => seen.Add(e.Number)).ToList();
            }

            var infoRoot = root.Obj("info") ?? new Dictionary<string, object>();
            details.Plot = infoRoot.Str("plot");
            details.Cover = ValidImage(infoRoot.Str("cover"));
            details.Backdrop = infoRoot.FirstUrl("backdrop_path");
            details.Genre = infoRoot.Str("genre");
            details.Rating = infoRoot.Rating("rating");
            details.Year = YearOf(infoRoot.Str("releaseDate") ?? infoRoot.Str("release_date"));
            details.Cast = infoRoot.Str("cast");
            details.Director = infoRoot.Str("director");
            return details;
        }

        public static MovieInfo VodInfo(string json)
        {
            var info = Json.ParseObject(json)?.Obj("info");
            if (info == null) return null;
            var trailer = info.Str("youtube_trailer") ?? info.Str("trailer");
            return new MovieInfo
            {
                Plot = info.Str("plot") ?? info.Str("description"),
                Cast = info.Str("cast") ?? info.Str("actors"),
                Director = info.Str("director"),
                Genre = info.Str("genre"),
                ReleaseDate = info.Str("releasedate") ?? info.Str("release_date"),
                DurationSecs = info.Int("duration_secs") ?? ParseDuration(info.Str("duration")),
                Rating = info.Rating("rating"),
                Cover = ValidImage(info.Str("movie_image")) ?? ValidImage(info.Str("cover_big")),
                Backdrop = info.FirstUrl("backdrop_path"),
                Trailer = trailer == null ? null : YoutubeId(trailer),
            };
        }

        /// <summary>
        /// get_short_epg / get_simple_data_table : titres et descriptions en base64. Heures en secondes Unix (UTC) :
        /// le fuseau du serveur n'y entre pas. « has_archive » (programmes passés enregistrés) est gardé tel quel, ou
        /// null s'il manque (voir <see cref="Programme.Archive"/>).
        /// </summary>
        public static List<Programme> EpgListings(string json) => EpgListings(json, out _, out _);

        /// <param name="readable">Réponse JSON (sinon : page d'erreur, réponse coupée).</param>
        /// <param name="listed">La réponse a bien une liste « epg_listings » (même vide) : l'action est connue du serveur.</param>
        internal static List<Programme> EpgListings(string json, out bool readable, out bool listed)
        {
            var parsed = Json.Parse(json);
            var root = parsed as Dictionary<string, object>;
            readable = parsed is Dictionary<string, object> || parsed is List<object>;
            listed = root != null && root.ContainsKey("epg_listings");
            var arr = root?.Arr("epg_listings");
            var list = new List<Programme>();
            if (arr == null) return list;
            foreach (var item in arr)
            {
                if (!(item is Dictionary<string, object> o)) continue;
                var st = o.UnixDate("start_timestamp");
                var en = o.UnixDate("stop_timestamp") ?? o.UnixDate("end_timestamp");
                if (st == null || en == null || en <= st) continue;
                var title = Base64(o.Str("title")).Trim();
                if (title.Length == 0) continue;
                var desc = Base64(o.Str("description")).Trim();
                bool? archive = o.Str("has_archive") == null ? (bool?)null : o.Flag("has_archive");
                list.Add(new Programme(st.Value, en.Value, title, desc.Length == 0 ? null : desc, archive));
            }
            var seen = new HashSet<DateTimeOffset>();
            return list.OrderBy(p => p.Start).Where(p => seen.Add(p.Start)).ToList();
        }

        // ───────────────────────────── Outils ─────────────────────────────

        static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary>
        /// Texte en base64 (titres du guide Xtream). Certains panels envoient le texte en clair : s'il ne se
        /// décode pas en UTF-8 lisible, il est rendu tel quel (avant, « News » devenait du charabia).
        /// </summary>
        public static string Base64(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var clean = new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace('-', '+').Replace('_', '/');
            if (clean.Length == 0 || clean.Length % 4 == 1) return s;
            // Remplissage « = » parfois omis
            if (clean.Length % 4 != 0) clean += new string('=', 4 - clean.Length % 4);
            try
            {
                var text = StrictUtf8.GetString(Convert.FromBase64String(clean));
                foreach (var c in text)
                    if (char.IsControl(c) && c != '\n' && c != '\r' && c != '\t') return s;
                return text;
            }
            catch (FormatException) { return s; }
            // Octets qui ne sont pas de l'UTF-8 (DecoderFallbackException)
            catch (ArgumentException) { return s; }
        }

        /// <summary>
        /// Durée → secondes : « 01:52:10 », « 01:52 » (1 h 52), « 45:30 » (45 min 30 s), « 1h52 », « 1 h 52 min »,
        /// « 112 min », « 95 » (minutes jusqu'à 240), « 6730 » (secondes au-delà).
        /// </summary>
        public static int? ParseDuration(string s)
        {
            if (s == null) return null;
            var t = s.Trim().ToLowerInvariant();
            if (t.Length == 0) return null;
            if (t.Contains(":"))
            {
                var parts = t.Split(':');
                if (parts.Length > 3) return null;
                var n = new int[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                    if (!int.TryParse(parts[i].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out n[i]) || n[i] > 100000) return null;
                long secs;
                if (parts.Length == 3) secs = n[0] * 3600L + n[1] * 60L + n[2];
                // Deux nombres : heures et minutes pour un film (« 01:52 »), minutes et secondes au-delà de 3
                else if (parts.Length == 2) secs = n[0] <= 3 ? n[0] * 3600L + n[1] * 60L : n[0] * 60L + n[1];
                else secs = n[0];
                return secs > 0 && secs < int.MaxValue ? (int)secs : (int?)null;
            }
            long total = 0;
            bool withUnit = false;
            int? plain = null;
            int k = 0;
            while (k < t.Length)
            {
                if (!Ids.IsAsciiDigit(t[k])) { k++; continue; }
                int start = k;
                while (k < t.Length && Ids.IsAsciiDigit(t[k])) k++;
                if (k - start > 6) return null;
                int v = int.Parse(t.Substring(start, k - start), NumberStyles.None, CultureInfo.InvariantCulture);
                int u = k;
                while (u < t.Length && t[u] == ' ') u++;
                char unit = u < t.Length ? t[u] : '\0';
                if (unit == 'h') { total += v * 3600L; withUnit = true; }
                else if (unit == 'm') { total += v * 60L; withUnit = true; }
                else if (unit == 's') { total += v; withUnit = true; }
                // « 1h52 » : le nombre qui suit les heures compte en minutes
                else if (withUnit) total += v * 60L;
                else if (plain == null) plain = v;
            }
            if (withUnit) return total > 0 && total < int.MaxValue ? (int)total : (int?)null;
            if (plain == null || plain <= 0) return null;
            return plain <= 240 ? plain * 60 : plain;
        }

        /// <summary>Identifiant YouTube depuis un identifiant seul ou une adresse.</summary>
        public static string YoutubeId(string s)
        {
            var t = (s ?? "").Trim();
            if (t.Length == 11 && !t.Contains("/") && !t.Contains("=")) return t;
            if (Uri.TryCreate(t, UriKind.Absolute, out var u))
            {
                foreach (var part in u.Query.TrimStart('?').Split('&'))
                    if (part.StartsWith("v=", StringComparison.Ordinal) && part.Length == 13) return part.Substring(2);
                var last = u.AbsolutePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
                if (last.Length == 11) return last;
            }
            return null;
        }

        /// <summary>Images « vides » fréquentes chez les fournisseurs.</summary>
        public static string ValidImage(string s)
        {
            var t = (s ?? "").Trim();
            return t.StartsWith("http", StringComparison.OrdinalIgnoreCase) && t.Length > 10 ? t : null;
        }

        static readonly Regex EpisodeMarker = new Regex(@"[Ss]\d{1,2}\s?[Ee]\d{1,3}");

        /// <summary>« Brumes - S01E03 - Les Disparus » → « Les Disparus ».</summary>
        public static string CleanEpisodeTitle(string raw)
        {
            var t = (raw ?? "").Trim();
            var m = EpisodeMarker.Match(t);
            if (m.Success)
            {
                var after = t.Substring(m.Index + m.Length).Trim(' ', '-', '–', ':', '·', '|');
                if (after.Length > 0) t = after;
            }
            return t;
        }
    }
}
