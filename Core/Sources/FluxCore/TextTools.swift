import Foundation

/**
 Outils texte : recherche insensible aux accents, tri à la française, et surtout nettoyage
 des noms envoyés par les fournisseurs IPTV.

    « FR| TF1 FHD »                → « TF1 » + badge FHD
    « |FR| CANAL+ SPORT ᵁᴴᴰ »      → « CANAL+ SPORT » + badge UHD
    « FR - Dune (2021) [MULTI] »   → « Dune », 2021, badge MULTI
    « FR | SPORTS » (catégorie)    → « Sports »
 */
enum TextTools {

    // ───────────────────────────── Recherche, tri ─────────────────────────────

    /**
     "Les Misérables" → "les miserables" (accents, majuscules et largeur ignorés) ; « Œuvre » → « oeuvre »,
     « ß » → « ss » : « coeur » trouve « Cœur ».
     */
    static func fold(_ s: String) -> String {
        let f = foldKey(s)
        guard f.unicodeScalars.contains(where: { ligatures[$0] != nil }) else { return f }
        var out = ""
        for u in f.unicodeScalars { if let l = ligatures[u] { out += l } else { out.unicodeScalars.append(u) } }
        return out
    }

    private static let ligatures: [Unicode.Scalar: String] = ["œ": "oe", "æ": "ae", "ß": "ss", "ø": "o", "ł": "l", "đ": "d"]

    /// Comme `fold`, sans développer œ, æ, ß : entre dans les identifiants déjà enregistrés (séries de playlist).
    static func foldKey(_ s: String) -> String {
        s.folding(options: [.diacriticInsensitive, .caseInsensitive, .widthInsensitive], locale: Locale(identifier: "fr_FR"))
    }

    /// Tri A→Z à la française (« Été » entre « Eau » et « Fargo »), nombres dans l'ordre naturel.
    static func frenchLess(_ a: String, _ b: String) -> Bool {
        let fa = fold(a), fb = fold(b)
        if fa != fb { return fa.compare(fb, options: [.numeric]) == .orderedAscending }
        return a < b
    }

    /// Tous les mots de la recherche figurent dans le texte (ordre libre, accents ignorés).
    static func matches(_ text: String, query words: [String]) -> Bool {
        guard !words.isEmpty else { return true }
        let t = fold(text)
        return words.allSatisfy { t.contains($0) }
    }

    static func queryWords(_ q: String) -> [String] {
        fold(q).split(whereSeparator: { $0 == " " || $0 == "\t" }).map(String.init)
    }

    // ───────────────────────────── Contenu adulte ─────────────────────────────

    private static func regex(_ pattern: String) -> NSRegularExpression { try! NSRegularExpression(pattern: pattern) }

    private static func found(_ re: NSRegularExpression, in s: String) -> Bool {
        re.firstMatch(in: s, range: NSRange(s.startIndex..., in: s)) != nil
    }

