using System;
using System.Collections.Generic;

namespace FluxTV.Core
{
    /// <summary>
    /// Noms des langues des pistes audio et des sous-titres, dans la langue de l'app (voir <see cref="Tr"/>) : codes
    /// ISO 639-1 (« fr ») et 639-2 (« fre », « fra »), en majuscules ou non, avec ou sans région (« fr-CA » →
    /// « Français (Canada) »). Un nom déjà écrit en entier (« French », « Français », « Francês ») est aussi reconnu.
    /// </summary>
    public static class Languages
    {
        static readonly Dictionary<string, (string Fr, string En, string Pt)> Names = BuildNames();
        static readonly Dictionary<string, (string Fr, string En, string Pt)> Regions = BuildRegions();

        /// <summary>Nom de la langue (« Français », « Anglais (États-Unis) ») ; null si le code est vide ou inconnu.</summary>
        public static string Name(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;
            var parts = Split(code);
            if (parts.Count == 0) return null;
            var lang = parts[0].ToLowerInvariant();
            if (!Names.TryGetValue(lang, out var n))
            {
                // Nom écrit en entier, dans l'une ou l'autre langue
                return Names.TryGetValue(TextTools.Fold(code.Trim()), out n) ? Tr.T(n.Fr, n.En, n.Pt) : null;
            }
            var name = Tr.T(n.Fr, n.En, n.Pt);
            for (int i = 1; i < parts.Count; i++)
            {
                var extra = Qualifier(lang, n.Fr, parts[i]);
                if (extra != null) return name + " (" + extra + ")";
            }
            return name;
        }

        /// <summary>Précision entre parenthèses (région ou écriture), seulement si elle est simple et utile.</summary>
        static string Qualifier(string lang, string languageFr, string part)
        {
            var p = part.ToUpperInvariant();
            if (lang == "zh" || lang == "chi" || lang == "zho")
            {
                if (p == "HANS" || p == "CN" || p == "SG") return Tr.T("simplifié", "Simplified");
                if (p == "HANT" || p == "TW") return Tr.T("traditionnel", "Traditional");
            }
            if (p.Length == 4 && char.IsLetter(p[0]))
            {
                if (p == "LATN") return Tr.T("latin", "Latin");
                if (p == "CYRL") return Tr.T("cyrillique", "Cyrillic");
                return null;
            }
            // Région du pays de la langue (« fr-FR », « fra-FR », « de-DE ») : rien à préciser
            if (p.Length == 2 && Names.TryGetValue(p.ToLowerInvariant(), out var same) && same.Fr == languageFr) return null;
            return Regions.TryGetValue(p, out var r) ? Tr.T(r.Fr, r.En, r.Pt) : null;
        }

        /// <summary>« fr-CA », « fr_ca », « FRE » → morceaux faits de lettres et de chiffres.</summary>
        static List<string> Split(string code)
        {
            var parts = new List<string>();
            int start = -1;
            for (int i = 0; i <= code.Length; i++)
            {
                bool inside = i < code.Length && char.IsLetterOrDigit(code[i]);
                if (inside && start < 0) start = i;
                else if (!inside && start >= 0)
                {
                    parts.Add(code.Substring(start, i - start));
                    start = -1;
                }
            }
            return parts;
        }

