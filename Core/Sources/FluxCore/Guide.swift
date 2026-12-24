import Foundation

/// Pourquoi le guide n'a rien pour une chaîne.
enum GuideGap: Equatable, Sendable {
    /// Le guide ne la connaît pas, ou ne dit rien de ces heures.
    case notListed
    /// Pas de réponse utile du fournisseur.
    case unavailable
    /// La playlist n'a pas de guide.
    case noGuide

    var title: String {
        switch self {
        case .notListed: return T("Programme non communiqué", "No programme info")
        case .unavailable: return T("Programme indisponible pour l’instant", "Schedule unavailable right now")
        case .noGuide: return T("Pas de guide TV", "No TV guide")
        }
    }

    /// Ce qu'on peut y faire.
    var advice: String {
        switch self {
        case .notListed: return T("Ton fournisseur ne donne pas de programme pour cette chaîne.", "Your provider doesn’t list a schedule for this channel.")
        case .unavailable: return T("Le serveur n’a pas répondu. Nouvel essai dans quelques minutes.", "The server didn’t respond. Trying again in a few minutes.")
        case .noGuide: return T("Ta playlist n’a pas de guide TV. Pour en ajouter un\u{A0}: Réglages, «\u{A0}Changer de source\u{A0}», «\u{A0}Playlist M3U\u{A0}».",
                                "Your playlist has no TV guide. To add one: Settings, “Change source”, “M3U playlist”.")
        }
    }
}

/**
 Guide TV d'une source.

 Compte Xtream : une demande par chaîne, gardée 20 min en mémoire. « En cours et à suivre » (petite réponse) et guide complet, avec
 les programmes passés (grille, replay). Playlist : ses guides XMLTV, téléchargés dans un fichier, triés une fois pour toutes et
 rangés sur l'appareil (`GuideFile`) ; ils servent tout de suite, même anciens, et sont refaits derrière toutes les 6 h.
 */
