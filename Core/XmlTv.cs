using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;

namespace FluxTV.Core
{
    /// <summary>
    /// Guide TV au format XMLTV (playlists M3U). On ne garde que les chaînes de la playlist, une fenêtre
    /// utile (voir <see cref="Window"/>) et des résumés courts : un guide complet pèse vite des centaines
    /// de Mo (404 Mo lus gardaient 152 Mo en mémoire).
    /// </summary>
    public static class XmlTv
    {
        /// <summary>Longueur maximale d'un résumé gardé en mémoire (coupé à un espace, suivi de « … »).</summary>
        public const int DescriptionMax = 300;

        /// <summary>La même, pour le programme d'une seule chaîne (<see cref="ChannelInFile"/>) : le résumé s'y lit en entier.</summary>
        public const int FullDescriptionMax = 2000;

        /// <summary>
        /// Identifiant de chaîne tel qu'il est comparé : « TF1.fr » dans la playlist et « tf1.fr » dans le
        /// guide désignent la même chaîne. Sans cela, le guide restait vide pour ces chaînes.
        /// </summary>
        public static string Key(string id) => (id ?? "").Trim().ToLowerInvariant();

        /// <summary>
        /// Clé d'une chaîne d'après son nom, pour une playlist sans « tvg-id » (ou dont l'identifiant n'est pas celui du
        /// guide) : « FR| TF1 FHD » dans la playlist et « TF1 HD » dans le guide désignent la même chaîne ; « Canal » et
        /// « Canal+ » non. Vide si le nom ne dit rien. Ne ressemble jamais à un identifiant (voir <see cref="Key"/>).
        /// </summary>
        public static string NameKey(string name)
        {
            var folded = TextTools.Fold(TextTools.CleanChannel(name).Name);
            var letters = new string(folded.Where(c => char.IsLetterOrDigit(c) || c == '+').ToArray());
            return letters.Length == 0 ? "" : "\u0001" + letters;
        }

        /// <summary>Durée de vie d'un guide lu : il est relu (ou retéléchargé) au plus tard après ce délai.</summary>
        public static readonly TimeSpan Lifetime = TimeSpan.FromHours(6);

        /// <summary>Le guide en grille remonte jusqu'à 2 h avant maintenant…</summary>
        public static readonly TimeSpan Before = TimeSpan.FromHours(2);

        /// <summary>
        /// … et va jusqu'à 12 h après, et cela pendant toute la vie d'un guide lu (<see cref="Lifetime"/>) : un guide
        /// lu il y a 5 h couvre encore les 12 h à venir.
        /// </summary>
        public static readonly TimeSpan After = TimeSpan.FromHours(12) + Lifetime;

        /// <summary>
        /// Programmes gardés : de 2 h avant maintenant à 18 h après (voir <see cref="After"/>), et au moins toute
        /// la journée en cours (heure de l'appareil), pour le programme du jour. Soit 24 à 42 h de programmes.
        /// </summary>
        public static (DateTimeOffset From, DateTimeOffset To) Window(DateTimeOffset now)
        {
            var local = now.ToLocalTime();
            var midnight = new DateTimeOffset(local.Date, local.Offset);
            var from = now - Before;
            if (midnight < from) from = midnight;
            var to = now + After;
            var tomorrow = midnight.AddDays(1);
            if (tomorrow > to) to = tomorrow;
            return (from, to);
        }

        /// <summary>
        /// Programmes des chaînes voulues, indexés par <see cref="Key"/> ; avec <paramref name="names"/> (clés
        /// <see cref="NameKey"/>), aussi ceux des chaînes du guide qui portent ces noms, indexés par la clé du nom.
        /// </summary>
        public static Dictionary<string, List<Programme>> Parse(byte[] data, ISet<string> wanted, DateTimeOffset now, ISet<string> names = null)
        {
            using (var memory = new MemoryStream(data ?? new byte[0]))
            using (var stream = Gzip.IsGzip(data) ? Gzip.Reading(memory) : memory)
                return Parse(stream, wanted, now, names);
        }

