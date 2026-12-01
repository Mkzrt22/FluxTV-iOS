using System;
using System.Collections.Generic;

namespace FluxTV.Core
{
    /// <summary>
    /// Noms des langues des pistes audio et des sous-titres, dans la langue de l'app (voir <see cref="Tr"/>) : codes
    /// ISO 639-1 (« fr ») et 639-2 (« fre », « fra »), en majuscules ou non, avec ou sans région (« fr-CA » →
    /// « Français (Canada) »). Un nom déjà écrit en entier (« French », « Français ») est aussi reconnu.
    /// </summary>
    public static class Languages
    {
        static readonly Dictionary<string, (string Fr, string En)> Names = BuildNames();
        static readonly Dictionary<string, (string Fr, string En)> Regions = BuildRegions();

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
                return Names.TryGetValue(TextTools.Fold(code.Trim()), out n) ? Tr.T(n.Fr, n.En) : null;
            }
            var name = Tr.T(n.Fr, n.En);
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
            return Regions.TryGetValue(p, out var r) ? Tr.T(r.Fr, r.En) : null;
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

        static Dictionary<string, (string Fr, string En)> BuildNames()
        {
            var d = new Dictionary<string, (string Fr, string En)>(StringComparer.Ordinal);
            void Add(string codes, string fr, string en)
            {
                foreach (var c in codes.Split(' ')) d[c] = (fr, en);
                // Nom écrit en entier (« french », « francais »)
                d[TextTools.Fold(fr)] = (fr, en);
                d[TextTools.Fold(en)] = (fr, en);
            }
            Add("fr fre fra", "Français", "French");
            Add("en eng", "Anglais", "English");
            Add("es spa", "Espagnol", "Spanish");
            Add("de ger deu", "Allemand", "German");
            Add("it ita", "Italien", "Italian");
            Add("pt por", "Portugais", "Portuguese");
            Add("nl dut nld", "Néerlandais", "Dutch");
            Add("ar ara", "Arabe", "Arabic");
            Add("tr tur", "Turc", "Turkish");
            Add("ru rus", "Russe", "Russian");
            Add("pl pol", "Polonais", "Polish");
            Add("ja jpn", "Japonais", "Japanese");
            Add("zh chi zho", "Chinois", "Chinese");
            Add("cmn", "Mandarin", "Mandarin");
            Add("yue", "Cantonais", "Cantonese");
            Add("ko kor", "Coréen", "Korean");
            Add("hi hin", "Hindi", "Hindi");
            Add("sv swe", "Suédois", "Swedish");
            Add("da dan", "Danois", "Danish");
            Add("no nor nb nob nn nno", "Norvégien", "Norwegian");
            Add("fi fin", "Finnois", "Finnish");
            Add("el gre ell", "Grec", "Greek");
            Add("he heb iw", "Hébreu", "Hebrew");
            Add("ro rum ron", "Roumain", "Romanian");
            Add("hu hun", "Hongrois", "Hungarian");
            Add("cs cze ces", "Tchèque", "Czech");
            Add("sk slo slk", "Slovaque", "Slovak");
            Add("bg bul", "Bulgare", "Bulgarian");
            Add("hr hrv", "Croate", "Croatian");
            Add("sr srp", "Serbe", "Serbian");
            Add("bs bos", "Bosnien", "Bosnian");
            Add("sl slv", "Slovène", "Slovenian");
            Add("mk mac mkd", "Macédonien", "Macedonian");
            Add("sq alb sqi", "Albanais", "Albanian");
            Add("uk ukr", "Ukrainien", "Ukrainian");
            Add("be bel", "Biélorusse", "Belarusian");
            Add("lt lit", "Lituanien", "Lithuanian");
            Add("lv lav", "Letton", "Latvian");
            Add("et est", "Estonien", "Estonian");
            Add("is ice isl", "Islandais", "Icelandic");
            Add("ga gle", "Irlandais", "Irish");
            Add("cy wel cym", "Gallois", "Welsh");
            Add("ca cat", "Catalan", "Catalan");
            Add("eu baq eus", "Basque", "Basque");
            Add("gl glg", "Galicien", "Galician");
            Add("br bre", "Breton", "Breton");
            Add("co cos", "Corse", "Corsican");
            Add("oc oci", "Occitan", "Occitan");
            Add("lb ltz", "Luxembourgeois", "Luxembourgish");
            Add("mt mlt", "Maltais", "Maltese");
            Add("vi vie", "Vietnamien", "Vietnamese");
            Add("th tha", "Thaï", "Thai");
            Add("id ind in", "Indonésien", "Indonesian");
            Add("ms may msa", "Malais", "Malay");
            Add("tl tgl", "Tagalog", "Tagalog");
            Add("fil", "Filipino", "Filipino");
            Add("fa per fas", "Persan", "Persian");
            Add("ur urd", "Ourdou", "Urdu");
            Add("bn ben", "Bengali", "Bengali");
            Add("pa pan", "Pendjabi", "Punjabi");
            Add("ta tam", "Tamoul", "Tamil");
            Add("te tel", "Télougou", "Telugu");
            Add("ml mal", "Malayalam", "Malayalam");
            Add("kn kan", "Kannada", "Kannada");
            Add("mr mar", "Marathi", "Marathi");
            Add("gu guj", "Gujarati", "Gujarati");
            Add("si sin", "Cingalais", "Sinhala");
            Add("ne nep", "Népalais", "Nepali");
            Add("ku kur", "Kurde", "Kurdish");
            Add("hy arm hye", "Arménien", "Armenian");
            Add("ka geo kat", "Géorgien", "Georgian");
            Add("az aze", "Azéri", "Azerbaijani");
            Add("kk kaz", "Kazakh", "Kazakh");
            Add("uz uzb", "Ouzbek", "Uzbek");
            Add("mn mon", "Mongol", "Mongolian");
            Add("km khm", "Khmer", "Khmer");
            Add("lo lao", "Lao", "Lao");
            Add("my bur mya", "Birman", "Burmese");
            Add("am amh", "Amharique", "Amharic");
            Add("sw swa", "Swahili", "Swahili");
            Add("af afr", "Afrikaans", "Afrikaans");
            Add("zu zul", "Zoulou", "Zulu");
            Add("so som", "Somali", "Somali");
            Add("ha hau", "Haoussa", "Hausa");
            Add("yo yor", "Yoruba", "Yoruba");
            Add("wo wol", "Wolof", "Wolof");
            Add("ber tzm", "Berbère", "Berber");
            Add("kab", "Kabyle", "Kabyle");
            Add("ps pus", "Pachto", "Pashto");
            Add("yi yid ji", "Yiddish", "Yiddish");
            Add("la lat", "Latin", "Latin");
            Add("eo epo", "Espéranto", "Esperanto");
            Add("mul", "Plusieurs langues", "Multiple languages");
            // Codes des télévisions françaises : version originale, audiodescription
            Add("qaa", "Version originale", "Original version");
            Add("qad", "Audiodescription", "Audio description");
            return d;
        }

