import Foundation

/// Source des contenus choisie par l'utilisateur.
enum Source: Codable, Equatable, Hashable, Sendable {
    case xtream(XtreamAccount)
    case playlist(url: String, epg: String?)
    case demo

    var displayName: String {
        switch self {
        case .xtream(let a): return URLComponents(string: a.server)?.host ?? a.server
        case .playlist(let url, _): return URLComponents(string: url)?.host ?? "Playlist"
        case .demo: return T("Démonstration", "Demo")
        }
    }

    /// Dossier de cache propre à cette source (jamais d'identifiants en clair dans le nom).
    var cacheKey: String {
        switch self {
        case .xtream(let a): return "x-" + Hash.fnv1a64Hex(a.server + "\u{1F}" + a.username)
        case .playlist(let url, _): return "p-" + Hash.fnv1a64Hex(url)
        case .demo: return "demo"
        }
    }

    var xtream: XtreamAccount? { if case .xtream(let a) = self { return a } else { return nil } }
}

/// Chaînes en direct d'une source, indexées une fois pour toutes : l'affichage ne parcourt jamais des milliers de chaînes.
struct LiveCatalog: Sendable {
    let categories: [Category]
    let channels: [LiveChannel]
    private let position: [String: Int]
    private let byCategory: [String: [Int]]
    private let names: [String: String]

    init(categories: [Category] = [], channels: [LiveChannel] = []) {
        self.categories = categories
        self.channels = channels
        position = Dictionary(channels.enumerated().map { ($1.id, $0) }, uniquingKeysWith: { first, _ in first })
        byCategory = Dictionary(grouping: channels.indices) { channels[$0].categoryId }
        names = Dictionary(categories.map { ($0.id, $0.name) }, uniquingKeysWith: { first, _ in first })
    }

    /// Chaînes d'une catégorie, dans l'ordre du fournisseur.
    func channels(in categoryId: String) -> [LiveChannel] { (byCategory[categoryId] ?? []).map { channels[$0] } }
    func channel(_ id: String) -> LiveChannel? { position[id].map { channels[$0] } }
    func categoryName(_ id: String) -> String? { names[id] }
}

/// Ce que le lecteur doit lire.
struct PlayItem: Identifiable, Sendable {
    var id: String { ref.id }
    let ref: ContentRef
    let url: URL
    let title: String
    let subtitle: String?
    let artwork: String?
    let isLive: Bool
    let userAgent: String?
    /// Position de départ (reprise), en secondes.
    var startAt: Double?
    /// Programme passé d'une chaîne : rien n'en est retenu (ni favori, ni historique, ni reprise).
    var replay: Replay?

    /// Le même contenu à une autre adresse (direct dans l'autre format).
    func with(url: URL) -> PlayItem {
        PlayItem(ref: ref, url: url, title: title, subtitle: subtitle, artwork: artwork, isLive: isLive,
                 userAgent: userAgent, startAt: startAt, replay: replay)
    }
}

/// Programme passé d'une chaîne.
struct Replay: Hashable, Sendable {
    let channel: LiveChannel
    let programme: Programme
    /// Moment du programme où commence l'adresse lue.
    let from: Date

    /// Secondes entre le début du programme et le début de l'adresse lue.
    var offset: Double { max(0, from.timeIntervalSince(programme.start)) }
    var duration: Double { programme.stop.timeIntervalSince(programme.start) }

    /**
     Minute à demander pour aller à `target` (secondes depuis le début du programme) en venant de `position`. Une avance ne ramène
     jamais en arrière, et ne dépasse pas ce que le serveur a déjà enregistré. Nil : pas possible.
     */
    func jump(to target: Double, from position: Double, now: Date = Date()) -> Date? {
        // L'adresse donne son début à la minute près
        let origin = (programme.start.timeIntervalSince1970 / 60).rounded(.down) * 60
        let recorded = min(programme.stop.timeIntervalSince1970, now.timeIntervalSince1970 - 60) - origin
        var minute = (max(0, target) / 60).rounded(.down)
        if target > position {
            let next = (target / 60).rounded(.up)
            if next * 60 <= recorded { minute = next }
            guard minute * 60 > position else { return nil }
        }
        guard minute * 60 < max(60, recorded) else { return nil }
        return Date(timeIntervalSince1970: origin + minute * 60)
    }
}