        /// <summary>
        /// Guide lu en flux depuis le disque, décompressé au fil de la lecture : un guide de plusieurs
        /// centaines de Mo ne passe jamais en entier par la mémoire.
        /// </summary>
        public static Dictionary<string, List<Programme>> ParseFile(string path, ISet<string> wanted, DateTimeOffset now, ISet<string> names = null)
        {
            try
            {
                using (var stream = Gzip.OpenFile(path))
                    return Parse(stream, wanted, now, names);
            }
            catch (IOException) { return new Dictionary<string, List<Programme>>(StringComparer.Ordinal); }
            catch (UnauthorizedAccessException) { return new Dictionary<string, List<Programme>>(StringComparer.Ordinal); }
        }

        /// <summary>
        /// Programme d'une seule chaîne sur une période, lu dans un guide du cache : par son identifiant (« tvg-id »), sinon
        /// par son nom. Le guide en mémoire s'arrête à la journée (<see cref="Window"/>) ; celui-ci va aussi loin que le
        /// fichier. Liste vide si le guide ne la connaît pas ; la lecture s'arrête dès l'annulation (OperationCanceledException).
        /// </summary>
        public static List<Programme> ChannelInFile(string path, string tvgId, string rawName, DateTimeOffset from, DateTimeOffset to, CancellationToken cancel = default)
        {
            string id = Key(tvgId), name = NameKey(rawName);
            var wanted = new HashSet<string>(StringComparer.Ordinal);
            if (id.Length > 0) wanted.Add(id);
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (name.Length > 0) names.Add(name);
            Dictionary<string, List<Programme>> read;
            try
            {
                using (var stream = Gzip.OpenFile(path))
                    read = Parse(stream, wanted, from, to, names, FullDescriptionMax, cancel);
            }
            catch (IOException) { return new List<Programme>(); }
            catch (UnauthorizedAccessException) { return new List<Programme>(); }
            if (id.Length > 0 && read.TryGetValue(id, out var list)) return list;
            return name.Length > 0 && read.TryGetValue(name, out list) ? list : new List<Programme>();
        }

        /// <summary>Programme lu, avant le calcul des fins manquantes.</summary>
        sealed class Pending
        {
            public DateTimeOffset Start;
            public DateTimeOffset? Stop;
            public string Title;
            public string Desc;
        }

        public static Dictionary<string, List<Programme>> Parse(Stream stream, ISet<string> wanted, DateTimeOffset now, ISet<string> names = null)
        {
            var (from, to) = Window(now);
            return Parse(stream, wanted, from, to, names, DescriptionMax, CancellationToken.None);
        }

