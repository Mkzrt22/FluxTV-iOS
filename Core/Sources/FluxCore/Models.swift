import Foundation

// ───────────────────────────── Contenus ─────────────────────────────

enum ContentKind: String, Codable, Hashable, Sendable {
    case live, movie, episode, series, other

    /// Un genre inconnu (fichier écrit par une version plus récente) ne rend pas le contenu illisible.
    init(from decoder: Decoder) throws {
        self = ContentKind(rawValue: try decoder.singleValueContainer().decode(String.self)) ?? .other
    }
}

/**
 Référence STABLE d'un contenu : c'est ce qui est enregistré dans les favoris, l'historique
 et les reprises. Jamais d'identifiants de compte dedans : l'adresse de lecture est
 reconstruite avec le compte courant (un changement de serveur ou de mot de passe chez le
 fournisseur ne casse rien).

 Identifiants : "live:123", "vod:456", "ep:789" (Xtream) ou "u:<empreinte>" (playlist M3U).
 */
struct ContentRef: Codable, Hashable, Identifiable, Sendable {
    var id: String
    var kind: ContentKind
    var name: String
    var image: String?
    var group: String?
    /// Extension du fichier (films et épisodes Xtream) : mp4, mkv…
    var ext: String?
    var seriesId: String?
    var seriesName: String?
    var season: Int?
    var episode: Int?
    /// Playlists M3U uniquement : adresse complète du flux.
    var url: String?
    var userAgent: String?
    var tvgId: String?
    var num: Int?
    /// Catégorie du fournisseur : un favori d'une catégorie masquée est masqué lui aussi.
    var category: String?
    /// Contenu pour adultes (d'après le fournisseur ou la catégorie), nil si on ne sait pas.
    var adult: Bool?

    init(id: String, kind: ContentKind, name: String, image: String? = nil, group: String? = nil,
         ext: String? = nil, seriesId: String? = nil, seriesName: String? = nil, season: Int? = nil,
         episode: Int? = nil, url: String? = nil, userAgent: String? = nil, tvgId: String? = nil, num: Int? = nil,
         category: String? = nil, adult: Bool? = nil) {
        self.id = id; self.kind = kind; self.name = name; self.image = image; self.group = group
        self.ext = ext; self.seriesId = seriesId; self.seriesName = seriesName; self.season = season
        self.episode = episode; self.url = url; self.userAgent = userAgent; self.tvgId = tvgId; self.num = num
        self.category = category; self.adult = adult
    }

    /// Lecture tolérante : seul l'identifiant est indispensable. Une rubrique absente ou abîmée est ignorée.
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        func text(_ k: CodingKeys) -> String? { (try? c.decodeIfPresent(String.self, forKey: k)) ?? nil }
        func number(_ k: CodingKeys) -> Int? { (try? c.decodeIfPresent(Int.self, forKey: k)) ?? nil }
        self.init(id: try c.decode(String.self, forKey: .id),
                  kind: ((try? c.decodeIfPresent(ContentKind.self, forKey: .kind)) ?? nil) ?? .other,
                  name: text(.name) ?? "", image: text(.image), group: text(.group), ext: text(.ext),
                  seriesId: text(.seriesId), seriesName: text(.seriesName), season: number(.season), episode: number(.episode),
                  url: text(.url), userAgent: text(.userAgent), tvgId: text(.tvgId), num: number(.num),
                  category: text(.category), adult: (try? c.decodeIfPresent(Bool.self, forKey: .adult)) ?? nil)
    }

    /// Partie numérique d'un identifiant Xtream ("vod:456" → "456").
    var numericId: String? { Ids.numericPart(id) }
}

/// Catégorie (TV, films ou séries), dans l'ordre du fournisseur.
struct Category: Identifiable, Hashable, Sendable {
    let id: String
    /// Nom nettoyé, prêt à afficher (« FR | SPORTS » → « Sports »).
    let name: String
    let rawName: String
    let isAdult: Bool

    init(id: String, rawName: String) {
        self.id = id
        self.rawName = rawName
        self.name = TextTools.cleanCategory(rawName)
        self.isAdult = TextTools.isAdult(rawName)
    }
}