actor GuideSource {
    /// Programme d'une chaîne Xtream : redemandé au plus toutes les 20 min.
    static let channelMaxAge: TimeInterval = 20 * 60
    /// Guide de playlist : refait au plus toutes les 6 h.
    static let playlistMaxAge: TimeInterval = 6 * 3600
    /// Après un échec.
    static let retry: TimeInterval = 120
    /// Chaînes dont le guide complet reste en mémoire.
    static let channelsMax = 200
    /// Guides lus par playlist.
    static let guidesMax = 5
    static let requestsMax = 4

    private struct Entry {
        var list: [Programme]
        var until: Date
        var failed = false
        var used = 0
    }

    private let http: HTTPClient
    private let cache: DiskCache
    private let xtream: XtreamClient?
    private let isDemo: Bool

    private var short: [String: Entry] = [:]
    private var full: [String: Entry] = [:]
    private var running: [String: Task<[Programme], Never>] = [:]
    private var clock = 0
    /// Demandes en cours, et celles qui attendent leur tour.
    private var busy = 0
    private var line: [CheckedContinuation<Void, Never>] = []

    private var file: GuideFile?
    private var fileUntil = Date.distantPast
    private var opening: Task<Void, Never>?
    private var isUpdating = false
    private(set) var isMissing = false
    private var isFailing = false
    private var closed = false

    init(source: Source, http: HTTPClient, cache: DiskCache) {
        self.http = http
        self.cache = cache
        xtream = source.xtream.map { XtreamClient(account: $0, http: http) }
        isDemo = source == .demo
    }

    typealias Playlist = @Sendable () async throws -> M3UCatalog

    func close() {
        closed = true
        short = [:]; full = [:]; file = nil
    }

    /// « Actualiser » : tout sera redemandé (ce qui est connu sert en attendant).
    func refresh() {
        for k in short.keys { short[k]?.until = .distantPast }
        for k in full.keys { full[k]?.until = .distantPast }
        fileUntil = .distantPast
    }

    // ───────────────────────────── Demandes ─────────────────────────────

    /// En cours et à suivre.
    func programmes(for channel: LiveChannel, _ playlist: @escaping Playlist) async -> [Programme] {
        if isDemo { return Demo.programmes(for: channel.id) }
        guard let sid = channel.streamId, let xtream else { return await inFile(channel, playlist) }
        if let e = short[sid], Date() < e.until { return e.list }
        return await shared("short:" + sid) {
            let answer = await self.turn { try? await xtream.shortEPG(sid, limit: 10) }
            await self.keepShort(sid, answer)
            return await self.short[sid]?.list ?? []
        }
    }

    /// Programmes de la période, passés compris, prêts pour une grille.
    func programmes(for channel: LiveChannel, from: Date, to: Date, _ playlist: @escaping Playlist) async -> [Programme] {
        if isDemo { return Programme.window(Demo.programmes(for: channel.id, from: from, to: to), from: from, to: to) }
        guard let sid = channel.streamId, let xtream else {
            return Programme.window(await inFile(channel, playlist), from: from, to: to)
        }
        clock += 1
        full[sid]?.used = clock
        if let e = full[sid], Date() < e.until { return Programme.window(e.list, from: from, to: to) }
        let past = Double(min(channel.archiveDays, Catchup.maxDays)) * 86_400
        let list = await shared("full:" + sid) {
            let answer = await self.turn { try? await xtream.fullEPG(sid) }
            await self.keepFull(sid, answer, past: past)
            return await self.full[sid]?.list ?? []
        }
        return Programme.window(list, from: from, to: to)
    }

    /// À demander juste après une réponse vide.
    func gap(for channel: LiveChannel) -> GuideGap {
        if let sid = channel.streamId, xtream != nil {
            return full[sid]?.failed ?? short[sid]?.failed ?? false ? .unavailable : .notListed
        }
        if isDemo { return .notListed }
        return isMissing ? .noGuide : isFailing && file == nil ? .unavailable : .notListed
    }

    // ───────────────────────────── Compte Xtream ─────────────────────────────

    private func keepShort(_ sid: String, _ answer: [Programme]?) {
        let now = Date(), soon = now.addingTimeInterval(GuideSource.retry)
        guard let list = answer else {
            // Échec : le programme connu reste, nouvel essai dans deux minutes
            short[sid] = Entry(list: short[sid]?.list ?? [], until: soon, failed: true)
            return
        }
        // Redemandé plus tôt si la réponse s'arrête bientôt
        short[sid] = Entry(list: list, until: max(soon, min(now.addingTimeInterval(GuideSource.channelMaxAge), list.last?.stop ?? .distantFuture)))
    }

    private func keepFull(_ sid: String, _ answer: [Programme]?, past: TimeInterval) {
        let now = Date()
        guard let answer else {
            full[sid] = Entry(list: full[sid]?.list ?? [], until: now.addingTimeInterval(GuideSource.retry), failed: true, used: clock)
            return
        }
        let kept = Programme.window(answer, from: now.addingTimeInterval(-max(past, XMLTV.before)), to: now.addingTimeInterval(XMLTV.after + 86_400))
            .map { p in
                p.desc.map { $0.count > XMLTV.descriptionMax } ?? false
                    ? Programme(start: p.start, stop: p.stop, title: p.title, desc: p.desc.map { XMLTV.clip($0, XMLTV.descriptionMax) }, hasArchive: p.hasArchive) : p
            }
        full[sid] = Entry(list: kept, until: now.addingTimeInterval(GuideSource.channelMaxAge), used: clock)
        while full.count > GuideSource.channelsMax, let oldest = full.min(by: { $0.value.used < $1.value.used })?.key { full[oldest] = nil }
    }

    /// Une seule demande à la fois pour une même chose ; les autres attendent sa réponse.
    private func shared(_ key: String, _ work: @escaping @Sendable () async -> [Programme]) async -> [Programme] {
        if let t = running[key] { return await t.value }
        let t = Task { await work() }
        running[key] = t
        let list = await t.value
        running[key] = nil
        return list
    }

    /// Quatre demandes au plus en même temps : une grille entière ne noie pas le serveur.
    private func turn<T: Sendable>(_ work: @Sendable () async -> T) async -> T {
        if busy >= GuideSource.requestsMax { await withCheckedContinuation { line.append($0) } } else { busy += 1 }
        let result = await work()
        if line.isEmpty { busy -= 1 } else { line.removeFirst().resume() }
        return result
    }

    // ───────────────────────────── Playlist ─────────────────────────────

    private func inFile(_ channel: LiveChannel, _ playlist: @escaping Playlist) async -> [Programme] {
        if file == nil || Date() >= fileUntil {
            let task = opening ?? Task { await self.open(playlist) }
            opening = task
            if file == nil { await task.value }
        }
        guard let file else { return [] }
        if let id = channel.tvgId {
            let list = file.programmes(XMLTV.key(id))
            if !list.isEmpty { return list }
        }
        return file.programmes(XMLTV.nameKey(channel.rawName))
    }

    private static let fileName = "guide.txt"

    /// Ouvre le guide rangé sur l'appareil. Trop ancien, il sert quand même : le nouveau arrive derrière.
    private func open(_ playlist: Playlist) async {
        defer { opening = nil }
        guard !isUpdating else { return }
        let now = Date()
        guard let p = try? await playlist() else {
            // Sans playlist, pas de guide (l'erreur est affichée avec les chaînes)
            fileUntil = now.addingTimeInterval(GuideSource.retry)
            isFailing = true
            return
        }
        let guides = Array(p.guides.prefix(GuideSource.guidesMax)), channels = p.live
        isMissing = guides.isEmpty
        guard !guides.isEmpty else {
            file = nil
            fileUntil = now.addingTimeInterval(GuideSource.playlistMaxAge)
            return
        }
        let (wanted, signature) = await Task.detached(priority: .utility) { () -> (XMLTV.Wanted, String) in
            let w = XMLTV.Wanted(channels)
            return (w, w.signature + "-" + Hash.short(guides.joined(separator: "\n")))
        }.value
        guard !closed, !isUpdating else { return }
        let place = cache.url(GuideSource.fileName), written = cache.date(GuideSource.fileName)
        let known = GuideFile(place, signature: signature)
        // Déjà fait pour ces chaînes et ces adresses : rien à télécharger s'il a moins de 6 h
        if let known, let written, now < written.addingTimeInterval(GuideSource.playlistMaxAge) {
            file = known
            isFailing = false
            fileUntil = max(written.addingTimeInterval(GuideSource.playlistMaxAge), now.addingTimeInterval(60))
            return
        }
        // Le précédent, même d'une autre version de la playlist, sert pendant le téléchargement et si rien n'arrive
        if file == nil { file = known ?? GuideFile(place, signature: nil) }
        isUpdating = true
        fileUntil = now.addingTimeInterval(600)
        let update = Task { await self.update(guides, wanted, signature) }
        if file == nil { await update.value }
    }

    private func update(_ guides: [String], _ wanted: XMLTV.Wanted, _ signature: String) async {
        defer { isUpdating = false }
        let place = cache.url(GuideSource.fileName)
        var merged: [String: [Programme]] = [:], failures = 0
        for (i, address) in guides.enumerated() where !closed {
            guard let url = URL(string: address) else { failures += 1; continue }
            let raw = cache.url("guide-\(i).tmp")
            defer { try? FileManager.default.removeItem(at: raw) }
            do { try await http.download(url, to: raw, timeout: 60) } catch { failures += 1; continue }
            let part = await Task.detached(priority: .utility) { XMLTV.parse(file: raw, wanted) }.value
            // Une chaîne garde le programme du premier guide qui la connaît
            merged.merge(part) { first, _ in first }
        }
        guard !closed else { return }
        isFailing = merged.isEmpty
        guard !merged.isEmpty else {
            // Panne, page d'erreur : le guide précédent reste ; nouvel essai dans 2 min, ou une demi-heure si le serveur a répondu
            // (y compris au prochain lancement : pas un gros téléchargement inutile à chaque fois)
            let next = Date().addingTimeInterval(failures == guides.count ? GuideSource.retry : Repository.retryDelay)
            if failures < guides.count { cache.touch(GuideSource.fileName, next.addingTimeInterval(-GuideSource.playlistMaxAge)) }
            fileUntil = next
            return
        }
        let made = merged
        let fresh = await Task.detached(priority: .utility) { () -> GuideFile? in
            try? GuideFile.write(made, signature: signature, to: place)
            return GuideFile(place, signature: signature)
        }.value
        guard !closed else { return }
        if let fresh { file = fresh }
        fileUntil = Date().addingTimeInterval(GuideSource.playlistMaxAge)
    }
}