enum PlaybackResolver {
    /// Adresse de lecture d'un contenu enregistré, reconstruite avec le compte courant.
    static func url(for ref: ContentRef, source: Source, liveExtension: String = "ts",
                    demoBundle: Bundle = .main) -> URL? {
        // Les anciens favoris et reprises peuvent encore contenir les URL de la démo en ligne.
        // La bibliothèque est commune aux sources. Ne jamais réutiliser ces URL, même hors démo.
        if case .demo = source { return Demo.mediaURL(for: ref, in: demoBundle) }
        guard !ref.id.hasPrefix("demo:") else { return nil }
        // Contenu enregistré quand ce compte était une playlist : l'adresse d'alors peut porter un ancien mot de passe
        let sameServer = ref.url.flatMap { u in source.xtream.map { Source.host(of: u) == Source.host(of: $0.server) } } ?? false
        if let u = ref.url, !(sameServer && ref.numericId != nil) {
            guard let url = URL(string: u), url.scheme != nil, !url.isFileURL else { return nil }
            return url
        }
        guard let account = source.xtream, let num = ref.numericId else { return nil }
        switch ref.kind {
        case .live: return account.liveURL(num, ext: liveExtension)
        case .movie: return account.movieURL(num, ext: ref.ext ?? "mp4")
        case .episode: return account.episodeURL(num, ext: ref.ext ?? "mkv")
        case .series, .other: return nil
        }
    }

    /// Format d'un direct Xtream (…/live/compte/code/123.ts ou .m3u8) : « ts », « m3u8 », ou nil
    /// si l'adresse n'en est pas un.
    static func liveExtension(of url: URL) -> String? {
        let parts = url.path.split(separator: "/")
        guard parts.count >= 4, parts[parts.count - 4] == "live", let file = parts.last,
              let dot = file.lastIndex(of: "."), dot != file.startIndex, file[..<dot].allSatisfy(\.isASCIIDigit) else { return nil }
        let ext = file[file.index(after: dot)...].lowercased()
        return ext == "ts" || ext == "m3u8" ? ext : nil
    }

    /**
     La même chaîne dans l'autre format (MPEG-TS ↔ HLS). Certains serveurs n'en servent qu'un :
     quand une chaîne ne démarre pas, le lecteur essaie l'autre avant d'afficher une erreur.
     */
    static func alternateLive(_ url: URL) -> URL? {
        guard let ext = liveExtension(of: url), var parts = URLComponents(url: url, resolvingAgainstBaseURL: false) else { return nil }
        let path = parts.percentEncodedPath
        guard path.count > ext.count else { return nil }
        parts.percentEncodedPath = String(path.dropLast(ext.count)) + (ext == "ts" ? "m3u8" : "ts")
        return parts.url
    }
}

/// Petit cache disque (réponses du serveur, playlists) par source.
struct DiskCache: Sendable {
    let directory: URL

    init(namespace: String, base: URL? = nil) {
        let root = base ?? (try? FileManager.default.url(for: .cachesDirectory, in: .userDomainMask, appropriateFor: nil, create: true))
            ?? URL(fileURLWithPath: NSTemporaryDirectory())
        directory = root.appendingPathComponent("FluxTV", isDirectory: true).appendingPathComponent(namespace, isDirectory: true)
    }

    private func file(_ name: String) -> URL {
        directory.appendingPathComponent(name.replacingOccurrences(of: "/", with: "_"))
    }

    /// Date de la dernière réponse gardée sous ce nom.
    func date(_ name: String) -> Date? {
        (try? FileManager.default.attributesOfItem(atPath: file(name).path))?[.modificationDate] as? Date
    }

    /// Données encore fraîches (plus récentes que maxAge secondes).
    func read(_ name: String, maxAge: TimeInterval) -> Data? {
        guard let date = date(name), Date().timeIntervalSince(date) < maxAge else { return nil }
        return readAny(name)
    }

    /// Données, même périmées. Lues dans le fichier au fur et à mesure : une liste de 100 Mo n'occupe pas 100 Mo de mémoire.
    func readAny(_ name: String) -> Data? { try? Data(contentsOf: file(name), options: .mappedIfSafe) }

    func exists(_ name: String) -> Bool { FileManager.default.fileExists(atPath: file(name).path) }

    /// Emplacement d'une entrée, pour un gros fichier écrit ou lu au fur et à mesure.
    func url(_ name: String) -> URL { file(name) }

    /// Change la date d'une entrée (elle sera redemandée plus tôt ou plus tard).
    func touch(_ name: String, _ date: Date) {
        try? FileManager.default.setAttributes([.modificationDate: date], ofItemAtPath: file(name).path)
    }