/// Chaîne en direct.
struct LiveChannel: Identifiable, Hashable, Sendable {
    let id: String
    /// stream_id Xtream (nil en mode playlist M3U).
    let streamId: String?
    /// Nom nettoyé (« FR| TF1 FHD » → « TF1 »), badges à part.
    let name: String
    let rawName: String
    let badges: [String]
    let logo: String?
    let categoryId: String
    let tvgId: String?
    let num: Int
    /// Jours de replay disponibles (0 = pas de replay).
    let archiveDays: Int
    /// Playlist M3U : façon de fabriquer l'adresse d'un replay.
    let catchup: Catchup.Template?
    /// Playlist M3U : adresse complète.
    let url: String?
    let userAgent: String?
    /// Contenu pour adultes : d'après le fournisseur (« is_adult ») ou sa catégorie (`marked`).
    var isAdult: Bool

    init(id: String, streamId: String?, rawName: String, logo: String?, categoryId: String,
         tvgId: String?, num: Int, archiveDays: Int = 0, catchup: Catchup.Template? = nil, url: String? = nil, userAgent: String? = nil,
         isAdult: Bool = false) {
        self.id = id
        self.streamId = streamId
        self.rawName = rawName
        let cleaned = TextTools.cleanChannel(rawName)
        self.name = cleaned.name
        self.badges = cleaned.badges
        self.logo = logo
        self.categoryId = categoryId
        self.tvgId = tvgId
        self.num = num
        self.archiveDays = archiveDays
        self.catchup = catchup
        self.url = url
        self.userAgent = userAgent
        self.isAdult = isAdult
    }

    /// Programmes passés visibles : compte Xtream, playlist qui dit comment, ou démonstration.
    var hasReplay: Bool { archiveDays > 0 && (streamId != nil || catchup != nil || id.hasPrefix("demo:")) }

    func ref(group: String?) -> ContentRef {
        ContentRef(id: id, kind: .live, name: name, image: logo, group: group, url: url,
                   userAgent: userAgent, tvgId: tvgId, num: num, category: categoryId, adult: isAdult ? true : nil)
    }
}

/// Film.
struct Movie: Identifiable, Hashable, Sendable {
    let id: String
    let streamId: String?
    let name: String
    let rawName: String
    let year: Int?
    let badges: [String]
    let poster: String?
    let rating: Double?
    let added: Date?
    let ext: String
    let categoryId: String
    let url: String?
    /// Playlist M3U : agent utilisateur demandé pour ce film.
    let userAgent: String?
    var isAdult: Bool

    init(id: String, streamId: String?, rawName: String, poster: String?, rating: Double?, added: Date?,
         ext: String, categoryId: String, year: Int? = nil, url: String? = nil, userAgent: String? = nil, isAdult: Bool = false) {
        self.id = id
        self.streamId = streamId
        self.rawName = rawName
        let cleaned = TextTools.cleanTitle(rawName)
        self.name = cleaned.name
        self.year = year ?? cleaned.year
        self.badges = cleaned.badges
        self.poster = poster
        self.rating = rating
        self.added = added
        self.ext = ext
        self.categoryId = categoryId
        self.url = url
        self.userAgent = userAgent
        self.isAdult = isAdult
    }

    func ref(group: String?) -> ContentRef {
        ContentRef(id: id, kind: .movie, name: name, image: poster, group: group, ext: ext, url: url, userAgent: userAgent,
                   category: categoryId, adult: isAdult ? true : nil)
    }
}

/// Série (fiche résumée, telle qu'elle apparaît dans les listes).
struct Series: Identifiable, Hashable, Sendable {
    let id: String
    let seriesId: String
    let name: String
    let rawName: String
    let year: Int?
    let cover: String?
    let plot: String?
    let genre: String?
    let rating: Double?
    let categoryId: String
    let lastModified: Date?
    /// Playlist M3U : épisodes déjà connus (regroupés d'après leur nom « S01 E02 »).
    let episodes: [Episode]?
    var isAdult: Bool

    /// `id` : identifiant déjà connu (série reconstruite depuis un favori), sinon déduit de la source.
    init(seriesId: String, rawName: String, cover: String?, plot: String?, genre: String?, rating: Double?,
         categoryId: String, lastModified: Date?, year: Int? = nil, episodes: [Episode]? = nil, id: String? = nil,
         isAdult: Bool = false) {
        self.id = id ?? ((episodes == nil ? "ser:" : "m3us:") + seriesId)
        self.seriesId = seriesId
        self.rawName = rawName
        let cleaned = TextTools.cleanTitle(rawName)
        self.name = cleaned.name
        self.year = year ?? cleaned.year
        self.cover = cover
        self.plot = plot
        self.genre = genre
        self.rating = rating
        self.categoryId = categoryId
        self.lastModified = lastModified
        self.episodes = episodes
        self.isAdult = isAdult
    }
}

