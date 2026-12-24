import Foundation

/**
 Langues des pistes audio et des sous-titres : codes ISO 639-1 (« fr ») et 639-2 (« fre », « fra »), avec ou sans région
 (« fr-CA » → « Français (Canada) »), ou nom écrit en entier (« French », « Français », « Francês »).
 */
enum Languages {
    /// Codes de chaque langue (le premier sert à comparer), puis son nom en français, en anglais et en portugais.
    private static let all: [(codes: String, fr: String, en: String, pt: String)] = [
        ("fr fre fra", "Français", "French", "Francês"),
        ("en eng", "Anglais", "English", "Inglês"),
        ("es spa", "Espagnol", "Spanish", "Espanhol"),
        ("de ger deu", "Allemand", "German", "Alemão"),
        ("it ita", "Italien", "Italian", "Italiano"),
        ("pt por", "Portugais", "Portuguese", "Português"),
        ("nl dut nld", "Néerlandais", "Dutch", "Holandês"),
        ("ar ara", "Arabe", "Arabic", "Árabe"),
        ("tr tur", "Turc", "Turkish", "Turco"),
        ("ru rus", "Russe", "Russian", "Russo"),
        ("pl pol", "Polonais", "Polish", "Polonês"),
        ("ja jpn", "Japonais", "Japanese", "Japonês"),
        ("zh chi zho", "Chinois", "Chinese", "Chinês"),
        ("cmn", "Mandarin", "Mandarin", "Mandarim"),
        ("yue", "Cantonais", "Cantonese", "Cantonês"),
        ("ko kor", "Coréen", "Korean", "Coreano"),
        ("hi hin", "Hindi", "Hindi", "Hindi"),
        ("sv swe", "Suédois", "Swedish", "Sueco"),
        ("da dan", "Danois", "Danish", "Dinamarquês"),
        ("no nor nb nob nn nno", "Norvégien", "Norwegian", "Norueguês"),
        ("fi fin", "Finnois", "Finnish", "Finlandês"),
        ("el gre ell", "Grec", "Greek", "Grego"),
        ("he heb iw", "Hébreu", "Hebrew", "Hebraico"),
        ("ro rum ron", "Roumain", "Romanian", "Romeno"),
        ("hu hun", "Hongrois", "Hungarian", "Húngaro"),
        ("cs cze ces", "Tchèque", "Czech", "Tcheco"),
        ("sk slo slk", "Slovaque", "Slovak", "Eslovaco"),
        ("bg bul", "Bulgare", "Bulgarian", "Búlgaro"),
        ("hr hrv", "Croate", "Croatian", "Croata"),
        ("sr srp", "Serbe", "Serbian", "Sérvio"),
        ("bs bos", "Bosnien", "Bosnian", "Bósnio"),
        ("sl slv", "Slovène", "Slovenian", "Esloveno"),
        ("mk mac mkd", "Macédonien", "Macedonian", "Macedônio"),
        ("sq alb sqi", "Albanais", "Albanian", "Albanês"),
        ("uk ukr", "Ukrainien", "Ukrainian", "Ucraniano"),
        ("be bel", "Biélorusse", "Belarusian", "Bielorrusso"),
        ("lt lit", "Lituanien", "Lithuanian", "Lituano"),
        ("lv lav", "Letton", "Latvian", "Letão"),
        ("et est", "Estonien", "Estonian", "Estoniano"),
        ("is ice isl", "Islandais", "Icelandic", "Islandês"),
        ("ga gle", "Irlandais", "Irish", "Irlandês"),
        ("cy wel cym", "Gallois", "Welsh", "Galês"),
        ("ca cat", "Catalan", "Catalan", "Catalão"),
        ("eu baq eus", "Basque", "Basque", "Basco"),
        ("gl glg", "Galicien", "Galician", "Galego"),
        ("br bre", "Breton", "Breton", "Bretão"),
        ("co cos", "Corse", "Corsican", "Corso"),
        ("oc oci", "Occitan", "Occitan", "Occitano"),
        ("lb ltz", "Luxembourgeois", "Luxembourgish", "Luxemburguês"),
        ("mt mlt", "Maltais", "Maltese", "Maltês"),
        ("vi vie", "Vietnamien", "Vietnamese", "Vietnamita"),
        ("th tha", "Thaï", "Thai", "Tailandês"),
        ("id ind in", "Indonésien", "Indonesian", "Indonésio"),
        ("ms may msa", "Malais", "Malay", "Malaio"),
        ("tl tgl", "Tagalog", "Tagalog", "Tagalo"),
        ("fil", "Filipino", "Filipino", "Filipino"),
        ("fa per fas", "Persan", "Persian", "Persa"),
        ("ur urd", "Ourdou", "Urdu", "Urdu"),
        ("bn ben", "Bengali", "Bengali", "Bengali"),
        ("pa pan", "Pendjabi", "Punjabi", "Punjabi"),
        ("ta tam", "Tamoul", "Tamil", "Tâmil"),
        ("te tel", "Télougou", "Telugu", "Télugo"),
        ("ml mal", "Malayalam", "Malayalam", "Malaiala"),
        ("kn kan", "Kannada", "Kannada", "Canarês"),
        ("mr mar", "Marathi", "Marathi", "Marati"),
        ("gu guj", "Gujarati", "Gujarati", "Guzerate"),
        ("si sin", "Cingalais", "Sinhala", "Cingalês"),
        ("ne nep", "Népalais", "Nepali", "Nepalês"),
        ("ku kur", "Kurde", "Kurdish", "Curdo"),
        ("hy arm hye", "Arménien", "Armenian", "Armênio"),
        ("ka geo kat", "Géorgien", "Georgian", "Georgiano"),
        ("az aze", "Azéri", "Azerbaijani", "Azerbaijano"),
        ("kk kaz", "Kazakh", "Kazakh", "Cazaque"),
        ("uz uzb", "Ouzbek", "Uzbek", "Uzbeque"),
        ("mn mon", "Mongol", "Mongolian", "Mongol"),
        ("km khm", "Khmer", "Khmer", "Khmer"),
        ("lo lao", "Lao", "Lao", "Laosiano"),
        ("my bur mya", "Birman", "Burmese", "Birmanês"),
        ("am amh", "Amharique", "Amharic", "Amárico"),
        ("sw swa", "Swahili", "Swahili", "Suaíli"),
        ("af afr", "Afrikaans", "Afrikaans", "Africâner"),
        ("zu zul", "Zoulou", "Zulu", "Zulu"),
        ("so som", "Somali", "Somali", "Somali"),
        ("ha hau", "Haoussa", "Hausa", "Hauçá"),
        ("yo yor", "Yoruba", "Yoruba", "Iorubá"),
        ("wo wol", "Wolof", "Wolof", "Uolofe"),
        ("ber tzm", "Berbère", "Berber", "Berbere"),
        ("kab", "Kabyle", "Kabyle", "Cabila"),
        ("ps pus", "Pachto", "Pashto", "Pashto"),
        ("yi yid ji", "Yiddish", "Yiddish", "Iídiche"),
        ("la lat", "Latin", "Latin", "Latim"),
        ("eo epo", "Espéranto", "Esperanto", "Esperanto"),
        ("mul", "Plusieurs langues", "Multiple languages", "Vários idiomas"),
        ("qaa", "Version originale", "Original version", "Versão original"),
        ("qad", "Audiodescription", "Audio description", "Audiodescrição"),
    ]