        static Dictionary<string, List<Programme>> Parse(Stream stream, ISet<string> wanted, DateTimeOffset from, DateTimeOffset to, ISet<string> names,
                                                         int descriptionMax, CancellationToken cancel)
        {
            // Sans « stop » (attribut facultatif), la fin est le début du programme suivant : on lit un peu
            // plus large pour la connaître
            var looseFrom = from.AddHours(-6);
            var looseTo = to.AddHours(6);
            var keys = new HashSet<string>(wanted.Select(Key), StringComparer.Ordinal);
            var pending = new Dictionary<string, List<Pending>>(StringComparer.Ordinal);
            // Chaînes du guide choisies par leur nom (« display-name »), annoncées avant les programmes : la première
            // déclarée sous un nom le garde
            var named = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var taken = new HashSet<string>(StringComparer.Ordinal);
            string declared = null;
            // Une seule copie des titres répétés (« Journal », « Météo »…)
            var titles = new Dictionary<string, string>(StringComparer.Ordinal);
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                IgnoreComments = true,
                IgnoreWhitespace = true,
                IgnoreProcessingInstructions = true,
                XmlResolver = null,
                CheckCharacters = false,
            };
            try
            {
                var head = new byte[TextEncoding.SampleSize];
                int count = PrefixedStream.Fill(stream, head);
                var encoding = EncodingOf(head, count);
                var input = new PrefixedStream(head, count, stream);
                // Encodage choisi ici (Latin-1, ou UTF-8 annoncé mais faux) : XmlReader ignore alors celui
                // qui est déclaré, qu'il ne saurait pas lire (« windows-1252 » donnait un guide vide)
                using (var text = encoding == null ? null : new StreamReader(input, encoding, false, 81920, true))
                using (var r = text == null ? XmlReader.Create(input, settings) : XmlReader.Create(text, settings))
                {
                    r.MoveToContent();
                    while (!r.EOF)
                    {
                        if (r.NodeType == XmlNodeType.Element && names != null && r.Name == "display-name" && !string.IsNullOrEmpty(declared))
                        {
                            string shown;
                            try { shown = r.ReadElementContentAsString(); }
                            catch (XmlException) { shown = null; r.Skip(); }
                            var name = NameKey(shown);
                            if (name.Length > 0 && names.Contains(name) && taken.Add(name))
                            {
                                if (!named.TryGetValue(declared, out var under)) named[declared] = under = new List<string>();
                                under.Add(name);
                            }
                            continue;
                        }
                        if (r.NodeType != XmlNodeType.Element || r.Name != "programme")
                        {
                            if (r.NodeType == XmlNodeType.Element && r.Name == "channel") declared = Key(r.GetAttribute("id"));
                            r.Read();
                            continue;
                        }
                        cancel.ThrowIfCancellationRequested();
                        var channel = Key(r.GetAttribute("channel"));
                        var start = Date(r.GetAttribute("start"));
                        var stop = Date(r.GetAttribute("stop"));
                        bool keep = channel.Length > 0 && (keys.Contains(channel) || named.ContainsKey(channel)) && start.HasValue
                                    && (stop.HasValue
                                        ? stop > start && stop >= from && start <= to
                                        : start >= looseFrom && start <= looseTo);
                        if (!keep)
                        {
                            r.Skip();
                            continue;
                        }
                        string title = null, desc = null;
                        using (var sub = r.ReadSubtree())
                        {
                            sub.Read();
                            while (!sub.EOF)
                            {
                                if (sub.NodeType == XmlNodeType.Element && (sub.Name == "title" || sub.Name == "desc"))
                                {
                                    var element = sub.Name;
                                    string content;
                                    try { content = sub.ReadElementContentAsString(); }
                                    catch (XmlException) { content = null; sub.Skip(); }
                                    // Plusieurs <title lang="…"> par programme : on garde le premier
                                    if (element == "title" && title == null) title = content;
                                    else if (element == "desc" && desc == null) desc = content;
                                    continue;
                                }
                                sub.Read();
                            }
                        }
                        r.Read();
                        title = title?.Trim();
                        if (string.IsNullOrEmpty(title)) continue;
                        if (titles.TryGetValue(title, out var known)) title = known;
                        else if (titles.Count < 50000) titles[title] = title;
                        desc = Clip(desc?.Trim(), descriptionMax);
                        if (!pending.TryGetValue(channel, out var list)) pending[channel] = list = new List<Pending>();
                        list.Add(new Pending { Start = start.Value, Stop = stop, Title = title, Desc = string.IsNullOrEmpty(desc) ? null : desc });
                    }
                }
            }
            catch (XmlException)
            {
                // Guide tronqué ou mal formé : on garde ce qui a été lu
            }
            catch (IOException)
            {
                // Fichier coupé pendant la lecture : idem
            }
            catch (InvalidDataException)
            {
                // Compression abîmée : idem
            }

            var result = new Dictionary<string, List<Programme>>(StringComparer.Ordinal);
            foreach (var kv in pending)
            {
                var sorted = kv.Value.OrderBy(p => p.Start).ToList();
                var output = new List<Programme>(sorted.Count);
                for (int i = 0; i < sorted.Count; i++)
                {
                    var p = sorted[i];
                    var end = p.Stop;
                    if (end == null)
                    {
                        for (int j = i + 1; j < sorted.Count && end == null; j++)
                            if (sorted[j].Start > p.Start) end = sorted[j].Start;
                        // Dernier programme connu, ou suivant trop lointain : une heure
                        if (end == null || end.Value - p.Start > TimeSpan.FromHours(24)) end = p.Start.AddHours(1);
                    }
                    if (end.Value <= p.Start || end.Value < from || p.Start > to) continue;
                    output.Add(new Programme(p.Start, end.Value, p.Title, p.Desc));
                }
                if (output.Count == 0) continue;
                if (keys.Contains(kv.Key)) result[kv.Key] = output;
                if (named.TryGetValue(kv.Key, out var shownNames))
                    foreach (var name in shownNames) result[name] = output;
            }
            return result;
        }