extension Series {
    func ref(group: String?) -> ContentRef {
        ContentRef(id: id, kind: .series, name: name, image: cover, group: group, seriesId: seriesId, seriesName: name,
                   category: categoryId, adult: isAdult ? true : nil)
    }

    /**
     Série reconstruite depuis un favori (la fiche complète est rechargée à l'ouverture). Elle
     garde l'identifiant du favori : « m3us:… » pour une playlist (épisodes retrouvés dans la
     playlist), « ser:… » pour un compte Xtream.
     */
    init(ref: ContentRef) {
        self.init(seriesId: ref.seriesId ?? Ids.numericPart(ref.id) ?? ref.id, rawName: ref.name, cover: ref.image, plot: nil,
                  genre: nil, rating: nil, categoryId: ref.category ?? "", lastModified: nil, id: ref.id, isAdult: ref.adult ?? false)
    }
}

extension Movie {
    /// Film reconstruit depuis un favori ou l'historique.
    init(ref: ContentRef) {
        self.init(id: ref.id, streamId: ref.numericId, rawName: ref.name, poster: ref.image, rating: nil, added: nil,
                  ext: ref.ext ?? "mp4", categoryId: ref.category ?? "", url: ref.url, userAgent: ref.userAgent,
                  isAdult: ref.adult ?? false)
    }
}

/// Épisode d'une série.
struct Episode: Identifiable, Hashable, Sendable {
    let id: String
    let episodeId: String
    let title: String
    let season: Int
    let number: Int
    let ext: String
    let plot: String?
    let image: String?
    let durationSecs: Int?
    let url: String?
    /// Playlist M3U : agent utilisateur demandé pour cet épisode.
    var userAgent: String?

    var label: String { String(format: "S%02dE%02d", season, number) }

    /// `category`, `adult` : ceux de la série (un épisode n'en a pas).
    func ref(series: String, seriesName: String, image fallback: String?, category: String? = nil, adult: Bool? = nil) -> ContentRef {
        ContentRef(id: id, kind: .episode, name: "\(label) · \(title)", image: image ?? fallback, group: seriesName,
                   ext: ext, seriesId: series, seriesName: seriesName, season: season, episode: number, url: url, userAgent: userAgent,
                   category: category, adult: adult)
    }

    func ref(in series: Series, image: String?) -> ContentRef {
        ref(series: series.seriesId, seriesName: series.name, image: image ?? series.cover,
            category: series.categoryId.isEmpty ? nil : series.categoryId, adult: series.isAdult ? true : nil)
    }
}

/// Fiche complète d'une série : saisons et épisodes.
struct SeriesDetails: Sendable {
    var seasons: [Int: [Episode]] = [:]
    var plot: String?
    var cover: String?
    var backdrop: String?
    var genre: String?
    var rating: Double?
    var year: Int?
    var cast: String?
    var director: String?

    var seasonNumbers: [Int] { seasons.keys.sorted() }
    /// Tous les épisodes dans l'ordre (saison puis numéro).
    var allEpisodes: [Episode] { seasonNumbers.flatMap { seasons[$0] ?? [] } }
}

/// Fiche complète d'un film.
struct MovieInfo: Sendable {
    var plot: String?
    var cast: String?
    var director: String?
    var genre: String?
    var releaseDate: String?
    var durationSecs: Int?
    var rating: Double?
    var cover: String?
    var backdrop: String?
    /// Identifiant YouTube de la bande-annonce.
    var trailer: String?

    var year: Int? {
        guard let r = releaseDate, r.count >= 4, let y = Int(r.prefix(4)), (1900...2100).contains(y) else { return nil }
        return y
    }
}

/// Programme du guide TV.
struct Programme: Hashable, Sendable {
    let start: Date
    let stop: Date
    let title: String
    let desc: String?
    /// Gardé en replay par le serveur ; nil : il n'en dit rien.
    let hasArchive: Bool?