        static Dictionary<string, (string Fr, string En, string Pt)> BuildNames()
        {
            var d = new Dictionary<string, (string Fr, string En, string Pt)>(StringComparer.Ordinal);
            void Add(string codes, string fr, string en, string pt)
            {
                foreach (var c in codes.Split(' ')) d[c] = (fr, en, pt);
                // Nom écrit en entier (« french », « francais », « portugues »)
                d[TextTools.Fold(fr)] = (fr, en, pt);
                d[TextTools.Fold(en)] = (fr, en, pt);
                d[TextTools.Fold(pt)] = (fr, en, pt);
            }
            Add("fr fre fra", "Français", "French", "Francês");
            Add("en eng", "Anglais", "English", "Inglês");
            Add("es spa", "Espagnol", "Spanish", "Espanhol");
            Add("de ger deu", "Allemand", "German", "Alemão");
            Add("it ita", "Italien", "Italian", "Italiano");
            Add("pt por", "Portugais", "Portuguese", "Português");
            Add("nl dut nld", "Néerlandais", "Dutch", "Holandês");
            Add("ar ara", "Arabe", "Arabic", "Árabe");
            Add("tr tur", "Turc", "Turkish", "Turco");
            Add("ru rus", "Russe", "Russian", "Russo");
            Add("pl pol", "Polonais", "Polish", "Polonês");
            Add("ja jpn", "Japonais", "Japanese", "Japonês");
            Add("zh chi zho", "Chinois", "Chinese", "Chinês");
            Add("cmn", "Mandarin", "Mandarin", "Mandarim");
            Add("yue", "Cantonais", "Cantonese", "Cantonês");
            Add("ko kor", "Coréen", "Korean", "Coreano");
            Add("hi hin", "Hindi", "Hindi", "Hindi");
            Add("sv swe", "Suédois", "Swedish", "Sueco");
            Add("da dan", "Danois", "Danish", "Dinamarquês");
            Add("no nor nb nob nn nno", "Norvégien", "Norwegian", "Norueguês");
            Add("fi fin", "Finnois", "Finnish", "Finlandês");
            Add("el gre ell", "Grec", "Greek", "Grego");
            Add("he heb iw", "Hébreu", "Hebrew", "Hebraico");
            Add("ro rum ron", "Roumain", "Romanian", "Romeno");
            Add("hu hun", "Hongrois", "Hungarian", "Húngaro");
            Add("cs cze ces", "Tchèque", "Czech", "Tcheco");
            Add("sk slo slk", "Slovaque", "Slovak", "Eslovaco");
            Add("bg bul", "Bulgare", "Bulgarian", "Búlgaro");
            Add("hr hrv", "Croate", "Croatian", "Croata");
            Add("sr srp", "Serbe", "Serbian", "Sérvio");
            Add("bs bos", "Bosnien", "Bosnian", "Bósnio");
            Add("sl slv", "Slovène", "Slovenian", "Esloveno");
            Add("mk mac mkd", "Macédonien", "Macedonian", "Macedônio");
            Add("sq alb sqi", "Albanais", "Albanian", "Albanês");
            Add("uk ukr", "Ukrainien", "Ukrainian", "Ucraniano");
            Add("be bel", "Biélorusse", "Belarusian", "Bielorrusso");
            Add("lt lit", "Lituanien", "Lithuanian", "Lituano");
            Add("lv lav", "Letton", "Latvian", "Letão");
            Add("et est", "Estonien", "Estonian", "Estoniano");
            Add("is ice isl", "Islandais", "Icelandic", "Islandês");
            Add("ga gle", "Irlandais", "Irish", "Irlandês");
            Add("cy wel cym", "Gallois", "Welsh", "Galês");
            Add("ca cat", "Catalan", "Catalan", "Catalão");
            Add("eu baq eus", "Basque", "Basque", "Basco");
            Add("gl glg", "Galicien", "Galician", "Galego");
            Add("br bre", "Breton", "Breton", "Bretão");
            Add("co cos", "Corse", "Corsican", "Corso");
            Add("oc oci", "Occitan", "Occitan", "Occitano");
            Add("lb ltz", "Luxembourgeois", "Luxembourgish", "Luxemburguês");
            Add("mt mlt", "Maltais", "Maltese", "Maltês");
            Add("vi vie", "Vietnamien", "Vietnamese", "Vietnamita");
            Add("th tha", "Thaï", "Thai", "Tailandês");
            Add("id ind in", "Indonésien", "Indonesian", "Indonésio");
            Add("ms may msa", "Malais", "Malay", "Malaio");
            Add("tl tgl", "Tagalog", "Tagalog", "Tagalo");
            Add("fil", "Filipino", "Filipino", "Filipino");
            Add("fa per fas", "Persan", "Persian", "Persa");
            Add("ur urd", "Ourdou", "Urdu", "Urdu");
            Add("bn ben", "Bengali", "Bengali", "Bengali");
            Add("pa pan", "Pendjabi", "Punjabi", "Punjabi");
            Add("ta tam", "Tamoul", "Tamil", "Tâmil");
            Add("te tel", "Télougou", "Telugu", "Télugo");
            Add("ml mal", "Malayalam", "Malayalam", "Malaiala");
            Add("kn kan", "Kannada", "Kannada", "Canarês");
            Add("mr mar", "Marathi", "Marathi", "Marati");
            Add("gu guj", "Gujarati", "Gujarati", "Guzerate");
            Add("si sin", "Cingalais", "Sinhala", "Cingalês");
            Add("ne nep", "Népalais", "Nepali", "Nepalês");
            Add("ku kur", "Kurde", "Kurdish", "Curdo");
            Add("hy arm hye", "Arménien", "Armenian", "Armênio");
            Add("ka geo kat", "Géorgien", "Georgian", "Georgiano");
            Add("az aze", "Azéri", "Azerbaijani", "Azerbaijano");
            Add("kk kaz", "Kazakh", "Kazakh", "Cazaque");
            Add("uz uzb", "Ouzbek", "Uzbek", "Uzbeque");
            Add("mn mon", "Mongol", "Mongolian", "Mongol");
            Add("km khm", "Khmer", "Khmer", "Khmer");
            Add("lo lao", "Lao", "Lao", "Laosiano");
            Add("my bur mya", "Birman", "Burmese", "Birmanês");
            Add("am amh", "Amharique", "Amharic", "Amárico");
            Add("sw swa", "Swahili", "Swahili", "Suaíli");
            Add("af afr", "Afrikaans", "Afrikaans", "Africâner");
            Add("zu zul", "Zoulou", "Zulu", "Zulu");
            Add("so som", "Somali", "Somali", "Somali");
            Add("ha hau", "Haoussa", "Hausa", "Hauçá");
            Add("yo yor", "Yoruba", "Yoruba", "Iorubá");
            Add("wo wol", "Wolof", "Wolof", "Uolofe");
            Add("ber tzm", "Berbère", "Berber", "Berbere");
            Add("kab", "Kabyle", "Kabyle", "Cabila");
            Add("ps pus", "Pachto", "Pashto", "Pashto");
            Add("yi yid ji", "Yiddish", "Yiddish", "Iídiche");
            Add("la lat", "Latin", "Latin", "Latim");
            Add("eo epo", "Espéranto", "Esperanto", "Esperanto");
            Add("mul", "Plusieurs langues", "Multiple languages", "Vários idiomas");
            // Codes des télévisions françaises : version originale, audiodescription
            Add("qaa", "Version originale", "Original version", "Versão original");
            Add("qad", "Audiodescription", "Audio description", "Audiodescrição");
            return d;
        }

