import Foundation

/// Position de lecture d'un film ou d'un épisode.
struct PlaybackPosition: Codable, Hashable, Sendable {
    var position: Double
    var duration: Double
    var updated: Date

    var fraction: Double { duration > 0 ? min(1, max(0, position / duration)) : 0 }

    init(position: Double, duration: Double, updated: Date) {
        self.position = position; self.duration = duration; self.updated = updated
    }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        position = try c.decode(Double.self, forKey: .position)
        duration = ((try? c.decodeIfPresent(Double.self, forKey: .duration)) ?? nil) ?? 0
        updated = ((try? c.decodeIfPresent(Date.self, forKey: .updated)) ?? nil) ?? Date(timeIntervalSince1970: 0)
    }
}

/// Suite d'identifiants sans doublon, dans l'ordre d'ajout, avec recherche immédiate (milliers d'affiches à l'écran).
struct IdList: Codable, Sendable, Equatable {
    private(set) var ids: [String] = []
    private var index: Set<String> = []

    init(_ list: [String] = []) { for id in list { append(id) } }

    init(from decoder: Decoder) throws { self.init(try decoder.singleValueContainer().decode([Lossy<String>].self).compactMap(\.value)) }

    func encode(to encoder: Encoder) throws {
        var c = encoder.singleValueContainer()
        try c.encode(ids)
    }

    var count: Int { ids.count }
    func contains(_ id: String) -> Bool { index.contains(id) }

    mutating func append(_ id: String) { if index.insert(id).inserted { ids.append(id) } }
    mutating func remove(_ id: String) { if index.remove(id) != nil { ids.removeAll { $0 == id } } }

    /// Garde les `max` derniers ajoutés.
    mutating func trim(to max: Int) {
        guard ids.count > max else { return }
        for id in ids.prefix(ids.count - max) { index.remove(id) }
        ids.removeFirst(ids.count - max)
    }
}

/// Élément d'une liste enregistrée : illisible, il est ignoré sans faire perdre les autres.
struct Lossy<T: Decodable>: Decodable {
    let value: T?
    init(from decoder: Decoder) throws { value = try? T(from: decoder) }
}

/**
 Données personnelles pour UNE source : favoris, historique, reprises, contenus vus, épisodes suivants.
 Fonctions pures (testées sans appareil) ; l'enregistrement est fait par `LibraryStorage`.
 */
struct LibraryData: Codable, Sendable, Equatable {
    /// Films et épisodes gardés dans l'historique.
    static let historyMax = 60
    /// Chaînes gardées dans l'historique, à part : le zapping ne chasse plus les films et les épisodes.
    static let liveHistoryMax = 20
    static let watchedMax = 5000
    /// Reprises gardées (contenus commencés, jamais terminés) : les plus récentes.
    static let positionsMax = 500
    /// « Épisodes suivants » gardés (au-delà, ceux des séries sorties de l'historique partent).
    static let upNextMax = 100
    /// En dessous, on ne propose pas de reprise (début du film).
    static let resumeMinSeconds: Double = 15
    /// Au-delà de 95 %, le contenu est considéré comme vu (générique de fin).
    static let finishedRatio = 0.95
    /// Vu aussi s'il ne reste que le générique : au plus 180 s, et au plus 8 % de la durée.
    static let finishedTailSeconds: Double = 180
    static let finishedTailRatio = 0.08

    var favorites: [ContentRef] = [] { didSet { favoriteIds = Set(favorites.map(\.id)) } }
    /// Plus récent en premier.
    var history: [ContentRef] = []
    var positions: [String: PlaybackPosition] = [:]
    var watched = IdList()
    /// Épisode à regarder ensuite, par série : proposé dans « Continuer à regarder » quand l'épisode en cours est fini.
    var upNext: [String: ContentRef] = [:]
    var lastLiveId: String?
    /// « Mes pays et catégories », catégories masquées.
    var choices = CatalogChoices()
    /// Programmes à venir pour lesquels prévenir.
    var reminders: [Reminder] = []
    private var favoriteIds: Set<String> = []

    init() {}

    private enum CodingKeys: String, CodingKey { case favorites, history, positions, watched, upNext, lastLiveId, choices, reminders }