    init(start: Date, stop: Date, title: String, desc: String? = nil, hasArchive: Bool? = nil) {
        self.start = start; self.stop = stop; self.title = title; self.desc = desc; self.hasArchive = hasArchive
    }

    /**
     Programmes qui chevauchent la période, triés, prêts pour une grille : un seul par heure de début, un même titre en double
     n'en fait qu'un, et un programme qui déborde sur le suivant s'arrête à son début.
     */
    static func window(_ list: [Programme], from: Date, to: Date) -> [Programme] {
        var clean: [Programme] = []
        clean.reserveCapacity(list.count)
        for (_, p) in list.enumerated().sorted(by: { ($0.element.start, $0.offset) < ($1.element.start, $1.offset) }) where p.stop > p.start {
            if let last = clean.last {
                if p.start == last.start { continue }
                if p.start < last.stop {
                    let same = p.title.caseInsensitiveCompare(last.title) == .orderedSame
                    let stop = same ? max(p.stop, last.stop) : p.start
                    clean[clean.count - 1] = Programme(start: last.start, stop: stop, title: last.title, desc: last.desc, hasArchive: last.hasArchive)
                    if same { continue }
                }
            }
            clean.append(p)
        }
        return clean.filter { $0.stop > from && $0.start < to }
    }

    func isNow(_ now: Date = Date()) -> Bool { start <= now && now < stop }
    func isPast(_ now: Date = Date()) -> Bool { stop <= now }

    /// Avancement 0…1 du programme en cours.
    func progress(_ now: Date = Date()) -> Double {
        let total = stop.timeIntervalSince(start)
        guard total > 0 else { return 0 }
        return min(1, max(0, now.timeIntervalSince(start) / total))
    }

    /// Programme en cours et programme suivant d'une liste triée.
    static func nowNext(_ list: [Programme], at now: Date = Date()) -> (now: Programme?, next: Programme?) {
        guard let i = list.firstIndex(where: { now < $0.stop }) else { return (nil, nil) }
        if list[i].start <= now {
            return (list[i], i + 1 < list.count ? list[i + 1] : nil)
        }
        return (nil, list[i])
    }
}

// ───────────────────────────── Contenus masqués ─────────────────────────────

/// Contenu rangé dans une catégorie du fournisseur.
protocol Categorized {
    static var kind: ContentKind { get }
    var categoryId: String { get }
    var isAdult: Bool { get set }
}

extension LiveChannel: Categorized { static var kind: ContentKind { .live } }
extension Movie: Categorized { static var kind: ContentKind { .movie } }
extension Series: Categorized { static var kind: ContentKind { .series } }

extension Array where Element: Categorized {
    /// Marque « adulte » le contenu des catégories pour adultes, que le fournisseur l'ait signalé ou non.
    func marked(adult ids: Set<String>) -> [Element] {
        guard !ids.isEmpty, contains(where: { !$0.isAdult && ids.contains($0.categoryId) }) else { return self }
        return map { e in
            var e = e
            if ids.contains(e.categoryId) { e.isAdult = true }
            return e
        }
    }
}

extension Array where Element == Category {
    var adultIds: Set<String> { Set(filter(\.isAdult).map(\.id)) }
}

// ───────────────────────────── Identifiants ─────────────────────────────

enum Ids {
    static func live(_ streamId: String) -> String { "live:\(streamId)" }
    static func vod(_ streamId: String) -> String { "vod:\(streamId)" }
    static func episode(_ episodeId: String) -> String { "ep:\(episodeId)" }

    /**
     Replay d'un programme : « replay:101:1760000000 » (chaîne, début en secondes Unix). Distinct de « live:101 » :
     jamais pris pour la chaîne (l'historique et les favoris le refusent, pas de reprise).
     */
    static func replay(_ streamId: String, start: Date) -> String { "replay:\(streamId):\(Int(start.timeIntervalSince1970))" }
    static func isReplay(_ id: String) -> Bool { id.hasPrefix("replay:") }

    /// Partie numérique d'un identifiant typé ("vod:456" → "456"), sinon nil.
    static func numericPart(_ id: String) -> String? {
        guard let colon = id.firstIndex(of: ":") else { return nil }
        let tail = id[id.index(after: colon)...]
        return !tail.isEmpty && tail.allSatisfy(\.isASCIIDigit) ? String(tail) : nil
    }