    func write(_ name: String, _ data: Data) {
        try? FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        try? data.write(to: file(name), options: [.atomic])
    }

    func clear() { try? FileManager.default.removeItem(at: directory) }
}

/**
 Accès aux contenus d'une source, avec cache. Une liste déjà reçue s'affiche tout de suite, même ancienne ; au-delà de
 12 h, sa mise à jour se fait derrière, et `onListsUpdated` prévient si elle a changé. Une page d'erreur, une réponse
 vide ou une panne du fournisseur ne remplacent jamais une liste qui marche.
 */
actor Repository {
    let source: Source
    private let http: HTTPClient
    private let cache: DiskCache
    private let xtream: XtreamClient?

    static let catalogMaxAge: TimeInterval = 12 * 3600
    /// Nouvel essai après une panne ou une réponse inutilisable : bientôt, mais pas à chaque affichage.
    static let retryDelay: TimeInterval = 30 * 60

    private(set) var account: AccountInfo?

    /// Listes gardées en mémoire.
    private struct Slot {
        var value: any Sendable
        /// Moment où elle sera redemandée au fournisseur.
        var staleAt: Date
        /// Change à chaque nouvelle version.
        var version: Int
    }

    private var slots: [List: Slot] = [:]
    private var versions = 0
    private var liveMemo: (categories: Int, channels: Int, live: LiveCatalog)?
    /// Lectures et téléchargements en cours, partagés par tous ceux qui demandent la même liste.
    private var reads: [List: Any] = [:]
    private var downloads: [List: Any] = [:]
    /// Mises à jour derrière l'écran.
    private var updates: [List: Task<Void, Never>] = [:]
    private var noticeDue = false
    private var notice: (@Sendable () -> Void)?
    /// « Actualiser » demandé : chaque liste est retéléchargée une fois à sa prochaine ouverture.
    private var refreshing = false
    private var refreshed = Set<List>()
    /// Déconnexion : plus rien n'est écrit dans le cache effacé.
    private var closed = false

    private let guide: GuideSource

    init(source: Source, http: HTTPClient = .shared, cacheBase: URL? = nil) {
        self.source = source
        self.http = http
        self.cache = DiskCache(namespace: source.cacheKey, base: cacheBase)
        xtream = source.xtream.map { XtreamClient(account: $0, http: http) }
        guide = GuideSource(source: source, http: http, cache: cache)
    }

    /// Prévenu quand une mise à jour derrière l'écran a changé au moins une liste : il suffit de la redemander.
    func onListsUpdated(_ body: @escaping @Sendable () -> Void) { notice = body }

    /// Format du direct (« ts » ou « m3u8 ») d'après le compte.
    var liveExtension: String { account?.liveExtension ?? "ts" }

    /// Source quittée : plus aucune mise à jour. `erase` : ses listes sont aussi effacées de l'appareil.
    func close(erase: Bool = true) {
        closed = true
        for t in updates.values { t.cancel() }
        updates = [:]
        notice = nil
        slots = [:]; liveMemo = nil
        let guide = self.guide
        Task { await guide.close() }
        if erase { cache.clear() }
    }

    /// Mémoire réclamée par le système : films et séries seront relus sur l'appareil à leur prochaine ouverture.
    func releaseMemory() {
        for key in slots.keys {
            switch key {
            case .movies, .series: slots[key] = nil
            default: break
            }
        }
    }

    // ───────────────────────────── Compte ─────────────────────────────

    /// Vérifie le compte Xtream (échéance, connexions…). Sans effet pour une playlist.
    @discardableResult
    func checkAccount() async throws -> AccountInfo? {
        guard let xtream else { return nil }
        let info = try await xtream.authenticate()
        account = info
        if info.clock.isKnown, let data = try? JSONEncoder().encode(info.clock), !closed { cache.write(Repository.clockName, data) }
        if !info.isActive { throw FluxError.accountInactive(status: info.status, expiry: info.expiry) }
        return info
    }

    // ───────────────────────────── Listes du fournisseur ─────────────────────────────

    /// Une liste = une réponse du serveur, gardée dans un fichier.
    private enum List: Hashable, Sendable {
        case liveCategories, channels, movieCategories, seriesCategories
        /// Films ou séries d'une catégorie ; nil : tous.
        case movies(String?), series(String?)
        case playlist

        var file: String {
            switch self {
            case .liveCategories: return "live_categories.json"
            case .channels: return "live_streams.json"
            case .movieCategories: return "vod_categories.json"
            case .seriesCategories: return "series_categories.json"
            case .movies(let c): return "vod_\(c ?? "all").json"
            case .series(let c): return "series_\(c ?? "all").json"
            case .playlist: return "playlist.m3u"
            }
        }

        /// Demande faite au serveur (compte Xtream).
        var request: (action: String, parameters: [(String, String)], timeout: TimeInterval) {
            func category(_ c: String?) -> [(String, String)] { c.map { [("category_id", $0)] } ?? [] }
            switch self {
            case .liveCategories: return ("get_live_categories", [], 45)
            case .channels: return ("get_live_streams", [], 90)
            case .movieCategories: return ("get_vod_categories", [], 45)
            case .seriesCategories: return ("get_series_categories", [], 45)
            case .movies(let c): return ("get_vod_streams", category(c), c == nil ? 180 : 90)
            case .series(let c): return ("get_series", category(c), c == nil ? 180 : 90)
            case .playlist: return ("", [], 120)
            }
        }

        /// Une catégorie peut se vider ; une liste entière qui revient vide est une panne.
        var mayBecomeEmpty: Bool {
            switch self {
            case .movies(let c), .series(let c): return c != nil
            default: return false
            }
        }
    }

    /// Réponse lue, et ce qu'elle vaut.
    private struct Answer<Value: Sendable>: Sendable {
        enum Quality {
            /// Entière, avec du contenu.
            case full
            /// Entière et vide.
            case empty
            /// Coupée en route, ou rien du tout : montrée faute de mieux, jamais gardée.
            case partial
            /// Page d'erreur.
            case unusable
        }
        var value: Value
        var quality: Quality
    }

    private typealias Reader<Value: Sendable> = @Sendable (Data) -> Answer<Value>

    /// Liste demandée, avec l'erreur rencontrée si c'est une ancienne copie qui est rendue.
    private struct Loaded<Value: Sendable>: Sendable {
        var value: Value
        var failure: FluxError?
    }

    private enum Fetched<Value: Sendable>: Sendable {
        case new(Value)
        /// La même qu'avant.
        case unchanged
        /// Panne ou réponse inutilisable : l'ancienne copie reste.
        case kept(FluxError)
    }

    private static func reader<T: Sendable>(_ parse: @escaping @Sendable (Data) -> [T]) -> Reader<[T]> {
        { data in
            let list = parse(data), scan = JSON.scan(data)
            if !list.isEmpty { return Answer(value: list, quality: scan.isComplete ? .full : .partial) }
            if scan.isBlank { return Answer(value: [], quality: .partial) }
            return Answer(value: [], quality: scan.isList && scan.isComplete && scan.items == 0 ? .empty : .unusable)
        }
    }

    private static let categoriesReader = reader { XtreamParse.categories($0) }
    private static let channelsReader = reader { XtreamParse.liveStreams($0) }
    private static let moviesReader = reader { XtreamParse.vodStreams($0) }
    private static let seriesReader = reader { XtreamParse.series($0) }

    private static let playlistReader: Reader<M3UCatalog> = { data in
        // Playlist telle que reçue (gzip compris) → chaînes, films et séries
        let body = Gzip.isGzip(data) ? (Gzip.decompress(data) ?? Data()) : data
        var catalog = M3U.catalog(from: String(decoding: body, as: UTF8.self))
        catalog.live = catalog.live.marked(adult: catalog.liveCategories.adultIds)
        catalog.movies = catalog.movies.marked(adult: catalog.vodCategories.adultIds)
        catalog.series = catalog.series.marked(adult: catalog.seriesCategories.adultIds)
        return Answer(value: catalog, quality: catalog.isEmpty ? .unusable : .full)
    }

    /**
     Liste gardée en mémoire, sinon relue sur l'appareil (même ancienne : mise à jour derrière), sinon téléchargée.
     `force` : téléchargée tout de suite ; l'ancienne copie sert si le serveur échoue.
     */
    private func load<Value: Sendable>(_ key: List, force: Bool, _ reader: @escaping Reader<Value>) async throws -> Loaded<Value> {
        if !force, !(refreshing && !refreshed.contains(key)), let value: Value = await known(key, reader) {
            if let s = slots[key], s.staleAt < Date() { updateBehind(key) }
            return Loaded(value: value)
        }
        switch try await download(key, reader) {
        case .new(let value): return Loaded(value: value)
        case .unchanged:
            if let value: Value = await known(key, reader) { return Loaded(value: value) }
            throw FluxError.unexpectedResponse
        case .kept(let error):
            if let value: Value = await known(key, reader) { return Loaded(value: value, failure: error) }
            throw error
        }
    }

    private func known<Value: Sendable>(_ key: List, _ reader: @escaping Reader<Value>) async -> Value? {
        if let value = slots[key]?.value as? Value { return value }
        if let running = reads[key] as? Task<Value?, Never> { return await running.value }
        let cache = self.cache
        let task = Task.detached(priority: .userInitiated) { () -> Value? in
            guard let data = cache.readAny(key.file) else { return nil }
            let answer = reader(data)
            return answer.quality == .full || answer.quality == .empty ? answer.value : nil     // sinon : retéléchargée
        }
        reads[key] = task
        let value = await task.value
        reads[key] = nil
        // Une version plus récente a pu arriver pendant la lecture
        if let newer = slots[key]?.value as? Value { return newer }
        if let value, !closed { keep(key, value, staleAt: (cache.date(key.file) ?? .distantPast).addingTimeInterval(Repository.catalogMaxAge)) }
        return value
    }

    private func keep(_ key: List, _ value: any Sendable, staleAt: Date) {
        versions += 1
        slots[key] = Slot(value: value, staleAt: staleAt, version: versions)
    }

    private func download<Value: Sendable>(_ key: List, _ reader: @escaping Reader<Value>) async throws -> Fetched<Value> {
        if let running = downloads[key] as? Task<Fetched<Value>, Error> { return try await running.value }
        let task = Task { try await self.fetch(key, reader) }
        downloads[key] = task
        defer { downloads[key] = nil }
        return try await task.value
    }

    private func fetch<Value: Sendable>(_ key: List, _ reader: @escaping Reader<Value>) async throws -> Fetched<Value> {
        let name = key.file, cache = self.cache
        let hadOld = slots[key] != nil || cache.exists(name)
        do {
            let data = try await body(of: key)
            // Lecture à part : l'app reste disponible pendant l'analyse d'une grande liste
            let answer = await Task.detached(priority: .userInitiated) { () -> Answer<Value>? in
                data == cache.readAny(name) ? nil : reader(data)
            }.value
            if closed { throw CancellationError() }
            if refreshing { refreshed.insert(key) }
            guard let answer else {
                cache.touch(name, Date())
                slots[key]?.staleAt = Date().addingTimeInterval(Repository.catalogMaxAge)
                return .unchanged
            }
            switch answer.quality {
            case .full,
                 .empty where !hadOld || key.mayBecomeEmpty:
                cache.write(name, data)
                keep(key, answer.value, staleAt: Date().addingTimeInterval(Repository.catalogMaxAge))
                if key == .playlist { await guide.refresh() }                           // chaînes ajoutées : guide relu
                return .new(answer.value)
            case .partial where !hadOld:
                keep(key, answer.value, staleAt: Date().addingTimeInterval(Repository.retryDelay))
                return .new(answer.value)
            default:
                throw key == .playlist ? FluxError.emptyPlaylist : FluxError.unexpectedResponse
            }
        } catch {
            if closed { throw CancellationError() }
            guard hadOld else { throw error }
            if refreshing { refreshed.insert(key) }
            return keptOld(key, (error as? FluxError) ?? .network(error.localizedDescription))
        }
    }

    private func keptOld<Value: Sendable>(_ key: List, _ failure: FluxError) -> Fetched<Value> {
        let next = Date().addingTimeInterval(Repository.retryDelay)
        cache.touch(key.file, next.addingTimeInterval(-Repository.catalogMaxAge))
        slots[key]?.staleAt = next
        return .kept(failure)
    }

    private func body(of key: List) async throws -> Data {
        if key == .playlist {
            guard case .playlist(let address, _) = source, let url = URL(string: address) else { throw FluxError.badAddress }
            return try await http.data(url, timeout: key.request.timeout)
        }
        let r = key.request
        return try await raw(r.action, r.parameters, timeout: r.timeout)
    }

    // ───────────────────────────── Mises à jour derrière l'écran ─────────────────────────────

    private func updateBehind(_ key: List) {
        guard updates[key] == nil, !closed, source != .demo else { return }
        updates[key] = Task { [weak self] in await self?.update(key) }
    }

    private func update(_ key: List) async {
        let changed: Bool
        switch key {
        case .liveCategories, .movieCategories, .seriesCategories: changed = await isNew(key, Repository.categoriesReader)
        case .channels: changed = await isNew(key, Repository.channelsReader)
        case .movies: changed = await isNew(key, Repository.moviesReader)
        case .series: changed = await isNew(key, Repository.seriesReader)
        case .playlist: changed = await isNew(key, Repository.playlistReader)
        }
        updates[key] = nil
        if changed { noticeDue = true }
        // Un seul avis pour des mises à jour simultanées
        if updates.isEmpty, noticeDue, !closed {
            noticeDue = false
            notice?()
        }
    }

    private func isNew<Value: Sendable>(_ key: List, _ reader: @escaping Reader<Value>) async -> Bool {
        guard let result = try? await download(key, reader) else { return false }
        if case .new = result { return true }
        return false
    }

    /// Retour dans l'app : les listes ouvertes qui ont plus de 12 h sont mises à jour derrière.
    func refreshStale() {
        for (key, slot) in slots where slot.staleAt < Date() { updateBehind(key) }
    }

    /**
     « Actualiser les listes » : chaînes et catégories (ou playlist) tout de suite, le reste à sa prochaine ouverture.
     Lève l'erreur du fournisseur s'il n'a pas répondu comme il faut ; les listes d'avant restent alors en place.
     */
    func refresh() async throws {
        guard source != .demo else { return }
        refreshing = true
        refreshed = []
        cache.touch("guide.txt", Date(timeIntervalSince1970: 0))
        await guide.refresh()
        guard source.xtream != nil else {
            if let e = try await loadPlaylist(force: true).failure { throw e }
            return
        }
        async let categories = load(.liveCategories, force: true, Repository.categoriesReader)
        async let channels = load(.channels, force: true, Repository.channelsReader)
        async let movies = load(.movieCategories, force: true, Repository.categoriesReader)
        async let series = load(.seriesCategories, force: true, Repository.categoriesReader)
        // Beaucoup de fournisseurs n'ont que des chaînes : l'absence de films ou de séries n'est pas un échec
        let others = [try? await movies, try? await series].compactMap { $0 }.filter { !$0.value.isEmpty }.compactMap(\.failure)
        let main = try await [categories.failure, channels.failure].compactMap { $0 }
        if let e = (main + others).first { throw e }
    }

    // ───────────────────────────── Playlist ─────────────────────────────

    private func loadPlaylist(force: Bool) async throws -> Loaded<M3UCatalog> {
        guard case .playlist(_, let own) = source else { return Loaded(value: Demo.catalog) }
        var p = try await load(.playlist, force: force, Repository.playlistReader)
        // Guide indiqué avec la source : il passe avant ceux de la playlist
        if let own, !own.isEmpty { p.value.guides = M3U.guideURLs(own) }
        return p
    }

    // ───────────────────────────── Direct ─────────────────────────────

    func live(force: Bool = false) async throws -> LiveCatalog {
        guard source.xtream != nil else {
            let p = try await loadPlaylist(force: force).value
            return LiveCatalog(categories: p.liveCategories, channels: p.live)
        }
        // Sans les catégories, le filtre des contenus pour adultes ne marcherait pas : les deux sont nécessaires
        async let categories = load(.liveCategories, force: force, Repository.categoriesReader)
        async let streams = load(.channels, force: force, Repository.channelsReader)
        var cats = try await categories.value
        let channels = try await streams.value
        let versions = (slots[.liveCategories]?.version ?? 0, slots[.channels]?.version ?? 0)
        if let memo = liveMemo, memo.categories == versions.0, memo.channels == versions.1 { return memo.live }
        // Chaînes sans catégorie connue : regroupées dans « Autres »
        let known = Set(cats.map(\.id))
        if channels.contains(where: { !known.contains($0.categoryId) }) {
            cats.append(Category(id: "", rawName: T("Autres", "Other")))
        }
        let live = LiveCatalog(categories: cats, channels: channels.marked(adult: cats.adultIds))
        liveMemo = (versions.0, versions.1, live)
        return live
    }

    // ───────────────────────────── Films ─────────────────────────────

    func vodCategories(force: Bool = false) async throws -> [Category] {
        guard source.xtream != nil else { return try await loadPlaylist(force: force).value.vodCategories }
        return try await load(.movieCategories, force: force, Repository.categoriesReader).value
    }

    func movies(category: String, force: Bool = false) async throws -> [Movie] {
        guard source.xtream != nil else { return try await loadPlaylist(force: force).value.movies.filter { $0.categoryId == category } }
        return await marked(.movies(category), try await load(.movies(category), force: force, Repository.moviesReader).value, .movieCategories)
    }

    /// Tous les films (recherche, nouveautés). Une seule requête, mise en cache.
    func allMovies(force: Bool = false) async throws -> [Movie] {
        guard source.xtream != nil else { return try await loadPlaylist(force: force).value.movies }
        return await marked(.movies(nil), try await load(.movies(nil), force: force, Repository.moviesReader).value, .movieCategories)
    }

    func movieInfo(_ movie: Movie) async throws -> MovieInfo? {
        if case .demo = source { return Demo.movieInfo[movie.id] }
        guard source.xtream != nil, let sid = movie.streamId, movie.url == nil else { return nil }
        let name = "vodinfo_\(sid).json"
        if let d = cache.read(name, maxAge: 7 * 86_400), let i = XtreamParse.vodInfo(d) { return i }
        do {
            let data = try await raw("get_vod_info", [("vod_id", sid)])
            if let info = XtreamParse.vodInfo(data) {
                if !closed { cache.write(name, data) }
                return info
            }
        } catch {
            // Hors ligne : la dernière fiche connue, même ancienne
            guard cache.exists(name) else { throw error }
        }
        return cache.readAny(name).flatMap(XtreamParse.vodInfo)
    }

    // ───────────────────────────── Séries ─────────────────────────────

    func seriesCategories(force: Bool = false) async throws -> [Category] {
        guard source.xtream != nil else { return try await loadPlaylist(force: force).value.seriesCategories }
        return try await load(.seriesCategories, force: force, Repository.categoriesReader).value
    }

    func series(category: String, force: Bool = false) async throws -> [Series] {
        guard source.xtream != nil else { return try await loadPlaylist(force: force).value.series.filter { $0.categoryId == category } }
        return await marked(.series(category), try await load(.series(category), force: force, Repository.seriesReader).value, .seriesCategories)
    }

    func allSeries(force: Bool = false) async throws -> [Series] {
        guard source.xtream != nil else { return try await loadPlaylist(force: force).value.series }
        return await marked(.series(nil), try await load(.series(nil), force: force, Repository.seriesReader).value, .seriesCategories)
    }

    /// Contenus des catégories pour adultes marqués comme tels ; la liste marquée remplace celle en mémoire (pas de double).
    private func marked<T: Categorized & Sendable>(_ key: List, _ list: [T], _ categories: List) async -> [T] {
        let version = slots[key]?.version
        guard let known = try? await load(categories, force: false, Repository.categoriesReader).value else { return list }
        let out = list.marked(adult: known.adultIds)
        if slots[key]?.version == version { slots[key]?.value = out }
        return out
    }

    /// Fiche d'une série. Une fiche sans épisode n'est jamais gardée ; `force` : « Réessayer ».
    func seriesDetails(_ s: Series, force: Bool = false) async throws -> SeriesDetails {
        if s.episodes != nil { return M3U.details(of: s) }
        guard source.xtream != nil else {
            // Série ouverte depuis un favori : ses épisodes sont dans la playlist
            guard let full = try await loadPlaylist(force: false).value.series.first(where: { $0.id == s.id }) else { throw FluxError.gone }
            return M3U.details(of: full)
        }
        let name = "seriesinfo_\(s.seriesId).json"
        var details: SeriesDetails?
        if !force, let d = cache.read(name, maxAge: 6 * 3600) { details = XtreamParse.seriesInfo(d) }
        if details?.seasons.isEmpty ?? true {
            var failure: Error?
            do {
                let data = try await raw("get_series_info", [("series_id", s.seriesId)])
                details = XtreamParse.seriesInfo(data)
                if details?.seasons.isEmpty == false, !closed { cache.write(name, data) }
            } catch { failure = error }
            // Panne : la dernière fiche connue, même ancienne
            if details?.seasons.isEmpty ?? true, let old = cache.readAny(name).map(XtreamParse.seriesInfo), !old.seasons.isEmpty { details = old }
            if let failure, details?.seasons.isEmpty ?? true { throw failure }
        }
        var d = details ?? SeriesDetails()
        if d.cover == nil { d.cover = s.cover }
        if d.plot == nil { d.plot = s.plot }
        return d
    }

    // ───────────────────────────── Contenus enregistrés ─────────────────────────────

    /**
     Favori ou reprise d'une playlist, avec l'adresse actuelle du même contenu : celle qui a été enregistrée porte
     souvent un jeton périmé. Rendu tel quel si la playlist ne le contient plus (ou pour un compte Xtream).
     */
    func current(_ ref: ContentRef) async -> ContentRef {
        guard case .playlist = source, let p = try? await loadPlaylist(force: false).value else { return ref }
        var found: (url: String?, agent: String?)?
        switch ref.kind {
        case .live: found = p.live.first { $0.id == ref.id }.map { ($0.url, $0.userAgent) }
        case .movie: found = p.movies.first { $0.id == ref.id }.map { ($0.url, $0.userAgent) }
        case .episode:
            let of = p.series.filter { ref.seriesId == nil || $0.seriesId == ref.seriesId }
            found = of.lazy.compactMap { $0.episodes?.first { $0.id == ref.id } }.first.map { ($0.url, $0.userAgent) }
        case .series, .other: break
        }
        guard let found, let url = found.url else { return ref }
        var out = ref
        out.url = url
        out.userAgent = found.agent
        return out
    }

    // ───────────────────────────── Guide TV ─────────────────────────────

    private var playlistOfGuide: GuideSource.Playlist { { [weak self] in
        guard let self else { throw CancellationError() }
        return try await self.loadPlaylist(force: false).value
    } }

    /// Programmes d'une chaîne, en cours et à venir.
    func programmes(for channel: LiveChannel) async -> [Programme] { await guide.programmes(for: channel, playlistOfGuide) }

    /// Programmes d'une chaîne sur une période, passés compris (guide, programme du jour, replay).
    func programmes(for channel: LiveChannel, from: Date, to: Date) async -> [Programme] {
        await guide.programmes(for: channel, from: from, to: to, playlistOfGuide)
    }

    /// Pourquoi la réponse qu'on vient d'avoir est vide.
    func guideGap(for channel: LiveChannel) async -> GuideGap { await guide.gap(for: channel) }

    // ───────────────────────────── Replay ─────────────────────────────

    private static let clockName = "serveur.json"

    /// Fuseau du serveur, d'après le compte vérifié, sinon d'après la dernière vérification (démarrage hors ligne).
    private func serverTimeZone() async -> TimeZone {
        if account == nil, !cache.exists(Repository.clockName) { _ = try? await checkAccount() }
        if let clock = account?.clock, clock.isKnown { return clock.timeZone }
        return (cache.readAny(Repository.clockName).flatMap { try? JSONDecoder().decode(ServerClock.self, from: $0) } ?? ServerClock()).timeZone
    }

    /**
     Programme passé, ou « depuis le début » de celui en cours. `from` : minute demandée après un déplacement (les serveurs
     envoient souvent le replay sans dire sa taille : on ne peut pas s'y déplacer, on le rouvre plus loin). Nil : impossible.
     */
    func replay(_ channel: LiveChannel, _ programme: Programme, from: Date? = nil, now: Date = Date()) async -> PlayItem? {
        guard programme.stop > programme.start else { return nil }
        let start = max(programme.start, from ?? programme.start), url: URL?
        if case .demo = source {
            url = Demo.mediaURL(for: channel.ref(group: nil), in: .main)
        } else if let sid = channel.streamId, let account = source.xtream {
            url = account.timeshiftURL(sid, start: start, minutes: Catchup.minutes(from: start, to: programme.stop), serverTimeZone: await serverTimeZone())
        } else if let live = channel.url, let template = channel.catchup {
            url = Catchup.url(live: live, template, start: start, stop: programme.stop, now: now).flatMap { URL(string: $0) }
        } else {
            url = nil
        }
        guard let url, url.scheme != nil else { return nil }
        let ref = ContentRef(id: Ids.replay(channel.id, start: programme.start), kind: .live, name: programme.title, image: channel.logo,
                             group: channel.name, tvgId: channel.tvgId, num: channel.num, category: channel.categoryId,
                             adult: channel.isAdult ? true : nil)
        return PlayItem(ref: ref, url: url, title: programme.title,
                        subtitle: "\(channel.name) · \(Format.hours(programme))",
                        artwork: channel.logo, isLive: false, userAgent: channel.userAgent, startAt: nil,
                        replay: Replay(channel: channel, programme: programme, from: start))
    }

    // ───────────────────────────── Outils ─────────────────────────────

    private func raw(_ action: String, _ params: [(String, String)] = [], timeout: TimeInterval = 45) async throws -> Data {
        guard let account = source.xtream, let url = account.apiURL(action, params) else { throw FluxError.badAddress }
        return try await http.data(url, timeout: timeout)
    }
}