    /// Lecture tolérante : une rubrique absente (ancienne version) ou un élément abîmé ne fait perdre que lui-même.
    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        func refs(_ k: CodingKeys) -> [ContentRef] {
            (((try? c.decodeIfPresent([Lossy<ContentRef>].self, forKey: k)) ?? nil) ?? []).compactMap(\.value)
        }
        favorites = refs(.favorites)
        favoriteIds = Set(favorites.map(\.id))
        history = refs(.history)
        positions = (((try? c.decodeIfPresent([String: Lossy<PlaybackPosition>].self, forKey: .positions)) ?? nil) ?? [:]).compactMapValues(\.value)
        watched = ((try? c.decodeIfPresent(IdList.self, forKey: .watched)) ?? nil) ?? IdList()
        for r in refs(.upNext) { if let sid = r.seriesId, r.kind == .episode { upNext[sid] = r } }
        lastLiveId = (try? c.decodeIfPresent(String.self, forKey: .lastLiveId)) ?? nil
        choices = ((try? c.decodeIfPresent(CatalogChoices.self, forKey: .choices)) ?? nil) ?? CatalogChoices()
        reminders = (((try? c.decodeIfPresent([Lossy<Reminder>].self, forKey: .reminders)) ?? nil) ?? []).compactMap(\.value)
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(favorites, forKey: .favorites)
        try c.encode(history, forKey: .history)
        try c.encode(positions, forKey: .positions)
        try c.encode(watched, forKey: .watched)
        try c.encode(upNext.values.sorted { $0.id < $1.id }, forKey: .upNext)
        try c.encodeIfPresent(lastLiveId, forKey: .lastLiveId)
        if !choices.isEmpty { try c.encode(choices, forKey: .choices) }
        if !reminders.isEmpty { try c.encode(reminders, forKey: .reminders) }
    }

    var isEmpty: Bool { self == LibraryData() }

    /// « Tout effacer » : il ne reste que les choix de catégories (ce qui était masqué le reste).
    var cleared: LibraryData {
        var d = LibraryData()
        d.choices = choices
        return d
    }

    // ───────────────────────────── Favoris ─────────────────────────────

    func isFavorite(_ id: String) -> Bool { favoriteIds.contains(id) }

    /// Ajoute ou retire ; renvoie true si le contenu est maintenant en favori.
    @discardableResult
    mutating func toggleFavorite(_ ref: ContentRef) -> Bool {
        guard !Ids.isReplay(ref.id) else { return false }
        if isFavorite(ref.id) {
            favorites.removeAll { $0.id == ref.id }
            return false
        }
        favorites.append(ref)
        return true
    }

    /**
     Déplace un favori de `delta` places (négatif : vers le début) parmi les favoris du MÊME genre ; ceux des
     autres genres ne bougent pas. `among` : seuls comptent les favoris affichés (une chaîne masquée n'absorbe
     pas un déplacement). Renvoie false si rien n'a bougé (déjà au bout).
     */
    @discardableResult
    mutating func moveFavorite(_ id: String, by delta: Int, among shown: ((ContentRef) -> Bool)? = nil) -> Bool {
        guard delta != 0, let at = favorites.firstIndex(where: { $0.id == id }) else { return false }
        let kind = favorites[at].kind
        // Places occupées par les favoris concernés : ils y sont permutés, les autres gardent la leur
        let slots = favorites.indices.filter { favorites[$0].kind == kind && ($0 == at || shown?(favorites[$0]) ?? true) }
        guard let from = slots.firstIndex(of: at) else { return false }
        let to = min(max(from + delta, 0), slots.count - 1)
        guard to != from else { return false }
        var list = favorites
        let moved = list[at]
        if to > from {
            for k in from..<to { list[slots[k]] = list[slots[k + 1]] }
        } else {
            for k in stride(from: from, to: to, by: -1) { list[slots[k]] = list[slots[k - 1]] }
        }
        list[slots[to]] = moved
        favorites = list
        return true
    }

    func favorites(of kind: ContentKind) -> [ContentRef] { favorites.filter { $0.kind == kind } }

    // ───────────────────────────── Historique ─────────────────────────────

    /// Ajoute en tête de l'historique. Un replay n'y va jamais.
    mutating func addHistory(_ ref: ContentRef) {
        guard !Ids.isReplay(ref.id) else { return }
        history.removeAll { $0.id == ref.id }
        // Séries : un seul épisode par série dans l'historique (le plus récent)
        if ref.kind == .episode, let sid = ref.seriesId {
            history.removeAll { $0.kind == .episode && $0.seriesId == sid }
            // Un autre épisode de la série est lancé : l'« épisode suivant » proposé n'a plus lieu d'être
            if let next = upNext[sid], next.id != ref.id { upNext[sid] = nil }
        }
        history.insert(ref, at: 0)
        trimHistory()
        if ref.kind == .live { lastLiveId = ref.id }
    }

    /// Au plus 20 chaînes et 60 autres contenus, les plus récents.
    private mutating func trimHistory() {
        var live = 0, other = 0
        history = history.filter { ref in
            if ref.kind == .live { live += 1; return live <= LibraryData.liveHistoryMax }
            other += 1
            return other <= LibraryData.historyMax
        }
    }

    /// Retire un contenu de l'historique, avec sa reprise ; la proposition d'épisode suivant de sa série part aussi.
    mutating func removeHistory(_ id: String) {
        var series = Set(history.filter { $0.id == id && $0.kind == .episode }.compactMap(\.seriesId))
        for (sid, next) in upNext where next.id == id { series.insert(sid) }
        for sid in series { upNext[sid] = nil }
        // Carte « épisode suivant » retirée : l'épisode terminé de la série quitte aussi la rangée
        history.removeAll { $0.id == id || ($0.kind == .episode && $0.seriesId.map(series.contains) ?? false) }
        positions[id] = nil
    }

    func recentLive(limit: Int = 12) -> [ContentRef] { Array(history.filter { $0.kind == .live }.prefix(limit)) }

    // ───────────────────────────── Épisode suivant ─────────────────────────────

    /// Épisode à proposer ensuite pour sa série (fin d'un épisode, ou épisode lancé puis quitté tout de suite).
    mutating func setUpNext(_ next: ContentRef) {
        guard next.kind == .episode, let sid = next.seriesId, !sid.isEmpty else { return }
        upNext[sid] = next
        guard upNext.count > LibraryData.upNextMax else { return }
        // Séries sorties de l'historique : leur carte ne s'affiche plus nulle part
        let shown = Set(history.compactMap(\.seriesId))
        for k in upNext.keys where !shown.contains(k) && k != sid { upNext[k] = nil }
    }

    func isUpNext(_ id: String) -> Bool { upNext.values.contains { $0.id == id } }

    // ───────────────────────────── Reprises ─────────────────────────────

    /**
     Contenu terminé : 95 % vus, ou plus que le générique (au plus 180 s et 8 % de la durée). Quitter pendant le
     générique ne laisse plus une reprise à 93 %.
     */
    static func isFinished(position: Double, duration: Double) -> Bool {
        guard duration > 0, position >= 0 else { return false }
        return position / duration >= finishedRatio || duration - position <= min(finishedTailSeconds, finishedTailRatio * duration)
    }

    /**
     Enregistre la position. Contenu terminé : il passe en « vu » et la reprise est effacée. Renvoie true si le
     contenu vient d'être terminé.
     */
    @discardableResult
    mutating func savePosition(_ ref: ContentRef, position: Double, duration: Double, now: Date = Date()) -> Bool {
        guard ref.kind != .live, !Ids.isReplay(ref.id), position.isFinite, duration.isFinite else { return false }
        if LibraryData.isFinished(position: position, duration: duration) {
            positions[ref.id] = nil
            markWatched(ref.id)
            return true
        }
        if position >= LibraryData.resumeMinSeconds {
            positions[ref.id] = PlaybackPosition(position: position, duration: max(0, duration), updated: now)
            // Au fil des années, les reprises abandonnées s'accumuleraient sans fin
            if positions.count > LibraryData.positionsMax {
                let extra = positions.count - LibraryData.positionsMax + 50
                for old in positions.sorted(by: { $0.value.updated < $1.value.updated }).prefix(extra) { positions[old.key] = nil }
            }
        }
        return false
    }

    /// Position de reprise (nil si rien à reprendre).
    func resume(_ id: String) -> PlaybackPosition? {
        guard let p = positions[id], p.position >= LibraryData.resumeMinSeconds else { return nil }
        return p
    }

    /**
     « Continuer à regarder », du plus récent au plus ancien : films et épisodes commencés, et pour une série
     dont l'épisode est fini, son épisode suivant. Une seule carte par série.
     */
    func continueWatching(limit: Int = 20) -> [ContentRef] {
        var out: [ContentRef] = []
        for h in history where h.kind != .live {
            if out.count >= limit { break }
            if resume(h.id) != nil { out.append(h) }
            else if h.kind == .episode, let sid = h.seriesId, let next = upNext[sid] { out.append(next) }
        }
        return out
    }

    // ───────────────────────────── Vus ─────────────────────────────

    func isWatched(_ id: String) -> Bool { watched.contains(id) }

    mutating func markWatched(_ id: String) {
        positions[id] = nil
        // Épisode proposé comme « suivant » maintenant vu : la proposition tombe
        for (sid, next) in upNext where next.id == id { upNext[sid] = nil }
        watched.append(id)
        watched.trim(to: LibraryData.watchedMax)
    }

    mutating func markUnwatched(_ id: String) { watched.remove(id) }

    // ───────────────────────────── Effacement (réglages) ─────────────────────────────

    /// Oublie l'historique, les reprises et les épisodes suivants (les favoris et les « vus » restent).
    mutating func clearHistory() {
        history = []; positions = [:]; upNext = [:]; lastLiveId = nil
    }

    /**
     Prochain épisode à regarder, les saisons 1, 2… avant les épisodes spéciaux (saison 0) : l'épisode commencé
     le plus récemment, s'il ne précède pas le dernier épisode vu (une vieille reprise ne passe pas avant un
     épisode terminé après elle) ; sinon le premier épisode non vu après le dernier vu.
     */
    func nextEpisode(in episodes: [Episode]) -> (episode: Episode, resume: PlaybackPosition?)? {
        let list = episodes.filter { $0.season > 0 } + episodes.filter { $0.season <= 0 }
        guard !list.isEmpty else { return nil }
        let regular = episodes.filter { $0.season > 0 }.count
        let lastWatched = list[..<regular].lastIndex { isWatched($0.id) } ?? -1
        let started = list[max(0, lastWatched)...].compactMap { e in resume(e.id).map { (e, $0) } }
            .max { $0.1.updated < $1.1.updated }
        if let s = started { return (s.0, s.1) }
        return list[(lastWatched + 1)...].first { !isWatched($0.id) }.map { ($0, nil) }
    }

    // ───────────────────────────── Réunion, mise à jour ─────────────────────────────

    /**
     Contenus enregistrés avant la 1.3, sans leur catégorie : elle est ajoutée quand ils sont retrouvés dans les listes,
     pour que le masquage des contenus pour adultes vaille aussi dans les favoris et les reprises.
     */
    mutating func complete(_ find: (ContentRef) -> (category: String, adult: Bool)?) {
        func done(_ r: ContentRef) -> ContentRef {
            guard r.category == nil, let f = find(r) else { return r }
            var r = r
            r.category = f.category
            if f.adult { r.adult = true }
            return r
        }
        func due(_ r: ContentRef) -> Bool { r.category == nil }
        if favorites.contains(where: due) { favorites = favorites.map(done) }
        if history.contains(where: due) { history = history.map(done) }
        if upNext.values.contains(where: due) { upNext = upNext.mapValues(done) }
    }

    /// Contenus de ces genres dont la catégorie n'a encore jamais été cherchée (voir `complete`).
    func uncategorized(_ kinds: Set<ContentKind>) -> [ContentRef] {
        (favorites + history + Array(upNext.values)).filter { $0.category == nil && kinds.contains($0.kind) }
    }

    /// Ajoute ce que contient une autre bibliothèque ; pour une même reprise, la plus récente gagne.
    mutating func merge(_ other: LibraryData) {
        favorites += other.favorites.filter { !isFavorite($0.id) }
        let known = Set(history.map(\.id))
        history += other.history.filter { !known.contains($0.id) }
        trimHistory()
        for (id, p) in other.positions where positions[id].map({ $0.updated < p.updated }) ?? !isWatched(id) { positions[id] = p }
        for id in other.watched.ids where positions[id] == nil { watched.append(id) }
        for (sid, next) in other.upNext where upNext[sid] == nil && !isWatched(next.id) { upNext[sid] = next }
        if lastLiveId == nil { lastLiveId = other.lastLiveId }
        choices.merge(other.choices)
        for r in other.reminders { addReminder(r) }
    }

    /**
     Identifiants de playlist « u:… » calculés jusqu'à la 1.2 avec les jetons de l'adresse : recalculés sans eux,
     d'après l'adresse enregistrée avec le contenu. Deux adresses différentes qui donneraient le même
     identifiant ne sont pas touchées.
     */
    mutating func updatePlaylistIds() {
        var map: [String: String] = [:], owner: [String: String] = [:], conflicts = Set<String>()
        for r in favorites + history + Array(upNext.values) {
            guard let url = r.url, r.id.hasPrefix("u:") else { continue }
            let id = Ids.fromURL(url)
            guard id != r.id else { continue }
            if let other = owner[id], other != url { conflicts.insert(id) }
            owner[id] = url
            map[r.id] = id
        }
        map = map.filter { !conflicts.contains($0.value) }
        guard !map.isEmpty else { return }
        func moved(_ refs: [ContentRef]) -> [ContentRef] {
            var seen = Set<String>()
            return refs.map { r in
                var r = r
                r.id = map[r.id] ?? r.id
                return r
            }.filter { seen.insert($0.id).inserted }
        }
        favorites = moved(favorites)
        history = moved(history)
        upNext = upNext.mapValues { moved([$0])[0] }
        for (old, new) in map {
            guard let p = positions.removeValue(forKey: old) else { continue }
            if positions[new].map({ $0.updated < p.updated }) ?? true { positions[new] = p }
        }
        watched = IdList(watched.ids.map { map[$0] ?? $0 })
        lastLiveId = lastLiveId.map { map[$0] ?? $0 }
    }
}