    /// Code ou nom plié (« french », « portugues ») → rang dans `all`.
    private static let index: [String: Int] = {
        var d: [String: Int] = [:]
        for (i, l) in all.enumerated() {
            for code in l.codes.split(separator: " ") { d[String(code)] = i }
            // Un nom ne remplace jamais un code
            for name in [l.fr, l.en, l.pt].map(TextTools.fold) where d[name] == nil { d[name] = i }
        }
        return d
    }()

    /// Langue comparable : « fre », « fra », « fr-FR », « French » → « fr ». Nil si le texte n'en dit rien.
    static func key(_ raw: String?) -> String? {
        guard let i = rank(raw) else { return nil }
        let key = String(all[i].codes.prefix { $0 != " " })
        // Plusieurs langues, version originale, audiodescription : pas une langue à retenir
        return ["mul", "qaa", "qad"].contains(key) ? nil : key
    }

    /// Nom de la langue, avec sa région si elle est utile ; nil si le code est vide ou inconnu.
    static func name(_ raw: String?) -> String? {
        guard let raw, let i = rank(raw) else { return nil }
        let l = all[i], name = T(l.fr, l.en, l.pt)
        for part in parts(raw).dropFirst() {
            if let extra = qualifier(i, part.uppercased()) { return "\(name) (\(extra))" }
        }
        return name
    }

    private static func rank(_ raw: String?) -> Int? {
        guard let raw, let first = parts(raw).first else { return nil }
        return index[first.lowercased()] ?? index[TextTools.fold(raw.trimmingCharacters(in: .whitespaces))]
    }