    /// Expressions innocentes, retirées avant l'examen (« Adult Swim » est une chaîne de dessins animés).
    private static let adultAllowed = regex(#"(?<!\w)(adult swim|adult contemporary|adulte contemporain|young adults?|jeunes? adultes?|"#
        + #"jovem adulto|jovens adultos|sex education|sex and the city)(?!\w)"#)

    /// « X-Rated », « 18+ » (pas « 2018+ »), « +18 » (pas « +180 »), « -18 » (pas « 2017-18 »), « moins de 18 »…
    private static let adultMarks = regex(#"(?<![\w+])x[- ]rated(?!\w)|(?<![0-9])18\s?\+|\+18(?![0-9])|\+ 18\s*$|(^|\s)-18(?![0-9])"#
        + #"|(?<!\w)(fsk|ab|moins de|under)[ -]?18(?!\w)"#)

    private static let adultStarts = ["adult", "porn", "eroti", "hentai", "hustler", "playboy", "brazzer", "dorcel", "penthouse",
                                      "onlyfans", "redlight", "xvideo", "xnxx", "milf"]
    private static let adultWords: Set<String> = [
        "xxx", "sex", "sexe", "sexo", "sexy", "nsfw", "xrated", "libertin", "libertine", "yetiskin", "erwachsene", "volwassenen",
        "doroslych", "взрослых", "эротика", "ενηλικων", "للكبار",
    ]
    /// Adultes seulement quand tout le reste est neutre : « Canais Hot » oui, « Red Hot Chili Peppers » non.
    private static let adultAlone: Set<String> = ["hot", "xx", "x"]
    private static let neutralWords: Set<String> = [
        "canais", "canal", "filmes", "filme", "films", "film", "cinema", "cine", "peliculas", "movies", "movie", "channels", "channel",
        "chaines", "chaine", "tv", "vod", "series", "serie", "videos", "video", "vip", "hd", "fhd", "uhd", "4k", "sd", "24", "7", "24h",
        "live", "zone", "club", "the", "of", "de", "des", "les",
    ]

    /// Mots d'un texte plié (lettres et chiffres ; « _ » sépare).
    private static func plainWords(_ folded: String) -> [String] {
        folded.split(whereSeparator: { !($0.isLetter || $0.isNumber) }).map(String.init)
    }

    /**
     Contenu pour adultes d'après le nom d'une CATÉGORIE ou d'un groupe (jamais un titre). Même règle dans
     toutes les apps FluxTV : voir le jeu d'essais commun « vecteurs-communs.json ».
     */
    static func isAdult(_ label: String) -> Bool {
        var t = fold(label)
        guard t.contains(where: { !$0.isWhitespace }) else { return false }
        t = adultAllowed.stringByReplacingMatches(in: t, range: NSRange(t.startIndex..., in: t), withTemplate: " ")
        if found(adultMarks, in: t) { return true }
        if plainWords(t).contains(where: { w in adultWords.contains(w) || adultStarts.contains { w.hasPrefix($0) } }) { return true }
        // Mots courts à double sens, sans le préfixe de pays (« BR | HOT », « FR | FILMS X »)
        let words = plainWords(fold(stripPrefixes(label)))
        let alone = words.filter(adultAlone.contains)
        guard !alone.isEmpty, words.allSatisfy({ adultAlone.contains($0) || neutralWords.contains($0) }) else { return false }
        return alone.contains { $0 != "x" } || words.count > 1    // « X » tout seul ne dit rien
    }

    // ───────────────────────────── Nettoyage des noms ─────────────────────────────

    /**
     Préfixes de pays, de langue, de bouquet ou de rubrique placés devant les noms par les fournisseurs, et ce qu'ils disent :
     un pays (« GB »), une langue (« en »), une région (« AFR ») ou rien (« VIP », « VOD »).
     */
    private static let prefixCodes: [String: String] = [
        "FR": "FR", "FRA": "FR", "FRANCE": "FR", "BE": "BE", "BEL": "BE", "CH": "CH", "SUI": "CH", "CA": "CA", "QC": "CA",
        "LU": "LU", "MC": "MC", "UK": "GB", "GB": "GB", "US": "US", "USA": "US", "EN": "en", "ENG": "en",
        "DE": "DE", "GER": "DE", "ES": "ES", "ESP": "ES", "IT": "IT", "ITA": "IT", "PT": "PT", "NL": "NL",
        "AR": "ar", "ARA": "ar", "ARAB": "ar", "ARABIC": "ar", "TR": "TR", "AF": Country.africa, "AFR": Country.africa,
        "AFRICA": Country.africa, "MA": "MA", "DZ": "DZ", "TN": "TN", "PL": "PL", "RO": "RO", "RU": "RU", "IN": "IN",
        "BR": "BR", "BRA": "BR", "BRASIL": "BR", "BRAZIL": "BR", "PT-BR": "BR", "PTBR": "BR",
        "VIP": "", "VOD": "", "TV": "", "LIVE": "", "FILM": "", "FILMS": "", "SERIE": "", "SERIES": "", "SÉRIES": "", "MULTI": "",
        "NF": "", "AMZ": "", "DSNP": "", "CANAIS": "", "FILMES": "",
    ]

    /// Autres codes de pays : retirés devant une barre (« SE| SVT1 »), et devant « : » pour une chaîne ou une catégorie.
    private static let countryCodes: Set<String> = Set("""
        AD AE AF AG AI AL AM AO AQ AR AS AT AU AW AX AZ BA BB BD BE BF BG BH BI BJ BL BM BN BO BQ BR BS BT BV BW BY BZ CA CC CD CF CG \
        CH CI CK CL CM CN CO CR CU CV CW CX CY CZ DE DJ DK DM DO DZ EC EE EG EH ER ES ET FI FJ FK FM FO FR GA GB GD GE GF GG GH GI GL \
        GM GN GP GQ GR GS GT GU GW GY HK HM HN HR HT HU ID IE IL IM IN IO IQ IR IS IT JE JM JO JP KE KG KH KI KM KN KP KR KW KY KZ LA \
        LB LC LI LK LR LS LT LU LV LY MA MC MD ME MF MG MH MK ML MM MN MO MP MQ MR MS MT MU MV MW MX MY MZ NA NC NE NF NG NI NL NO NP \
        NR NU NZ OM PA PE PF PG PH PK PL PM PN PR PS PT PW PY QA RE RO RS RU RW SA SB SC SD SE SG SH SI SJ SK SL SM SN SO SR SS ST SV \
        SX SY SZ TC TD TF TG TH TJ TK TL TM TN TO TR TT TV TW TZ UA UG UM US UY UZ VA VC VE VG VI VN VU WF WS YE YT ZA ZM ZW
        """.split(separator: " ").map(String.init))

    /// « IT: » suivi de l'un de ces mots est le film « It », pas un préfixe italien.
    private static let itFilm = ["chapter", "chapitre", "capitulo", "capitolo", "kapitel", "welcome to derry", "bienvenue a derry",
                                 "bem-vindos a derry", "bienvenidos a derry"]

    private static let separators = CharacterSet(charactersIn: "|:-–—▎┃⎮│»•✦★⭐︱｜/\u{FE0F}")
    private static let separatorScalars = Set("|:-–—▎┃⎮│»•✦★⭐︱｜/\u{FE0F}".unicodeScalars)
    private static let barScalars = Set("|┃│▎⎮︱｜".unicodeScalars)
    private static let frameScalars = Set("|[(┃│".unicodeScalars)

    /// Petits caractères « exposants » utilisés comme étiquettes de qualité.
    private static let superscripts: [(String, String)] = [
        ("ᵁᴴᴰ", "UHD"), ("ᶠᴴᴰ", "FHD"), ("ᴴᴰᴿ", "HDR"), ("ᴴᴰ", "HD"), ("ˢᴰ", "SD"), ("⁴ᴷ", "4K"), ("ᴴᴱⱽᶜ", "HEVC"), ("ᴿᴬᵂ", "RAW"),
        ("³⁸⁴⁰ᴾ", "4K"), ("¹⁰⁸⁰ᴾ", "FHD"), ("⁷²⁰ᴾ", "HD"), ("⁶⁰ᶠᵖˢ", "60FPS"), ("⁵⁰ᶠᵖˢ", "50FPS"),
    ]

    /// Étiquettes de qualité reconnues comme mots entiers → badge affiché.
    private static let qualityTags: [String: String] = [
        "UHD": "4K", "4K": "4K", "2160P": "4K", "4K+": "4K", "FHD": "FHD", "FULLHD": "FHD", "1080P": "FHD", "1080": "FHD",
        "HD": "HD", "720P": "HD", "HD+": "HD", "SD": "SD", "HEVC": "HEVC", "H265": "HEVC", "H.265": "HEVC", "X265": "HEVC",
        "HDR": "HDR", "HDR10": "HDR", "DV": "HDR", "50FPS": "50 i/s", "60FPS": "60 i/s", "RAW": "RAW", "LQ": "SD", "HQ": "HD",
        "BACKUP": "", "ALT": "", "(BACKUP)": "",
    ]

    /// Étiquettes de langue des films et séries. Brésil : dublado (doublé), legendado (sous-titré), dual (les deux pistes).
    private static let languageTags: [String: String] = [
        "MULTI": "MULTI", "VOSTFR": "VOSTFR", "VOST": "VOSTFR", "VF": "VF", "VFF": "VF", "VFQ": "VFQ", "VO": "VO",
        "TRUEFRENCH": "VF", "FRENCH": "VF", "SUBFRENCH": "VOSTFR",
        "DUBLADO": "DUB", "DUBLADA": "DUB", "DUB": "DUB", "LEGENDADO": "LEG", "LEGENDADA": "LEG", "LEG": "LEG",
        "DUAL": "DUAL", "DUAL ÁUDIO": "DUAL", "DUAL AUDIO": "DUAL",
    ]
    /// Étiquettes de version reconnues aussi à la fin d'un nom de chaîne (« TELECINE ACTION FHD [LEG] »).
    private static let channelVersions: Set<String> = ["DUB", "LEG", "DUAL"]

    private static let qualityOrder = ["4K", "FHD", "HD", "SD"]

    /// Nom de chaîne nettoyé + badges (qualité, codec, version).
    static func cleanChannel(_ raw: String) -> (name: String, badges: [String]) {
        var badges: [String] = []
        var words = splitWords(stripPrefixes(expandSuperscripts(raw, into: &badges)))
        // Étiquettes de qualité et de version, en fin de nom (« TF1 FHD », « M6 HD 50FPS », « TNT FHD [LEG] »)
        while let last = words.last {
            // Séparateur ou décoration isolés (« TF1 - HD ★ »)
            if last.unicodeScalars.allSatisfy(separatorScalars.contains) { words.removeLast(); continue }
            let key = last.uppercased().trimmingCharacters(in: CharacterSet(charactersIn: "()[]|"))
            if let tag = qualityTags[key] {
                if !tag.isEmpty { badges.append(tag) }
            } else if let version = languageTags[key], channelVersions.contains(version) {
                badges.append(version)
            } else {
                break
            }
            words.removeLast()
        }
        let name = trimSeparators(words.joined(separator: " "))
        // Que des étiquettes (« FHD ») : c'est le nom
        if name.isEmpty { return (raw.trimmingCharacters(in: .whitespaces), []) }
        return (name, normalizeBadges(badges))
    }

    /// Titre de film ou de série nettoyé : année et étiquettes à part.
    static func cleanTitle(_ raw: String) -> (name: String, year: Int?, badges: [String]) {
        var badges: [String] = []
        var s = stripPrefixes(expandSuperscripts(raw, into: &badges), title: true)
        var year: Int?

        // Étiquettes entre crochets ou parenthèses : [MULTI], (VOSTFR), (2021), [4K]
        s = replaceGroups(in: s) { inner in
            let key = inner.uppercased().trimmingCharacters(in: .whitespaces)
            if key.count == 4, let y = Int(key), (1900...2100).contains(y) { year = year ?? y; return "" }
            if let q = qualityTags[key] { if !q.isEmpty { badges.append(q) }; return "" }
            if let l = languageTags[key] { badges.append(l); return "" }
            return nil
        }

        var words = splitWords(s)
        // Étiquettes en fin de titre : « Oppenheimer 4K », « Dune MULTI », « Titre - 2021 »
        while let last = words.last {
            let key = last.uppercased()
            if let q = qualityTags[key] { if !q.isEmpty { badges.append(q) }; words.removeLast(); continue }
            if let l = languageTags[key] { badges.append(l); words.removeLast(); continue }
            if key == "ÁUDIO" || key == "AUDIO", words.count >= 2, words[words.count - 2].uppercased() == "DUAL" {
                badges.append("DUAL")
                words.removeLast(2)
                continue
            }
            if words.count >= 3, key.count == 4, let y = Int(key), (1900...2100).contains(y),
               words[words.count - 2] == "-" || words[words.count - 2] == "–" {
                year = year ?? y
                words.removeLast(2)
                continue
            }
            if last == "-" || last == "–" || last == "|" { words.removeLast(); continue }
            break
        }
        let name = trimSeparators(words.joined(separator: " "))
        if name.isEmpty { return (raw.trimmingCharacters(in: .whitespaces), nil, []) }
        return (name, year, normalizeBadges(badges))
    }

    /// Nom de catégorie : « FR | SPORTS » → « Sports », « |FR| CINÉMA 4K » → « Cinéma 4K ».
    static func cleanCategory(_ raw: String) -> String {
        var ignored: [String] = []
        let s = trimSeparators(stripPrefixes(expandSuperscripts(raw, into: &ignored)))
        guard !s.isEmpty else { return raw.trimmingCharacters(in: .whitespaces) }
        return titleCaseIfShouting(s)
    }

    // ───────────────────────────── Outils internes ─────────────────────────────

    private static func expandSuperscripts(_ s: String, into badges: inout [String]) -> String {
        var out = s
        for (sup, tag) in superscripts where out.contains(sup) {
            out = out.replacingOccurrences(of: sup, with: " ")
            badges.append(tag)
        }
        return out
    }

    private static let separatorsAndSpaces = separators.union(.whitespaces)

    private static func trimSeparators(_ s: String) -> String { s.trimmingCharacters(in: separatorsAndSpaces) }

    /**
     Le texte placé avant un séparateur est-il un préfixe à retirer ? Un code de deux lettres devant « : » ou
     « - » n'est retiré que s'il est en capitales (« It: Chapter Two » reste entier) ; devant une barre, toujours.
     */
    private static func isPrefix(_ head: String, framed: Bool, separator: Unicode.Scalar?, title: Bool, rest: String) -> Bool {
        let up = head.uppercased()
        let twoLetters = head.count == 2 && head.allSatisfy(\.isLetter)
        if framed { return prefixCodes[up] != nil || twoLetters }
        guard twoLetters else { return prefixCodes[up] != nil }
        let bar = separator.map(barScalars.contains) ?? false
        if head != up && !bar { return false }
        if title, up == "IT", !bar {
            let next = fold(trimSeparators(rest))
            if itFilm.contains(where: next.hasPrefix) { return false }
        }
        if prefixCodes[up] != nil { return true }
        // « SE| SVT1 », « SE: SVT1 » ; mais « PS: I Love You » (un titre) reste entier
        return countryCodes.contains(up) && (bar || (separator == ":" && !title))
    }

    /**
     Retire « FR| », « |FR| », « [FR] », « (FR) », « FR: », « FR - », « FR ▎ » en tête (plusieurs fois), même après une
     décoration (« ⭐ BR: GLOBO »). `title` : titre d'un film ou d'une série (« PS: I Love You » reste entier).
     */
    static func stripPrefixes(_ input: String, title: Bool = false) -> String { splitPrefixes(input, title: title).name }

    /// Pays annoncé par le préfixe (« UK| BBC » → « GB »), à défaut la langue (« EN| … » → « en ») ou la région ; nil : aucun.
    static func country(_ raw: String, title: Bool = false) -> String? {
        var ignored: [String] = []
        return splitPrefixes(expandSuperscripts(raw, into: &ignored), title: title).country
    }

    /// Pays d'un préfixe retiré, nil s'il n'en dit rien (« VIP », ou « [SD] » : une qualité, pas le Soudan).
    private static func countryOf(prefix head: String) -> String? {
        let up = head.uppercased()
        if let known = prefixCodes[up] { return known.isEmpty ? nil : known }
        return countryCodes.contains(up) && qualityTags[up] == nil ? up : nil
    }

    private static func splitPrefixes(_ input: String, title: Bool) -> (name: String, country: String?) {
        let whole = input.trimmingCharacters(in: .whitespaces)
        // La plupart des noms n'ont aucun séparateur : rien à chercher
        guard whole.unicodeScalars.contains(where: { separatorScalars.contains($0) || frameScalars.contains($0) }) else { return (whole, nil) }
        var s = whole, country: String?
        func isSpace(_ u: Unicode.Scalar) -> Bool { u.properties.isWhitespace }
        /// `s` sans ses premiers signes, s'il reste quelque chose.
        func dropLeading(_ drop: (Unicode.Scalar) -> Bool) {
            guard let i = s.unicodeScalars.firstIndex(where: { !drop($0) }), i != s.startIndex else { return }
            s = String(s.unicodeScalars[i...])
        }
        for _ in 0..<3 {
            let before = s
            // Décoration en tête (« ⭐ »), retirée pour trouver le préfixe qui la suit
            dropLeading { isSpace($0) || (separatorScalars.contains($0) && !frameScalars.contains($0)) }
            // Formes encadrées : |FR|  [FR]  (FR)  ┃FR┃
            if let first = s.unicodeScalars.first, frameScalars.contains(first) {
                let closing: Unicode.Scalar = first == "[" ? "]" : (first == "(" ? ")" : first)
                let inside = s.unicodeScalars.dropFirst()
                if let end = inside.firstIndex(of: closing) {
                    let code = String(inside[inside.startIndex..<end]).trimmingCharacters(in: .whitespaces)
                    if isPrefix(code, framed: true, separator: nil, title: title, rest: "") {
                        country = country ?? countryOf(prefix: code)
                        s = trimSeparators(String(inside[inside.index(after: end)...]))
                    }
                }
            }
            dropLeading { isSpace($0) || separatorScalars.contains($0) }
            // Forme libre : FR| …  FR: …  FR - …  FR ▎…  et « PT-BR | … », qui contient lui-même un séparateur
            var head = "", separator: Unicode.Scalar?, rest = ""
            if s.prefix(5).uppercased() == "PT-BR" {
                let after = s.dropFirst(5).drop(while: { $0 == " " || $0 == "\u{00A0}" || $0 == "\t" })
                if let u = after.unicodeScalars.first, separatorScalars.contains(u) { head = "PT-BR"; separator = u; rest = String(after) }
            }
            if head.isEmpty, let i = s.unicodeScalars.firstIndex(where: separatorScalars.contains), i != s.startIndex {
                head = String(s.unicodeScalars[..<i]).trimmingCharacters(in: .whitespaces)
                separator = s.unicodeScalars[i]
                rest = String(s.unicodeScalars[i...])
            }
            if !head.isEmpty, head.count <= 8, isPrefix(head, framed: false, separator: separator, title: title, rest: rest) {
                country = country ?? countryOf(prefix: head)
                s = trimSeparators(rest)
            }
            if s == before { break }
        }
        return (s.isEmpty ? whole : s, country)
    }

    private static func splitWords(_ s: String) -> [String] {
        s.split(whereSeparator: { $0 == " " || $0 == "\t" || $0 == "\u{00A0}" }).map(String.init)
    }

    /// Remplace chaque groupe [..] ou (..) par le résultat de `transform` (nil = laisser tel quel).
    private static func replaceGroups(in s: String, _ transform: (String) -> String?) -> String {
        var out = ""
        var i = s.startIndex
        while i < s.endIndex {
            let c = s[i]
            if c == "[" || c == "(" {
                let closing: Character = c == "[" ? "]" : ")"
                if let end = s[s.index(after: i)...].firstIndex(of: closing) {
                    let inner = String(s[s.index(after: i)..<end])
                    if let replacement = transform(inner) {
                        out += replacement.isEmpty ? " " : replacement
                    } else {
                        out += String(s[i...end])
                    }
                    i = s.index(after: end)
                    continue
                }
            }
            out.append(c)
            i = s.index(after: i)
        }
        return out
    }

    private static func normalizeBadges(_ badges: [String]) -> [String] {
        var seen = Set<String>()
        var out: [String] = []
        // Une seule qualité principale (la meilleure), puis les autres étiquettes
        if let best = qualityOrder.first(where: { badges.contains($0) }) { out.append(best); seen.formUnion(qualityOrder) }
        for b in badges where !seen.contains(b) {
            seen.insert(b)
            out.append(b)
        }
        return out
    }

    /// « SPORTS » → « Sports », « CINÉMA ET SÉRIES » → « Cinéma et séries » ; les noms en
    /// casse mixte (« Canal+ », « Disney+ ») et les sigles courts (« TNT ») restent tels quels.
    private static func titleCaseIfShouting(_ s: String) -> String {
        let letters = s.unicodeScalars.filter { CharacterSet.letters.contains($0) }
        guard letters.count > 3, s == s.uppercased() else { return s }
        let words = splitWords(s)
        let small: Set<String> = ["ET", "DE", "DU", "DES", "LA", "LE", "LES", "EN", "À", "A", "AU", "AUX", "&",
                                  // Portugais : « Canais do Brasil »
                                  "E", "O", "OS", "AS", "DA", "DAS", "DO", "DOS", "EM", "NA", "NAS", "NO", "NOS", "COM", "PARA"]
        return words.enumerated().map { i, w -> String in
            let up = w.uppercased()
            if w.count <= 3, w.unicodeScalars.contains(where: { CharacterSet.decimalDigits.contains($0) }) { return w }
            if small.contains(up) { return i == 0 ? w.prefix(1).uppercased() + w.dropFirst().lowercased() : w.lowercased() }
            // Mot court tout en capitales : probablement un sigle (TNT, RMC, XXX)
            if w.count <= 3, w.allSatisfy(\.isLetter) { return w }
            return w.prefix(1).uppercased() + w.dropFirst().lowercased()
        }.joined(separator: " ")
    }
}