/**
 Bibliothèques de toutes les sources utilisées sur cet appareil. Chaque abonnement a la sienne : elle revient avec
 lui, et « live:123 » d'un fournisseur ne devient pas une autre chaîne chez un autre.
 */
struct LibraryArchive: Codable, Sendable, Equatable {
    static let formatVersion = 2

    /// Empreinte de la source (`Source.fingerprint`) → ses données.
    var sources: [String: LibraryData] = [:]
    /// Dernière utilisation de chaque source.
    var used: [String: Date] = [:]
    /// Données d'une version d'avant la 1.3, pas encore rattachées à une source.
    var legacy: LibraryData?

    init() {}

    private enum CodingKeys: String, CodingKey { case version, sources, used, legacy }

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        guard c.contains(.sources) || c.contains(.version) else {
            // Fichier de la 1.2 : une seule bibliothèque, à la racine
            var old = try LibraryData(from: decoder)
            old.updatePlaylistIds()
            legacy = old.isEmpty ? nil : old
            return
        }
        sources = (((try? c.decodeIfPresent([String: Lossy<LibraryData>].self, forKey: .sources)) ?? nil) ?? [:]).compactMapValues(\.value)
        used = ((try? c.decodeIfPresent([String: Date].self, forKey: .used)) ?? nil) ?? [:]
        legacy = (try? c.decodeIfPresent(LibraryData.self, forKey: .legacy)) ?? nil
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(LibraryArchive.formatVersion, forKey: .version)
        try c.encode(sources, forKey: .sources)
        try c.encode(used, forKey: .used)
        try c.encodeIfPresent(legacy, forKey: .legacy)
    }

    /// Bibliothèque d'une source. Les données d'avant la 1.3 vont à la première source ouverte (celles de la démo, à la démo).
    mutating func open(_ fingerprint: String, now: Date = Date()) -> LibraryData {
        var lib = sources[fingerprint] ?? LibraryData()
        if let old = legacy {
            let (demo, rest) = old.splitDemo()
            let mine = fingerprint == "demo" ? demo : rest
            let others = fingerprint == "demo" ? rest : demo
            lib.merge(mine)
            legacy = others.isEmpty ? nil : others
        }
        sources[fingerprint] = lib
        used[fingerprint] = now
        return lib
    }

    mutating func update(_ fingerprint: String, _ lib: LibraryData) { sources[fingerprint] = lib }

    /// Même abonnement à une nouvelle adresse : tout suit.
    mutating func move(from old: String, to new: String, now: Date = Date()) {
        guard old != new, let lib = sources.removeValue(forKey: old) else { return }
        var target = sources[new] ?? LibraryData()
        target.merge(lib)
        sources[new] = target
        used[old] = nil
        used[new] = now
    }

    /**
     Oublie la source la moins récemment utilisée, sauf `keep` (place limitée sur Apple TV) ; ses catégories masquées le
     restent. False s'il n'y a plus rien à oublier.
     */
    mutating func dropOldest(except keep: String?) -> Bool {
        guard let oldest = sources.filter({ $0.key != keep && $0.value != $0.value.cleared || $0.value.isEmpty && $0.key != keep }).keys
            .min(by: { (used[$0] ?? .distantPast) < (used[$1] ?? .distantPast) }), let rest = sources[oldest]?.cleared else { return false }
        sources[oldest] = rest.isEmpty ? nil : rest
        if rest.isEmpty { used[oldest] = nil }
        return true
    }
}

private extension LibraryData {
    /// Contenus de la démonstration d'un côté, le reste de l'autre.
    func splitDemo() -> (demo: LibraryData, rest: LibraryData) {
        func isDemo(_ id: String) -> Bool { id.hasPrefix("demo:") || id == "m3us:demo-open-movies" }
        func part(_ keep: (String) -> Bool) -> LibraryData {
            var d = LibraryData()
            d.favorites = favorites.filter { keep($0.id) }
            d.history = history.filter { keep($0.id) }
            d.positions = positions.filter { keep($0.key) }
            d.watched = IdList(watched.ids.filter(keep))
            d.upNext = upNext.filter { keep($0.value.id) }
            d.lastLiveId = lastLiveId.flatMap { keep($0) ? $0 : nil }
            return d
        }
        return (part(isDemo), part { !isDemo($0) })
    }
}