    /// Précision entre parenthèses (région ou écriture), seulement si elle apporte quelque chose.
    private static func qualifier(_ language: Int, _ part: String) -> String? {
        if index["zh"] == language {
            if ["HANS", "CN", "SG"].contains(part) { return T("simplifié", "Simplified") }
            if ["HANT", "TW"].contains(part) { return T("traditionnel", "Traditional") }
        }
        if part.count == 4 { return nil }
        if part == "419" { return T("Amérique latine", "Latin America") }
        // Région du pays de la langue (« fr-FR », « de-DE ») : rien à préciser
        guard part.count == 2, index[part.lowercased()] != language, part == "UK" || regions.contains(part) else { return nil }
        return Tr.locale.localizedString(forRegionCode: part == "UK" ? "GB" : part)
    }

    private static let regions = Set(Locale.Region.isoRegions.map(\.identifier))

    /// « fr-CA », « fr_ca » → morceaux faits de lettres et de chiffres.
    private static func parts(_ code: String) -> [String] {
        code.split { !($0.isLetter || $0.isNumber) }.map(String.init)
    }
}

/// Piste audio ou de sous-titres, telle que le lecteur l'annonce.
struct TrackInfo: Identifiable, Hashable, Sendable {
    let id: Int32
    /// Langue donnée par le fichier (« fre »), si elle est connue.
    var language: String?
    /// Titre donné par le fichier (« VFF », « Commentaires »).
    var title: String

    init(id: Int32, language: String? = nil, title: String = "") {
        self.id = id
        self.language = language
        self.title = title
    }

    /// Nom donné par VLC : « VFF - [French] », « Track 2 - [English] », « Commentaires », « Track 3 ».
    init(id: Int32, vlcName raw: String) {
        var title = raw.trimmingCharacters(in: .whitespaces), language: String?
        if title.hasSuffix("]"), let open = title.range(of: " - [", options: .backwards) {
            let name = String(title[open.upperBound...].dropLast())
            language = TrackInfo.vlcNames[name] ?? name
            title = String(title[..<open.lowerBound]).trimmingCharacters(in: .whitespaces)
        }
        // « Track 2 » n'apprend rien : le numéro est refait à l'affichage
        let words = title.split(separator: " ")
        if words.count == 2, words[0] == "Track", words[1].allSatisfy(\.isASCIIDigit) { title = "" }
        self.init(id: id, language: language, title: title)
    }

    /// Noms de langues que VLC écrit à sa façon.
    private static let vlcNames = ["Greek, Modern": "el", "Gallegan": "gl", "Letzeburgesch": "lb", "Moldavian": "ro", "Norwegian Bokmaal": "no",
                                   "Norwegian Nynorsk": "no", "Panjabi": "pa", "Pushto": "ps", "Sinhalese": "si", "Original audio": "qaa",
                                   "Occitan; Provençal": "oc"]

    /// Langue comparable, d'après le code, sinon d'après le titre.
    var languageKey: String? { Languages.key(language) ?? Languages.key(title) }

    /// « Français », « Français · VFF », « Piste 2 ».
    func label(number: Int) -> String {
        let name = Languages.name(language) ?? Languages.name(title)
        let extra = title.trimmingCharacters(in: .whitespaces)
        guard let name else { return extra.isEmpty ? T("Piste \(number)", "Track \(number)", "Faixa \(number)") : extra }
        return extra.isEmpty || Languages.key(extra) == languageKey || TextTools.fold(extra) == TextTools.fold(name) ? name : "\(name) · \(extra)"
    }
}

/**
 Langues retenues d'une vidéo à l'autre : celle choisie pour le son, et pour les sous-titres une langue ou « aucun ».
 */
enum TrackMemory {
    static let off = "off"

    private static let asides = ["audiodescription", "audio description", "commentary", "commentaire", "comentario", "descriptive"]
    private static let partial = ["forced", "force", "forcado", "sdh", "malentendant", "hearing"]

    /// Piste audio de la langue voulue ; nil : laisser celle du lecteur (langue absente, ou déjà choisie).
    static func audio(_ wanted: String?, in tracks: [TrackInfo]) -> Int32? { best(wanted, tracks, avoid: asides) }

    /// Sous-titres voulus : -1 pour aucun ; nil : laisser le lecteur faire (langue absente de cette vidéo).
    static func subtitle(_ wanted: String?, in tracks: [TrackInfo]) -> Int32? {
        wanted == off ? -1 : best(wanted, tracks, avoid: asides + partial)
    }

    private static func best(_ wanted: String?, _ tracks: [TrackInfo], avoid: [String]) -> Int32? {
        guard let wanted, !wanted.isEmpty else { return nil }
        let same = tracks.filter { $0.id >= 0 && $0.languageKey == wanted }
        // La piste ordinaire avant les commentaires, l'audiodescription ou les sous-titres forcés
        let plain = same.first { t in
            let title = TextTools.fold(t.title)
            return !avoid.contains { title.contains($0) }
        }
        return (plain ?? same.first)?.id
    }
}