    /**
     Identifiant déduit d'une adresse (playlists M3U) : les adresses de type Xtream
     (…/live/user/pass/123.ts) donnent "live:123" — les mêmes favoris qu'avec le compte Xtream. Les autres
     donnent une empreinte de l'adresse SANS ses parties volatiles (jeton, signature, échéance…) : avant, un
     « ?token=… » renouvelé à chaque actualisation changeait l'identifiant, et favoris, reprises et « vus »
     étaient perdus.
     */
    static func fromURL(_ url: String) -> String { typed(url) ?? "u:" + Hash.fnv1a64Hex(stableURL(url)) }

    /// Identifiant tel que calculé jusqu'à la version 1.2 (adresse entière, jetons compris).
    static func legacyFromURL(_ url: String) -> String { typed(url) ?? "u:" + Hash.fnv1a64Hex(url) }

    private static func typed(_ url: String) -> String? {
        let path = url.split(separator: "?", maxSplits: 1).first.map(String.init) ?? url
        let parts = path.split(separator: "/", omittingEmptySubsequences: false).map(String.init)
        // …/(live|movie|series)/user/pass/123(.ext)
        guard parts.count >= 4 else { return nil }
        let kind = parts[parts.count - 4]
        let last = parts[parts.count - 1]
        let num = last.split(separator: ".", maxSplits: 1).first.map(String.init) ?? last
        guard !num.isEmpty, num.allSatisfy(\.isASCIIDigit) else { return nil }
        switch kind {
        case "live": return live(num)
        case "movie": return vod(num)
        case "series": return episode(num)
        default:
            // Forme courte des playlists Xtream : http://hote:port/user/pass/123
            let short = parts.count == 6 && parts[0].hasPrefix("http") && parts[1].isEmpty
                && (last.hasSuffix(".ts") || last.hasSuffix(".m3u8") || !last.contains("."))
            return short ? live(num) : nil
        }
    }

    /// Paramètres d'adresse qui changent sans que le contenu change (jamais un identifiant de flux).
    private static let volatileParameters: Set<String> = [
        "token", "auth", "auth_key", "authkey", "auth_token", "authtoken", "access_token", "play_token", "sign", "signature",
        "wmsauthsign", "hdnts", "hdnea", "expires", "expiry", "username", "password", "user", "pass",
    ]

    /**
     Adresse sans ses parties volatiles : paramètres ci-dessus et identifiants « http://moi:secret@hote/… ».
     Rendue telle quelle (même texte) s'il n'y a rien à retirer.
     */
    static func stableURL(_ url: String) -> String {
        var s = url
        if let scheme = s.range(of: "://"), scheme.lowerBound != s.startIndex {
            let end = s[scheme.upperBound...].firstIndex { $0 == "/" || $0 == "?" || $0 == "#" } ?? s.endIndex
            if let at = s[scheme.upperBound..<end].lastIndex(of: "@") {
                s = String(s[..<scheme.upperBound]) + String(s[s.index(after: at)...])
            }
        }
        guard let q = s.firstIndex(of: "?") else { return s }
        let hash = s[q...].firstIndex(of: "#") ?? s.endIndex
        let parts = s[s.index(after: q)..<hash].split(separator: "&", omittingEmptySubsequences: false)
        let kept = parts.filter { p in
            let raw = String(p.prefix { $0 != "=" })
            return !volatileParameters.contains((raw.removingPercentEncoding ?? raw).trimmingCharacters(in: .whitespaces).lowercased())
        }
        if kept.count == parts.count { return s }
        return String(s[..<q]) + (kept.isEmpty ? "" : "?" + kept.joined(separator: "&")) + String(s[hash...])
    }
}

enum Hash {
    /// Empreinte courte et stable (FNV-1a 64 bits) — identifiants des entrées de playlist.
    static func fnv1a64Hex(_ s: String) -> String {
        var h: UInt64 = 0xcbf29ce484222325
        for b in s.utf8 {
            h ^= UInt64(b)
            h = h &* 0x100000001b3
        }
        let hex = String(h, radix: 16)
        return String(repeating: "0", count: max(0, 16 - hex.count)) + hex
    }
}

extension Character {
    var isASCIIDigit: Bool { ("0"..."9").contains(self) }
}
