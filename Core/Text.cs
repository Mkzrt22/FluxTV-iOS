using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace FluxTV.Core
{
    /// <summary>
    /// Outils texte : recherche insensible aux accents, tri à la française, et surtout nettoyage
    /// des noms envoyés par les fournisseurs IPTV.
    ///
    ///    « FR| TF1 FHD »                → « TF1 » + badge FHD
    ///    « |FR| CANAL+ SPORT ᵁᴴᴰ »      → « CANAL+ SPORT » + badge 4K
    ///    « FR - Dune (2021) [MULTI] »   → « Dune », 2021, badge MULTI
    ///    « FR | SPORTS » (catégorie)    → « Sports »
    /// </summary>
    public static class TextTools
    {
        // ───────────────────────────── Recherche, tri ─────────────────────────────

        /// <summary>
        /// "Les Misérables" → "les miserables" (accents, casse et largeur ignorés) ; « Œuvre » → « oeuvre »,
        /// « Æ » → « ae », « ß » → « ss » : « coeur » trouve « Cœur ».
        /// </summary>
        public static string Fold(string s) => FoldCore(s, true);

        /// <summary>Mots des catégories de nouveautés en français, en anglais et en portugais (sans accents ni majuscules).</summary>
        static readonly string[] NewReleaseWords = { "nouveau", "dernier", "recent", "new", "latest", "lancamento", "novidade", "ultimo" };

        /// <summary>
        /// Catégorie de nouveautés (« Nouveautés », « Derniers ajouts », « New releases », « Lançamentos »…) : les films et
        /// les séries s'ouvrent sur elle, et l'accueil montre ses films.
        /// </summary>
        public static bool IsNewReleases(string category)
        {
            var f = Fold(category);
            return NewReleaseWords.Any(w => f.Contains(w));
        }

        /// <summary>Comme <see cref="Fold"/>, sans développer œ, æ, ß (clés déjà enregistrées : séries de playlist).</summary>
        internal static string FoldKeepingLigatures(string s) => FoldCore(s, false);

        static string FoldCore(string s, bool ligatures)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var d = s.Normalize(NormalizationForm.FormKD);
            var sb = new StringBuilder(d.Length);
            foreach (var c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                var l = char.ToLowerInvariant(c);
                if (ligatures)
                {
                    switch (l)
                    {
                        case 'œ': sb.Append("oe"); continue;
                        case 'æ': sb.Append("ae"); continue;
                        case 'ß': sb.Append("ss"); continue;
                        case 'ø': sb.Append('o'); continue;
                        case 'ł': sb.Append('l'); continue;
                        case 'đ': sb.Append('d'); continue;
                    }
                }
                sb.Append(l);
            }
            return sb.ToString();
        }

        /// <summary>Tri A→Z à la française (« Été » entre « Eau » et « Fargo »), nombres dans l'ordre naturel.</summary>
        public static int FrenchCompare(string a, string b)
        {
            int c = CompareFolded(Fold(a), Fold(b));
            return c != 0 ? c : string.CompareOrdinal(a ?? "", b ?? "");
        }

        /// <summary>Comparaison de deux textes déjà passés par Fold (tri de longues listes).</summary>
        public static int CompareFolded(string fa, string fb)
        {
            fa = fa ?? "";
            fb = fb ?? "";
            int i = 0, j = 0;
            while (i < fa.Length && j < fb.Length)
            {
                if (char.IsDigit(fa[i]) && char.IsDigit(fb[j]))
                {
                    int si = i, sj = j;
                    while (i < fa.Length && char.IsDigit(fa[i])) i++;
                    while (j < fb.Length && char.IsDigit(fb[j])) j++;
                    string na = fa.Substring(si, i - si).TrimStart('0'), nb = fb.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    int c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                    continue;
                }
                if (fa[i] != fb[j]) return fa[i].CompareTo(fb[j]);
                i++;
                j++;
            }
            return (fa.Length - i).CompareTo(fb.Length - j);
        }

        /// <summary>Tous les mots de la recherche figurent dans le texte (ordre libre, accents ignorés).</summary>
        public static bool Matches(string text, IList<string> words) => MatchesFolded(Fold(text), words);

        /// <summary>Comme Matches, pour un texte déjà passé par Fold.</summary>
        public static bool MatchesFolded(string folded, IList<string> words)
        {
            if (words == null || words.Count == 0) return true;
            foreach (var w in words)
                if (folded.IndexOf(w, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        public static List<string> QueryWords(string q) =>
            Fold(q).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        // ───────────────────────────── Contenu adulte ─────────────────────────────

        /// <summary>Expressions permises : elles contiennent un mot guetté, sans rien annoncer de tel (retirées avant l'examen).</summary>
        static readonly Regex AllowedWords = new Regex(
            @"(?<!\w)(?:adult swim|adult contemporary|adulte contemporain|young adults?|jeunes adultes|jeune adulte|jovens adultos|jovem adulto|sex education|sex and the city)(?!\w)",
            RegexOptions.CultureInvariant);

        /// <summary>« 18+ », « +18 », « VOD -18 », « FSK 18 », « x-rated » ; pas « 2018+ », « +180 chaînes », « 2017-18 ».</summary>
        static readonly Regex AdultMarks = new Regex(
            @"(?<![\w+])x[- ]rated(?!\w)|(?<![0-9])18\s?\+|\+18(?![0-9])|\+ 18\s*$|(?:^|\s)-18(?![0-9])|(?<!\w)(?:fsk|ab|moins de|under)[ -]?18(?!\w)",
            RegexOptions.CultureInvariant);

        /// <summary>Débuts de mots guettés (« adultos », « erotique », « porno »…).</summary>
        static readonly string[] AdultStarts =
        {
            "adult", "porn", "eroti", "hentai", "hustler", "playboy", "brazzer", "dorcel", "penthouse", "onlyfans", "redlight",
            "xvideo", "xnxx", "milf",
        };

        /// <summary>Mots guettés en entier seulement (« sex » n'est ni « Essex » ni « Sexta-Feira »).</summary>
        static readonly HashSet<string> AdultWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "xxx", "sex", "sexe", "sexo", "sexy", "nsfw", "xrated", "libertin", "libertine", "yetiskin", "erwachsene",
            "volwassenen", "doroslych", "взрослых", "эротика", "ενηλικων", "للكبار",
        };

        /// <summary>Mots trop courants pour compter seuls : seulement si tout le reste du nom est neutre (« Canais Hot », pas « Hot Wheels »).</summary>
        static readonly HashSet<string> LoneAdultWords = new HashSet<string>(StringComparer.Ordinal) { "hot", "xx", "x" };

        static readonly HashSet<string> NeutralWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "canais", "canal", "filmes", "filme", "films", "film", "cinema", "cine", "peliculas", "movies", "movie", "channels",
            "channel", "chaines", "chaine", "tv", "vod", "series", "serie", "videos", "video", "vip", "hd", "fhd", "uhd", "4k", "sd",
            "24", "7", "24h", "live", "zone", "club", "the", "of", "de", "des", "les",
        };

        /// <summary>
        /// Nom d'une catégorie ou d'un groupe qui annonce des contenus pour adultes (jamais le titre d'un film). Règles
        /// communes à toutes les apps FluxTV : voir « Tests/Fixtures/vecteurs-communs.json ».
        /// </summary>
        public static bool IsAdult(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return false;
            var text = AllowedWords.Replace(Fold(label), " ");
            if (AdultMarks.IsMatch(text)) return true;
            if (Words(text).Any(w => AdultWords.Contains(w) || AdultStarts.Any(a => w.StartsWith(a, StringComparison.Ordinal)))) return true;
            // « Canais Hot », « FR | FILMS X » : le mot seul, préfixe de pays retiré ; « X » tout court ne dit rien
            var words = Words(Fold(StripPrefixes(label)));
            if (!words.All(w => LoneAdultWords.Contains(w) || NeutralWords.Contains(w))) return false;
            return words.Any(w => LoneAdultWords.Contains(w) && (w != "x" || words.Count > 1));
        }

        /// <summary>Mots d'un texte plié : suites de lettres et de chiffres.</summary>
        static List<string> Words(string folded)
        {
            var words = new List<string>();
            int start = -1;
            for (int i = 0; i <= folded.Length; i++)
            {
                if (i < folded.Length && char.IsLetterOrDigit(folded[i]))
                {
                    if (start < 0) start = i;
                }
                else if (start >= 0)
                {
                    words.Add(folded.Substring(start, i - start));
                    start = -1;
                }
            }
            return words;
        }

        // ───────────────────────────── Nettoyage des noms ─────────────────────────────

        /// <summary>
        /// Préfixes de pays, de langue ou de bouquet placés devant les noms par les fournisseurs. Valeur : le pays (code ISO en
        /// capitales), sinon la langue (« en », « ar ») ou la région (« AFR ») ; "" : préfixe retiré qui ne dit rien du pays
        /// (« VIP », « VOD »). Brésil : « BR: GLOBO », « BRASIL | ESPORTES », « PT-BR | … », et les rubriques « CANAIS | … »,
        /// « FILMES | AÇÃO ».
        /// </summary>
        static readonly Dictionary<string, string> Prefixes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FR"] = "FR", ["FRA"] = "FR", ["FRANCE"] = "FR", ["BE"] = "BE", ["BEL"] = "BE", ["CH"] = "CH", ["SUI"] = "CH",
            ["CA"] = "CA", ["QC"] = "CA", ["LU"] = "LU", ["MC"] = "MC", ["UK"] = "GB", ["GB"] = "GB", ["US"] = "US", ["USA"] = "US",
            ["EN"] = "en", ["ENG"] = "en", ["DE"] = "DE", ["GER"] = "DE", ["ES"] = "ES", ["ESP"] = "ES", ["IT"] = "IT", ["ITA"] = "IT",
            ["PT"] = "PT", ["NL"] = "NL", ["AR"] = "ar", ["ARA"] = "ar", ["ARAB"] = "ar", ["ARABIC"] = "ar", ["TR"] = "TR",
            ["AF"] = "AFR", ["AFR"] = "AFR", ["AFRICA"] = "AFR", ["MA"] = "MA", ["DZ"] = "DZ", ["TN"] = "TN", ["PL"] = "PL",
            ["RO"] = "RO", ["RU"] = "RU", ["IN"] = "IN",
            ["VIP"] = "", ["VOD"] = "", ["TV"] = "", ["LIVE"] = "", ["FILM"] = "", ["FILMS"] = "", ["SERIE"] = "", ["SERIES"] = "",
            ["SÉRIES"] = "", ["MULTI"] = "", ["NF"] = "", ["AMZ"] = "", ["DSNP"] = "",
            ["BR"] = "BR", ["BRA"] = "BR", ["BRASIL"] = "BR", ["BRAZIL"] = "BR", [BrazilianPortuguese] = "BR", ["PTBR"] = "BR",
            ["CANAIS"] = "", ["FILMES"] = "",
        };

        /// <summary>Seul préfixe qui contient lui-même un séparateur.</summary>
        const string BrazilianPortuguese = "PT-BR";

        /// <summary>Autres pays (codes ISO à deux lettres) : « SE| SVT1 », « GR: ERT1 ».</summary>
        static readonly HashSet<string> Countries = new HashSet<string>((
            "AD AE AF AG AI AL AM AO AQ AR AS AT AU AW AX AZ BA BB BD BE BF BG BH BI BJ BL BM BN BO BQ BR BS BT BV BW BY BZ " +
            "CA CC CD CF CG CH CI CK CL CM CN CO CR CU CV CW CX CY CZ DE DJ DK DM DO DZ EC EE EG EH ER ES ET FI FJ FK FM FO FR " +
            "GA GB GD GE GF GG GH GI GL GM GN GP GQ GR GS GT GU GW GY HK HM HN HR HT HU ID IE IL IM IN IO IQ IR IS IT JE JM JO JP " +
            "KE KG KH KI KM KN KP KR KW KY KZ LA LB LC LI LK LR LS LT LU LV LY MA MC MD ME MF MG MH MK ML MM MN MO MP MQ MR MS MT " +
            "MU MV MW MX MY MZ NA NC NE NF NG NI NL NO NP NR NU NZ OM PA PE PF PG PH PK PL PM PN PR PS PT PW PY QA RE RO RS RU RW " +
            "SA SB SC SD SE SG SH SI SJ SK SL SM SN SO SR SS ST SV SX SY SZ TC TD TF TG TH TJ TK TL TM TN TO TR TT TV TW TZ " +
            "UA UG UM US UY UZ VA VC VE VG VI VN VU WF WS YE YT ZA ZM ZW").Split(' '), StringComparer.Ordinal);

        /// <summary>« IT: » suivi d'un de ces débuts est le film « It », pas l'Italie (texte plié).</summary>
        static readonly string[] ItSequels =
        {
            "chapter", "chapitre", "capitulo", "capitolo", "kapitel", "welcome to derry", "bienvenue a derry", "bem-vindos a derry",
            "bienvenidos a derry",
        };

        /// <summary>Barres : devant elles, un code de deux lettres est toujours un préfixe (« fr| tf1 »).</summary>
        const string Bars = "|┃│▎⎮︱｜";

        const string Separators = "|:-–—▎┃⎮│»•✦★⭐︱｜/";

        /// <summary>Petits caractères « exposants » utilisés comme étiquettes de qualité.</summary>
        static readonly (string Sup, string Tag)[] Superscripts =
        {
            ("ᵁᴴᴰ", "UHD"), ("ᶠᴴᴰ", "FHD"), ("ᴴᴰᴿ", "HDR"), ("ᴴᴰ", "HD"), ("ˢᴰ", "SD"), ("⁴ᴷ", "4K"), ("ᴴᴱⱽᶜ", "HEVC"), ("ᴿᴬᵂ", "RAW"),
            ("³⁸⁴⁰ᴾ", "4K"), ("¹⁰⁸⁰ᴾ", "FHD"), ("⁷²⁰ᴾ", "HD"), ("⁶⁰ᶠᵖˢ", "60FPS"), ("⁵⁰ᶠᵖˢ", "50FPS"),
        };

        /// <summary>Étiquettes de qualité reconnues comme mots entiers → badge affiché ("" = retirée sans badge).</summary>
        static readonly Dictionary<string, string> QualityTags = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["UHD"] = "4K", ["4K"] = "4K", ["2160P"] = "4K", ["4K+"] = "4K", ["FHD"] = "FHD", ["FULLHD"] = "FHD", ["1080P"] = "FHD",
            ["1080"] = "FHD", ["HD"] = "HD", ["720P"] = "HD", ["HD+"] = "HD", ["SD"] = "SD", ["HEVC"] = "HEVC", ["H265"] = "HEVC",
            ["H.265"] = "HEVC", ["X265"] = "HEVC", ["HDR"] = "HDR", ["HDR10"] = "HDR", ["DV"] = "HDR", ["50FPS"] = "50 i/s",
            ["60FPS"] = "60 i/s", ["RAW"] = "RAW", ["LQ"] = "SD", ["HQ"] = "HD", ["BACKUP"] = "", ["ALT"] = "", ["(BACKUP)"] = "",
        };

        /// <summary>
        /// Étiquettes de langue des films / séries. Brésil : dublado (doublé), legendado (sous-titré), dual (les deux pistes) ;
        /// les formes en deux mots (« Dual Áudio ») ne sont reconnues qu'entre parenthèses ou crochets.
        /// </summary>
        static readonly Dictionary<string, string> LanguageTags = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MULTI"] = "MULTI", ["VOSTFR"] = "VOSTFR", ["VOST"] = "VOSTFR", ["VF"] = "VF", ["VFF"] = "VF", ["VFQ"] = "VFQ",
            ["VO"] = "VO", ["TRUEFRENCH"] = "VF", ["FRENCH"] = "VF", ["SUBFRENCH"] = "VOSTFR",
            ["DUBLADO"] = "DUB", ["DUBLADA"] = "DUB", ["DUB"] = "DUB", ["LEGENDADO"] = "LEG", ["LEGENDADA"] = "LEG", ["LEG"] = "LEG",
            ["DUAL"] = "DUAL", ["DUAL ÁUDIO"] = "DUAL", ["DUAL AUDIO"] = "DUAL",
        };

        /// <summary>Étiquettes de version reconnues aussi à la fin d'un nom de chaîne (« TELECINE ACTION FHD [LEG] »).</summary>
        static readonly HashSet<string> ChannelVersions = new HashSet<string>(StringComparer.Ordinal) { "DUB", "LEG", "DUAL" };

        static readonly string[] QualityOrder = { "4K", "FHD", "HD", "SD" };

        /// <summary>Nom de chaîne nettoyé + badges (qualité, codec).</summary>
        public static (string Name, List<string> Badges) CleanChannel(string raw) => CleanChannel(raw, out _);

        /// <param name="country">Pays annoncé par le préfixe (voir <see cref="Country"/>), ou null.</param>
        public static (string Name, List<string> Badges) CleanChannel(string raw, out string country)
        {
            raw ??= "";
            var badges = new List<string>();
            var s = StripPrefixes(ExpandSuperscripts(raw, badges), false, out country);
            var words = SplitWords(s);
            // Étiquettes de qualité et de version en fin de nom (« TF1 FHD », « M6 HD 50FPS », « TNT FHD [LEG] »)
            while (words.Count > 0)
            {
                var last = words[words.Count - 1];
                var key = last.ToUpperInvariant().Trim('(', ')', '[', ']', '|');
                // Décoration ou tiret laissés au bout (« TF1 - HD ★ ») : retirés pour trouver l'étiquette qui les précède
                if (!last.All(IsSeparator))
                {
                    if (QualityTags.TryGetValue(key, out var tag)) { if (tag.Length > 0) badges.Add(tag); }
                    else if (LanguageTags.TryGetValue(key, out tag) && ChannelVersions.Contains(tag)) badges.Add(tag);
                    else break;
                }
                words.RemoveAt(words.Count - 1);
            }
            var name = TrimSeparators(string.Join(" ", words));
            // Jamais de nom vide (« FHD » tout seul) : le nom d'origine, sans étiquette qui le répète
            return name.Length == 0 ? (raw.Trim(), new List<string>()) : (name, NormalizeBadges(badges));
        }

        /// <summary>Titre de film ou de série nettoyé : année et étiquettes à part.</summary>
        public static (string Name, int? Year, List<string> Badges) CleanTitle(string raw)
        {
            raw ??= "";
            var badges = new List<string>();
            var s = StripPrefixes(ExpandSuperscripts(raw, badges), title: true);
            int? year = null;

            // Étiquettes entre crochets ou parenthèses : [MULTI], (VOSTFR), (2021), [4K]
            s = ReplaceGroups(s, inner =>
            {
                var key = inner.Trim().ToUpperInvariant();
                if (key.Length == 4 && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y >= 1900 && y <= 2100)
                {
                    year ??= y;
                    return "";
                }
                if (QualityTags.TryGetValue(key, out var q)) { if (q.Length > 0) badges.Add(q); return ""; }
                if (LanguageTags.TryGetValue(key, out var l)) { badges.Add(l); return ""; }
                return null;
            });

            var words = SplitWords(s);
            // Étiquettes en fin de titre : « Oppenheimer 4K », « Dune MULTI », « Titre - 2021 », « Duna - Dublado »
            while (words.Count > 0)
            {
                var last = words[words.Count - 1];
                var key = last.ToUpperInvariant();
                if (QualityTags.TryGetValue(key, out var q)) { if (q.Length > 0) badges.Add(q); words.RemoveAt(words.Count - 1); continue; }
                if (LanguageTags.TryGetValue(key, out var l)) { badges.Add(l); words.RemoveAt(words.Count - 1); continue; }
                if ((key == "ÁUDIO" || key == "AUDIO") && words.Count >= 2 && words[words.Count - 2].ToUpperInvariant() == "DUAL")
                {
                    badges.Add("DUAL");
                    words.RemoveRange(words.Count - 2, 2);
                    continue;
                }
                if (words.Count >= 3 && key.Length == 4 && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var y)
                    && y >= 1900 && y <= 2100 && (words[words.Count - 2] == "-" || words[words.Count - 2] == "–"))
                {
                    year ??= y;
                    words.RemoveRange(words.Count - 2, 2);
                    continue;
                }
                if (last == "-" || last == "–" || last == "|") { words.RemoveAt(words.Count - 1); continue; }
                break;
            }
            var name = TrimSeparators(string.Join(" ", words));
            return name.Length == 0 ? (raw.Trim(), null, new List<string>()) : (name, year, NormalizeBadges(badges));
        }

        /// <summary>Nom de catégorie : « FR | SPORTS » → « Sports », « |FR| CINÉMA 4K » → « Cinéma 4K », « FILMES | AÇÃO » → « Ação ».</summary>
        public static string CleanCategory(string raw) => CleanCategory(raw, out _);

        /// <param name="country">Pays annoncé par le préfixe (voir <see cref="Country"/>), ou null.</param>
        public static string CleanCategory(string raw, out string country)
        {
            raw ??= "";
            var s = TrimSeparators(StripPrefixes(ExpandSuperscripts(raw, new List<string>()), false, out country));
            if (s.Length == 0) return raw.Trim();
            return TitleCaseIfShouting(s);
        }

        // ───────────────────────────── Outils internes ─────────────────────────────

        static string ExpandSuperscripts(string s, List<string> badges)
        {
            foreach (var (sup, tag) in Superscripts)
            {
                if (s.IndexOf(sup, StringComparison.Ordinal) < 0) continue;
                s = s.Replace(sup, " ");
                badges.Add(tag);
            }
            return s;
        }

        static bool IsSeparator(char c) => Separators.IndexOf(c) >= 0;

        static string TrimSeparators(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int a = 0, b = s.Length - 1;
            while (a <= b && (char.IsWhiteSpace(s[a]) || IsSeparator(s[a]))) a++;
            while (b >= a && (char.IsWhiteSpace(s[b]) || IsSeparator(s[b]))) b--;
            return a > b ? "" : s.Substring(a, b - a + 1);
        }

        /// <summary>
        /// Retire « FR| », « |FR| », « [FR] », « (FR) », « FR: », « FR - », « FR ▎ » en tête (plusieurs fois), même après
        /// une décoration (« ⭐ BR: GLOBO »). <paramref name="title"/> : titre d'un film ou d'une série, où un code de deux
        /// lettres est plus souvent le début du titre (« PS: I Love You »). Jamais vide.
        /// </summary>
        public static string StripPrefixes(string input, bool title = false) => StripPrefixes(input, title, out _);

        /// <summary>
        /// Pays annoncé par le préfixe d'un nom : « FR| TF1 » → « FR », « |BR| FILMES | AÇÃO » → « BR », « VIP | UK: BBC » →
        /// « GB ». À défaut de pays, la langue en minuscules (« EN| … » → « en », « AR| … » → « ar ») ou la région (« AF| … » →
        /// « AFR »). null : aucun (« TF1 », « VOD - ACTION », « It: Chapter Two » si <paramref name="title"/>).
        /// </summary>
        public static string Country(string raw, bool title = false)
        {
            StripPrefixes(ExpandSuperscripts(raw ?? "", new List<string>()), title, out var country);
            return country;
        }

        static string StripPrefixes(string input, bool title, out string country)
        {
            country = null;
            input ??= "";
            var s = input.Trim();
            for (int pass = 0; pass < 3; pass++)
            {
                var before = s;
                // Décoration en tête (« ⭐ ») : retirée pour trouver le préfixe qui la suit
                s = DropLead(s, false);
                // Formes encadrées : |FR|  [FR]  (FR)  ┃FR┃
                if (s.Length > 0 && "|[(┃│".IndexOf(s[0]) >= 0)
                {
                    char first = s[0];
                    char closing = first == '[' ? ']' : first == '(' ? ')' : first;
                    int end = s.IndexOf(closing, 1);
                    if (end > 0)
                    {
                        var code = s.Substring(1, end - 1).Trim().ToUpperInvariant();
                        if (Prefixes.ContainsKey(code) || (code.Length == 2 && code.All(char.IsLetter)))
                        {
                            country ??= CountryOf(code);
                            s = TrimSeparators(s.Substring(end + 1));
                        }
                    }
                }
                s = DropLead(s, true);
                // Forme libre : FR| …  FR: …  FR - …  FR ▎…
                if (SplitHead(s, out var head, out var rest) && IsPrefix(head, rest, title))
                {
                    country ??= CountryOf(head.ToUpperInvariant());
                    s = TrimSeparators(rest);
                }
                if (s == before) break;
            }
            return s.Length == 0 ? input.Trim() : s;
        }

        /// <summary>
        /// Séparateurs en tête retirés (barres comprises si <paramref name="bars"/> : sinon elles ouvrent peut-être un
        /// « |FR| ») ; un texte fait seulement de séparateurs est rendu tel quel.
        /// </summary>
        static string DropLead(string s, bool bars)
        {
            int lead = 0;
            while (lead < s.Length && (char.IsWhiteSpace(s[lead]) || (IsSeparator(s[lead]) && (bars || "|┃│".IndexOf(s[lead]) < 0)))) lead++;
            return lead < s.Length ? s.Substring(lead) : s;
        }

        /// <summary>« FR| TF1 » → « FR » et « | TF1 » (le séparateur ouvre la suite).</summary>
        static bool SplitHead(string s, out string head, out string rest)
        {
            if (s.StartsWith(BrazilianPortuguese, StringComparison.OrdinalIgnoreCase))
            {
                head = BrazilianPortuguese;
                rest = s.Substring(head.Length).TrimStart();
                if (rest.Length > 0 && IsSeparator(rest[0])) return true;
            }
            int sep = 0;
            while (sep < s.Length && !IsSeparator(s[sep])) sep++;
            head = s.Substring(0, sep).Trim();
            rest = s.Substring(sep);
            return head.Length > 0 && rest.Length > 0;
        }

        /// <summary>
        /// Préfixe de fournisseur, ou début du nom ? Un code de deux lettres devant « : » ou « - » ne compte qu'en capitales
        /// (« It: Chapter Two » reste entier) ; devant une barre, toujours. Les autres pays ISO sont reconnus devant une
        /// barre, et devant « : » sauf dans un titre (« SE: SVT1 », mais « PS: I Love You »).
        /// </summary>
        static bool IsPrefix(string head, string rest, bool title)
        {
            if (head.Length > 8) return false;
            var code = head.ToUpperInvariant();
            if (head.Length != 2 || !head.All(char.IsLetter)) return Prefixes.ContainsKey(code);
            var bar = Bars.IndexOf(rest[0]) >= 0;
            if (!bar)
            {
                if (head != code) return false;
                if (title && code == "IT")
                {
                    var next = Fold(TrimSeparators(rest));
                    if (ItSequels.Any(w => next.StartsWith(w, StringComparison.Ordinal))) return false;
                }
            }
            return Prefixes.ContainsKey(code) || (Countries.Contains(code) && (bar || (rest[0] == ':' && !title)));
        }

        /// <summary>Pays d'un code de préfixe (en capitales), ou null (« VIP », « [SD] » : une qualité, pas le Soudan).</summary>
        static string CountryOf(string code) =>
            Prefixes.TryGetValue(code, out var country) ? (country.Length > 0 ? country : null)
            // Un seul exemplaire du code pour toutes les chaînes du pays
            : Countries.Contains(code) && !QualityTags.ContainsKey(code) ? string.Intern(code) : null;

        static List<string> SplitWords(string s) =>
            s.Split(new[] { ' ', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        /// <summary>Remplace chaque groupe [..] ou (..) par le résultat de transform (null = laisser tel quel).</summary>
        static string ReplaceGroups(string s, Func<string, string> transform)
        {
            var sb = new StringBuilder(s.Length);
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '[' || c == '(')
                {
                    char closing = c == '[' ? ']' : ')';
                    int end = s.IndexOf(closing, i + 1);
                    if (end > i)
                    {
                        var inner = s.Substring(i + 1, end - i - 1);
                        var replacement = transform(inner);
                        if (replacement != null) sb.Append(replacement.Length == 0 ? " " : replacement);
                        else sb.Append(s, i, end - i + 1);
                        i = end + 1;
                        continue;
                    }
                }
                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        static List<string> NormalizeBadges(List<string> badges)
        {
            var seen = new HashSet<string>();
            var output = new List<string>();
            // Une seule qualité principale (la meilleure), puis les autres étiquettes
            var best = QualityOrder.FirstOrDefault(badges.Contains);
            if (best != null)
            {
                output.Add(best);
                foreach (var q in QualityOrder) seen.Add(q);
            }
            foreach (var b in badges)
                if (seen.Add(b)) output.Add(b);
            return output;
        }

        /// <summary>Petits mots en minuscules dans un nom refait (français, puis portugais : « Canais do Brasil »).</summary>
        static readonly HashSet<string> SmallWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "ET", "DE", "DU", "DES", "LA", "LE", "LES", "EN", "À", "A", "AU", "AUX", "&",
            "E", "O", "OS", "DA", "DAS", "DO", "DOS", "EM", "NA", "NAS", "NO", "NOS", "COM", "PARA",
        };

        /// <summary>
        /// « SPORTS » → « Sports », « CINÉMA ET SÉRIES » → « Cinéma et Séries » ; les noms en casse
        /// mixte (« Canal+ ») et les sigles courts (« TNT ») restent tels quels.
        /// </summary>
        static string TitleCaseIfShouting(string s)
        {
            if (s.Count(char.IsLetter) <= 3 || s != s.ToUpperInvariant()) return s;
            var words = SplitWords(s);
            for (int i = 0; i < words.Count; i++)
            {
                var w = words[i];
                if (w.Length <= 3 && w.Any(char.IsDigit)) continue;
                if (SmallWords.Contains(w.ToUpperInvariant())) { words[i] = i == 0 ? Capitalize(w) : w.ToLowerInvariant(); continue; }
                // Mot court tout en capitales : probablement un sigle (TNT, RMC, XXX)
                if (w.Length <= 3 && w.All(char.IsLetter)) continue;
                words[i] = Capitalize(w);
            }
            return string.Join(" ", words);
        }

        public static string Capitalize(string w) =>
            string.IsNullOrEmpty(w) ? w : char.ToUpperInvariant(w[0]) + w.Substring(1).ToLowerInvariant();
    }

    /// <summary>Durées, heures et dates lisibles, dans la langue de l'app (voir <see cref="Tr"/>).</summary>
    public static class Format
    {
        /// <summary>« 1 h 58 », « 42 min » ; en anglais « 1h 58 ».</summary>
        public static string Duration(double seconds)
        {
            int s = (int)Math.Max(0, Math.Min(seconds, int.MaxValue));
            int h = s / 3600, m = s % 3600 / 60;
            return h > 0 ? h + Tr.T(" h ", "h ") + m.ToString("00", CultureInfo.InvariantCulture) : m + " min";
        }

        /// <summary>Bouton de reprise : « Reprendre à 42 min », ou « Reprendre » avant la première minute.</summary>
        public static string Resume(double seconds) => seconds < 60 ? Tr.T("Reprendre", "Resume") : Tr.T("Reprendre à ", "Resume at ") + Duration(seconds);

        /// <summary>Horloge « 1:02:03 » / « 12:34 ».</summary>
        public static string Clock(double seconds)
        {
            int s = (int)Math.Max(0, double.IsNaN(seconds) || double.IsInfinity(seconds) ? 0 : Math.Min(seconds, int.MaxValue));
            int h = s / 3600, m = s % 3600 / 60, sec = s % 60;
            return h > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", h, m, sec)
                : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", m, sec);
        }

        /// <summary>« 20:05 » ; en anglais selon l'horloge de l'appareil : « 8:05 PM » ou « 20:05 ».</summary>
        public static string Hour(DateTimeOffset d) => d.ToLocalTime().ToString(Tr.English && !Tr.Clock24 ? "h:mm tt" : "HH:mm", Tr.Culture);

        /// <summary>Temps restant : « Reste 42 min » ; en anglais « 42 min left » ; en portugais « Faltam 42 min ».</summary>
        public static string Remaining(double seconds)
        {
            var d = Duration(seconds);
            return Tr.T("Reste " + d, d + " left", (d == "1 min" ? "Falta " : "Faltam ") + d);
        }

        /// <summary>
        /// Nombre et nom accordé : « 1 chaîne », « 2 chaînes » ; en anglais « 1 channel », « 0 channels » ; en
        /// portugais « 1 canal », « 0 canais » (le français garde le singulier pour 0 et 1, l'anglais et le portugais
        /// seulement pour 1).
        /// </summary>
        public static string Count(int n, string frOne, string frMany, string enOne, string enMany, string ptOne, string ptMany) =>
            n + " " + (Tr.English ? (n == 1 ? enOne : enMany) : Tr.Portuguese ? (n == 1 ? ptOne : ptMany) : (n > 1 ? frMany : frOne));

        /// <summary>« Jeudi 2 octobre 2025 » ; en anglais « Thursday, October 2, 2025 » ; en portugais
        /// « Quinta-feira, 2 de outubro de 2025 ».</summary>
        public static string Day(DateTimeOffset d) => Capitalize(d.ToLocalTime().ToString(Tr.T("dddd d MMMM yyyy", "dddd, MMMM d, yyyy"), Tr.Culture));

        /// <summary>« Jeudi 2 octobre » ; en anglais « Thursday, October 2 » ; en portugais « Quinta-feira, 2 de outubro ».</summary>
        public static string WeekDay(DateTimeOffset d) => Capitalize(d.ToLocalTime().ToString(Tr.T("dddd d MMMM", "dddd, MMMM d"), Tr.Culture));

        /// <summary>« 2 octobre 2025 » ; en anglais « October 2, 2025 » ; en portugais « 2 de outubro de 2025 ».</summary>
        public static string Date(DateTimeOffset d) => d.ToLocalTime().ToString(Tr.T("d MMMM yyyy", "MMMM d, yyyy"), Tr.Culture);

        static string Capitalize(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0], Tr.Culture) + s.Substring(1);

        public static string Rating(double r) => "★ " + r.ToString("0.0", Tr.Culture);
    }

    /// <summary>
    /// Pertinence d'un nom pour une recherche, sur des textes pliés comme par <see cref="TextTools.Fold"/> (accents,
    /// majuscules et espaces ignorés) : d'abord les noms égaux, puis ceux qui commencent par la recherche, puis ceux
    /// dont un mot commence par elle, enfin ceux qui la contiennent, ou qui contiennent tous ses mots dans n'importe
    /// quel ordre (tout ce que trouvait la recherche d'avant reste trouvé).
    /// </summary>
    public static class SearchRank
    {
        public const int Equal = 0, StartsWith = 1, WordStartsWith = 2, Contains = 3, Absent = -1;

        /// <summary>0 = égal, 1 = commence par, 2 = un mot commence par, 3 = contient, -1 = absent (ou recherche vide).</summary>
        public static int Of(string name, string query) => Rank(Key(name), Key(query));

        /// <summary>
        /// Les <paramref name="max"/> meilleurs résultats : triés par rang puis par longueur du nom (le plus court
        /// d'abord), l'ordre d'origine départageant les autres. <paramref name="total"/> : nombre de résultats avant
        /// la coupe (« 60+ »).
        /// </summary>
        public static List<T> Top<T>(IEnumerable<T> items, Func<T, string> name, string query, int max, out int total)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            total = 0;
            var q = Key(query);
            if (items == null || q.Length == 0) return new List<T>();
            var found = new List<(int Rank, int Length, int Index, T Item)>();
            int index = 0;
            foreach (var item in items)
            {
                var n = Key(name(item));
                int rank = Rank(n, q);
                if (rank >= 0) found.Add((rank, n.Length, index, item));
                index++;
            }
            total = found.Count;
            found.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank)
                                 : a.Length != b.Length ? a.Length.CompareTo(b.Length)
                                 : a.Index.CompareTo(b.Index));
            int take = Math.Max(0, Math.Min(max, found.Count));
            var top = new List<T>(take);
            for (int i = 0; i < take; i++) top.Add(found[i].Item);
            return top;
        }

        static int Rank(string n, string q)
        {
            if (q.Length == 0 || n.Length == 0) return Absent;
            if (n == q) return Equal;
            if (n.StartsWith(q, StringComparison.Ordinal)) return StartsWith;
            int at = n.IndexOf(q, StringComparison.Ordinal);
            if (at > 0)
            {
                // La recherche au début d'un mot (« man » dans « Spider-Man », « odyssee » dans « L'Odyssée »)
                for (int i = at; i > 0; i = i + 1 < n.Length ? n.IndexOf(q, i + 1, StringComparison.Ordinal) : -1)
                    if (!char.IsLetterOrDigit(n[i - 1])) return WordStartsWith;
                return Contains;
            }
            // Plusieurs mots, dans n'importe quel ordre
            if (q.IndexOf(' ') < 0) return Absent;
            foreach (var word in q.Split(' '))
                if (n.IndexOf(word, StringComparison.Ordinal) < 0) return Absent;
            return Contains;
        }

        /// <summary>Texte plié, espaces simplifiés ; un texte déjà plié en ASCII est rendu tel quel (rien à refaire).</summary>
        static string Key(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            bool ascii = true, clean = true;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 0x80)
                {
                    ascii = false;
                    break;
                }
                if ((c >= 'A' && c <= 'Z') || c == 0x7F || (c <= ' ' && (c != ' ' || i == 0 || i == s.Length - 1 || s[i - 1] == ' ')))
                    clean = false;
            }
            if (ascii && clean) return s;
            var folded = ascii ? s.ToLowerInvariant() : TextTools.Fold(s);
            var sb = new StringBuilder(folded.Length);
            bool space = false;
            foreach (var c in folded)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    space = sb.Length > 0;
                    continue;
                }
                if (space)
                {
                    sb.Append(' ');
                    space = false;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