        static Dictionary<string, (string Fr, string En, string Pt)> BuildRegions() => new Dictionary<string, (string Fr, string En, string Pt)>(StringComparer.Ordinal)
        {
            ["CA"] = ("Canada", "Canada", "Canadá"),
            ["FR"] = ("France", "France", "França"),
            ["BE"] = ("Belgique", "Belgium", "Bélgica"),
            ["CH"] = ("Suisse", "Switzerland", "Suíça"),
            ["LU"] = ("Luxembourg", "Luxembourg", "Luxemburgo"),
            ["MC"] = ("Monaco", "Monaco", "Mônaco"),
            ["US"] = ("États-Unis", "United States", "Estados Unidos"),
            ["GB"] = ("Royaume-Uni", "United Kingdom", "Reino Unido"),
            ["UK"] = ("Royaume-Uni", "United Kingdom", "Reino Unido"),
            ["IE"] = ("Irlande", "Ireland", "Irlanda"),
            ["AU"] = ("Australie", "Australia", "Austrália"),
            ["NZ"] = ("Nouvelle-Zélande", "New Zealand", "Nova Zelândia"),
            ["IN"] = ("Inde", "India", "Índia"),
            ["ZA"] = ("Afrique du Sud", "South Africa", "África do Sul"),
            ["ES"] = ("Espagne", "Spain", "Espanha"),
            ["MX"] = ("Mexique", "Mexico", "México"),
            ["AR"] = ("Argentine", "Argentina", "Argentina"),
            ["CO"] = ("Colombie", "Colombia", "Colômbia"),
            ["CL"] = ("Chili", "Chile", "Chile"),
            ["419"] = ("Amérique latine", "Latin America", "América Latina"),
            ["BR"] = ("Brésil", "Brazil", "Brasil"),
            ["PT"] = ("Portugal", "Portugal", "Portugal"),
            ["DE"] = ("Allemagne", "Germany", "Alemanha"),
            ["AT"] = ("Autriche", "Austria", "Áustria"),
            ["IT"] = ("Italie", "Italy", "Itália"),
            ["NL"] = ("Pays-Bas", "Netherlands", "Países Baixos"),
            ["MA"] = ("Maroc", "Morocco", "Marrocos"),
            ["DZ"] = ("Algérie", "Algeria", "Argélia"),
            ["TN"] = ("Tunisie", "Tunisia", "Tunísia"),
            ["EG"] = ("Égypte", "Egypt", "Egito"),
            ["LB"] = ("Liban", "Lebanon", "Líbano"),
            ["SA"] = ("Arabie saoudite", "Saudi Arabia", "Arábia Saudita"),
            ["HK"] = ("Hong Kong", "Hong Kong", "Hong Kong"),
            ["MO"] = ("Macao", "Macao", "Macau"),
            ["SG"] = ("Singapour", "Singapore", "Singapura"),
        };
    }
}