        /// <summary>Texte coupé à <paramref name="max"/> caractères au plus, à un espace si possible, suivi de « … ».</summary>
        public static string Clip(string s, int max)
        {
            if (s == null || s.Length <= max) return s;
            int cut = s.LastIndexOf(' ', max - 1);
            if (cut < max / 2) cut = max - 1;
            if (cut > 0 && char.IsHighSurrogate(s[cut - 1])) cut--;
            return s.Substring(0, cut).TrimEnd(' ', ',', ';', ':', '-', '–') + "…";
        }

        static readonly HashSet<string> Latin1Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "iso-8859-1", "iso8859-1", "iso_8859-1", "latin1", "latin-1", "l1", "windows-1252", "cp1252", "x-cp1252",
            "iso-8859-15", "iso8859-15", "latin-9",
        };

        /// <summary>
        /// Encodage à imposer au guide, ou null pour laisser XmlReader suivre la déclaration (UTF-8, UTF-16,
        /// marque d'ordre des octets) : Windows-1252 si le guide se déclare en Latin-1, ou s'il se dit UTF-8
        /// alors que ses octets n'en sont pas.
        /// </summary>
        static Encoding EncodingOf(byte[] head, int count)
        {
            if (count >= 2 && ((head[0] == 0xFF && head[1] == 0xFE) || (head[0] == 0xFE && head[1] == 0xFF))) return null;
            if (count >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF) return null;
            var prolog = Encoding.ASCII.GetString(head, 0, Math.Min(count, 256));
            string declared = null;
            if (prolog.StartsWith("<?xml", StringComparison.Ordinal))
            {
                int close = prolog.IndexOf("?>", StringComparison.Ordinal);
                var decl = close > 0 ? prolog.Substring(0, close) : prolog;
                int e = decl.IndexOf("encoding", StringComparison.OrdinalIgnoreCase);
                if (e >= 0)
                {
                    int q = decl.IndexOfAny(new[] { '"', '\'' }, e);
                    int q2 = q >= 0 ? decl.IndexOf(decl[q], q + 1) : -1;
                    if (q2 > q) declared = decl.Substring(q + 1, q2 - q - 1).Trim();
                }
            }
            if (declared != null && Latin1Names.Contains(declared)) return TextEncoding.Windows1252;
            if (declared != null && !declared.Equals("utf-8", StringComparison.OrdinalIgnoreCase) && !declared.Equals("utf8", StringComparison.OrdinalIgnoreCase))
                return null;
            return TextEncoding.IsUtf8(head, 0, count, count < head.Length) ? null : TextEncoding.Windows1252;
        }

        /// <summary>« 20261002203000 +0200 » (ou sans décalage : heure UTC).</summary>
        public static DateTimeOffset? Date(string raw)
        {
            raw = raw?.Trim();
            if (string.IsNullOrEmpty(raw)) return null;
            int n = 0;
            while (n < raw.Length && Ids.IsAsciiDigit(raw[n])) n++;
            if (n < 12) return null;
            int Num(int from, int len) => from + len <= n ? int.Parse(raw.Substring(from, len), CultureInfo.InvariantCulture) : 0;
            var offset = TimeSpan.Zero;
            var rest = raw.Substring(n).Trim();
            if (rest.Length >= 5 && (rest[0] == '+' || rest[0] == '-')
                && int.TryParse(rest.Substring(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var hh)
                && int.TryParse(rest.Substring(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var mm))
            {
                offset = new TimeSpan(hh, mm, 0);
                if (rest[0] == '-') offset = offset.Negate();
            }
            try
            {
                return new DateTimeOffset(Num(0, 4), Num(4, 2), Num(6, 2), Num(8, 2), Num(10, 2), n >= 14 ? Num(12, 2) : 0, offset);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