        static Dictionary<string, (string Fr, string En)> BuildRegions() => new Dictionary<string, (string Fr, string En)>(StringComparer.Ordinal)
        {
            ["CA"] = ("Canada", "Canada"),
            ["FR"] = ("France", "France"),
            ["BE"] = ("Belgique", "Belgium"),
            ["CH"] = ("Suisse", "Switzerland"),
            ["LU"] = ("Luxembourg", "Luxembourg"),
            ["MC"] = ("Monaco", "Monaco"),
            ["US"] = ("États-Unis", "United States"),
            ["GB"] = ("Royaume-Uni", "United Kingdom"),
            ["UK"] = ("Royaume-Uni", "United Kingdom"),
            ["IE"] = ("Irlande", "Ireland"),
            ["AU"] = ("Australie", "Australia"),
            ["NZ"] = ("Nouvelle-Zélande", "New Zealand"),
            ["IN"] = ("Inde", "India"),
            ["ZA"] = ("Afrique du Sud", "South Africa"),
            ["ES"] = ("Espagne", "Spain"),
            ["MX"] = ("Mexique", "Mexico"),
            ["AR"] = ("Argentine", "Argentina"),
            ["CO"] = ("Colombie", "Colombia"),
            ["CL"] = ("Chili", "Chile"),
            ["419"] = ("Amérique latine", "Latin America"),
            ["BR"] = ("Brésil", "Brazil"),
            ["PT"] = ("Portugal", "Portugal"),
            ["DE"] = ("Allemagne", "Germany"),
            ["AT"] = ("Autriche", "Austria"),
            ["IT"] = ("Italie", "Italy"),
            ["NL"] = ("Pays-Bas", "Netherlands"),
            ["MA"] = ("Maroc", "Morocco"),
            ["DZ"] = ("Algérie", "Algeria"),
            ["TN"] = ("Tunisie", "Tunisia"),
            ["EG"] = ("Égypte", "Egypt"),
            ["LB"] = ("Liban", "Lebanon"),
            ["SA"] = ("Arabie saoudite", "Saudi Arabia"),
            ["HK"] = ("Hong Kong", "Hong Kong"),
            ["MO"] = ("Macao", "Macao"),
            ["SG"] = ("Singapour", "Singapore"),
        };
    }
}
