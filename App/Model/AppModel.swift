import Foundation
import SwiftUI
import Combine

/// Ce que le lecteur doit ouvrir, avec son contexte (zapping, épisode suivant).
struct PlayerRequest: Identifiable {
    let id = UUID()
    var item: PlayItem
    /// Direct : liste des chaînes pour zapper (⬆⬇).
    var channels: [LiveChannel] = []
    var channelIndex: Int?
    /// Série : épisodes dans l'ordre, pour enchaîner (vides quand l'épisode est lancé depuis l'accueil : le lecteur les cherche).
    var episodes: [Episode] = []
    var series: Series?
}

/// Message bref en haut de l'écran.
struct Toast: Equatable {
    let text: String
    var isError = false
}

/// Programmes déjà connus (chaîne → liste), à part du reste : leur arrivée ne redessine que les lignes qui les montrent.
@MainActor
final class GuideStore: ObservableObject {
    @Published private(set) var programmes: [String: [Programme]] = [:]
    private var repo: Repository?
    private var asked = Set<String>()

    /// Nouvelle source, ou listes actualisées : les programmes seront redemandés.
    func use(_ repo: Repository?) {
        self.repo = repo
        programmes = [:]
        asked = []
    }

    /// Programmes d'une chaîne : chargés une fois à la demande (affichage des listes).
    func request(for channel: LiveChannel) {
        if let list = programmes[channel.id], (list.last?.stop ?? .distantPast) > Date() { return }
        guard let repo, asked.insert(channel.id).inserted else { return }
        Task {
            let list = await repo.programmes(for: channel)
            guard repo === self.repo else { return }
            if programmes[channel.id] != list { programmes[channel.id] = list }
            // Liste épuisée plus tard : on pourra la redemander
            asked.remove(channel.id)
        }
    }

    func nowNext(_ channel: LiveChannel) -> (now: Programme?, next: Programme?) {
        Programme.nowNext(programmes[channel.id] ?? [])
    }
}

/// État de l'app : source, catalogue du direct, lecture en cours.
@MainActor
final class AppModel: ObservableObject {
    enum Phase: Equatable { case launching, needsSetup, ready }

    /// Ce dont dépend un écran de listes : il se relit quand l'un des trois change.
    struct ListsKey: Hashable {
        let source: Source?
        let version: Int
        let filter: ContentFilter
    }

    @Published private(set) var phase: Phase = .launching
    @Published private(set) var source: Source?
    @Published private(set) var account: AccountInfo?
    /// Abonnement expiré, compte banni ou refusé : le message à montrer.
    @Published private(set) var accountProblem: String?
    /// Chaînes et catégories du direct, sans ce qui est masqué.
    @Published private(set) var live: LiveCatalog?
    @Published private(set) var liveLoading = false
    @Published private(set) var liveError: String?
    /// Augmente quand des listes ont été mises à jour.
    @Published private var listsVersion = 0
    @Published var player: PlayerRequest?
    @Published var toast: Toast?
    /// Écran « Changer de source » ouvert.
    @Published var changingSource = false
    /// Pavé du code parental à l'écran.
    @Published var codeRequest: CodeRequest?
    /// Suite prévue une fois le pavé refermé (deux écrans ne s'ouvrent pas l'un sur l'autre en même temps).
    private var afterCode: (() -> Void)?
    /// Le moment est venu d'inviter à noter l'app (iPhone et iPad).
    @Published var asksRating = false
    /// Mise en veille du lecteur.
    @Published private(set) var sleepTimer: SleepTimer?
    /// Rappel à montrer : le programme demandé avec « Me prévenir » commence.
    @Published private(set) var reminder: Reminder?
    /// Langue de l'interface : quand elle change, toute l'interface est refaite (voir `RootView`).
    @Published private(set) var language = Tr.language

    let library = LibraryStore()
    let settings = SettingsStore()
    let support = SupportStore()
    let guide = GuideStore()
    /// Chaîne à mettre dans le lecteur déjà ouvert.
    let zapRequest = PassthroughSubject<LiveChannel, Never>()
    /// Chaîne en direct à l'écran (tenu à jour par le lecteur).
    var channelOnScreen: String?
    private(set) var repo: Repository?
    /// Direct complet, contenus masqués compris : `live` en est refait quand le réglage change.
    private var allLive: LiveCatalog?
    private var liveTurn = 0
    /// Accès dont le direct est en train de charger.
    private var loading: Repository?
    private var accountCheckedAt = Date.distantPast
    private var toastTask: Task<Void, Never>?
    private var reminderTask: Task<Void, Never>?
    private let notices = Notices()
    /// Notification touchée avant que les chaînes soient là.
    private var channelToOpen: String?
    private var forwards: [AnyCancellable] = []
    /// Réglages rouverts après un changement de langue ou de couleurs (l'interface repart de l'accueil).
    private var reopenSettings = false
    /// La même chose, à la hauteur du Pack Soutien.
    private var reopenAtSupport = false

    init() {
        startFresh()
        // Favoris, reprises et réglages : tous les écrans se mettent à jour
        forwards = [
            library.objectWillChange.sink { [weak self] _ in self?.objectWillChange.send() },
            settings.objectWillChange.sink { [weak self] _ in self?.objectWillChange.send() },
            support.objectWillChange.sink { [weak self] _ in self?.objectWillChange.send() },
            settings.$hideAdult.dropFirst().removeDuplicates().sink { [weak self] _ in self?.filterChanged() },
            library.$data.map(\.choices).removeDuplicates().dropFirst().sink { [weak self] _ in self?.filterChanged() },
            library.$data.map(\.reminders).removeDuplicates().sink { [weak self] list in self?.updateNotices(list) },
            Timer.publish(every: 10, on: .main, in: .common).autoconnect().sink { [weak self] _ in self?.checkReminders() },
        ]
        support.onColors = { [weak self] asked in
            self?.reopenSettings = asked
            self?.reopenAtSupport = asked
        }
        notices.onOpen = { [weak self] id in
            self?.channelToOpen = id
            self?.openRemindedChannel()
        }
    }

    var listsKey: ListsKey { ListsKey(source: source, version: listsVersion, filter: filter) }

    /// Contenus masqués, pays gardés ou ordre des catégories changés : le direct est refait.
    private func filterChanged() {
        updateNotices(library.data.reminders)
        Task { if let all = allLive { await show(all) } }
    }

    // ───────────────────────────── Code parental ─────────────────────────────

    /// Action protégée par le code parental, s'il y en a un.
    func withCode(_ reason: String? = nil, _ action: @escaping () -> Void) {
        if settings.parentalCode == nil { action() } else { codeRequest = CodeRequest(reason: reason, onSuccess: action) }
    }

    func codeAccepted(_ request: CodeRequest) {
        afterCode = request.onSuccess
        codeRequest = nil
    }

    func codeClosed() {
        let next = afterCode
        afterCode = nil
        next?()
    }

    func changeSource() { withCode(T("Pour changer de source.", "To change the source.")) { [weak self] in self?.changingSource = true } }

    // ───────────────────────────── Démarrage, compte ─────────────────────────────

    /// Nouvelle installation : FluxTV repart de zéro, abonnement compris (le trousseau d'Apple, lui, garde ce que l'app y a mis).
    private func startFresh() {
        let d = UserDefaults.standard, key = "installed"
        guard !d.bool(forKey: key) else { return }
        d.set(true, forKey: key)
        // Mise à jour d'une version qui ne notait rien : ses réglages ou sa bibliothèque sont là, tout reste
        let known: Set = ["appLanguage", "lastTab", "hideAdult", "autoplayNext", "liveFormat", "networkCaching", "recentSearches", "webCacheEmptied", LibraryDefaults.key]
        let saved = Bundle.main.bundleIdentifier.flatMap(d.persistentDomain(forName:)) ?? [:]
        let file = LibraryFile.standard
        let isUpdate = !known.isDisjoint(with: saved.keys)
            || [file.url, file.oldURL].contains { $0.map { FileManager.default.fileExists(atPath: $0.path) } ?? false }
        if !isUpdate { SourceKeychain.delete() }
    }

    func start() {
        guard phase == .launching else { return }
        emptyOldWebCache()
        support.start()
        #if DEBUG
        if startForAutomatedTest() { return }
        #endif
        // Source choisie dans l'app, sinon compte intégré (copie personnelle). La démonstration
        // essayée avant d'installer la copie personnelle ne remplace pas le compte intégré.
        var source = SourceKeychain.load()
        if source == nil || source == .demo, let embedded = EmbeddedAccount.load() { source = embedded }
        if let saved = source {
            library.open(saved)
            use(saved)
            phase = .ready
            Task { await loadLive() }
            Task { await refreshAccount() }
        } else {
            phase = .needsSetup
        }
    }

    /// Cache web des versions d'avant, vidé une fois : FluxTV range maintenant ses listes lui-même.
    private func emptyOldWebCache() {
        let d = UserDefaults.standard, key = "webCacheEmptied"
        guard !d.bool(forKey: key) else { return }
        URLCache.shared.removeAllCachedResponses()
        d.set(true, forKey: key)
    }

    /// Retour dans l'app : listes de plus de 12 h mises à jour derrière l'écran, compte revérifié de temps en temps.
    func becameActive() {
        guard phase == .ready, let repo else { return }
        Task { await repo.refreshStale() }
        if live == nil { Task { await loadLive() } }
        if Date().timeIntervalSince(accountCheckedAt) > 6 * 3600 { Task { await refreshAccount() } }
    }

    /// Le système manque de mémoire : films et séries seront relus sur l'appareil.
    func releaseMemory() {
        guard let repo else { return }
        Task { await repo.releaseMemory() }
    }

    // ───────────────────────────── Langue ─────────────────────────────

    /// Premier lancement : langue choisie, l'app démarre.
    func chooseLanguage(_ language: Tr.Language) {
        Lang.save(language)
        self.language = language
        start()
    }

    /// Changement dans les réglages : les listes sont relues (noms fabriqués par l'app : démo,
    /// « Autres »…), puis toute l'interface est refaite dans la nouvelle langue.
    func changeLanguage(_ language: Tr.Language) {
        guard language != Tr.language else { return }
        Lang.save(language)
        if let s = source {
            let (info, problem, old) = (account, accountProblem, repo)
            use(s)
            account = info
            accountProblem = problem
            Task { await old?.close(erase: false) }
            Task { await loadLive() }
        }
        reopenSettings = true
        self.language = language
    }

    /// Interface refaite après un changement de langue ou de couleurs : faut-il rouvrir les réglages ?
    func takeReopenSettings() -> Bool {
        defer { reopenSettings = false }
        return reopenSettings
    }

    /// Réglages rouverts : faut-il descendre jusqu'au Pack Soutien ?
    func takeReopenAtSupport() -> Bool {
        defer { reopenAtSupport = false }
        return reopenAtSupport
    }

    #if DEBUG
    /// Essais automatiques : fiche ouverte depuis l'accueil.
    @Published var debugMovie: Movie?
    @Published var debugSeries: Series?

    /**
     Essais automatiques sur simulateur (jamais dans la version installée) :
     « -FluxTVDemo YES » ouvre la démonstration, « -FluxTVOpen <id> » ouvre la fiche d'un film ou
     d'une série, « -FluxTVPlay <id> » lance aussitôt un film ou une chaîne de la démonstration
     (« demo:tos », « m3us:demo-open-movies », « demo:bbb », « demo:live2 »…), et pour un film,
     « -FluxTVStartAt 60 » le reprend à la 60ᵉ seconde (captures pour l'App Store).
     */
    private func startForAutomatedTest() -> Bool {
        let d = UserDefaults.standard
        guard d.bool(forKey: "FluxTVDemo") else { return false }
        Task {
            try? await connect(.demo)
            if let id = d.string(forKey: "FluxTVOpen") {
                try? await Task.sleep(nanoseconds: 800_000_000)
                debugMovie = Demo.movies.first { $0.id == id }
                debugSeries = Demo.series.first { $0.id == id }
            }
            guard let id = d.string(forKey: "FluxTVPlay") else { return }
            if let m = Demo.movies.first(where: { $0.id == id }) {
                let at = d.double(forKey: "FluxTVStartAt")
                if at > 0 {
                    var ref = m.ref(group: nil)
                    if ref.image == nil { ref.image = m.poster }
                    library.savePosition(ref, position: at, duration: Double(Demo.movieInfo[m.id]?.durationSecs ?? 600))
                }
                play(movie: m, group: nil, fromStart: at <= 0)
            } else if let ch = Demo.channels.first(where: { $0.id == id }) {
                play(channel: ch, in: Demo.channels)
            }
        }
        return true
    }
    #endif

    /// Met en place une source ; `ready` : son accès, déjà vérifié.
    private func use(_ s: Source, _ ready: Repository? = nil) {
        let r = ready ?? Repository(source: s)
        source = s
        repo = r
        sessionLiveExtension = nil
        account = nil
        accountProblem = nil
        accountCheckedAt = .distantPast
        clearLive()
        guide.use(r)
        Task {
            await r.onListsUpdated { [weak self] in
                Task { @MainActor [weak self] in await self?.listsUpdated() }
            }
        }
    }

    private func clearLive() {
        liveTurn += 1
        allLive = nil
        live = nil
        liveError = nil
        loading = nil
        liveLoading = false
    }

    /**
     Vérifie la source puis l'enregistre. Celle d'avant n'est quittée qu'à ce moment-là : si la nouvelle ne fonctionne
     pas, une erreur lisible est levée et rien n'a changé.
     */
    func connect(_ s: Source) async throws {
        let candidate = Repository(source: s)
        switch s {
        case .xtream:
            try await candidate.checkAccount()
        case .playlist, .demo:
            let l = try await candidate.live(force: true)
            let vod = try await candidate.vodCategories()
            let series = try await candidate.seriesCategories()
            if l.channels.isEmpty && vod.isEmpty && series.isEmpty { throw FluxError.emptyPlaylist }
        }
        let info = await candidate.account
        try Task.checkCancellation()            // écran « Changer de source » refermé entre-temps
        let (old, oldRepo) = (source, repo)
        SourceKeychain.save(s)
        library.open(s, replacing: old)
        use(s, candidate)
        account = info
        accountCheckedAt = Date()
        phase = .ready
        changingSource = false
        if let oldRepo {
            // Même compte, nouveau mot de passe : les deux partagent les listes gardées sur l'appareil
            let erase = old?.cacheKey != s.cacheKey
            Task { await oldRepo.close(erase: erase) }
        }
        Task { await loadLive() }
    }

    /// Retire la source de cet appareil, avec ses listes. Ses favoris et ses reprises sont gardés pour son retour.
    func removeSource() {
        let old = repo
        Task { await old?.close() }
        SourceKeychain.delete()
        library.close()
        source = nil
        repo = nil
        account = nil
        accountProblem = nil
        sessionLiveExtension = nil
        clearLive()
        guide.use(nil)
        phase = .needsSetup
    }

    /// Échéance et état du compte. Une panne ou une coupure de réseau n'apprend rien : ce qu'on savait reste affiché.
    func refreshAccount() async {
        guard let repo, source?.xtream != nil else { return }
        accountCheckedAt = Date()
        var problem: String?
        do {
            try await repo.checkAccount()
        } catch {
            switch error as? FluxError {
            case .accountInactive, .authRefused, .http(401), .http(403): problem = FluxError.message(error)
            default:
                accountCheckedAt = .distantPast
                return
            }
        }
        let info = await repo.account
        guard repo === self.repo else { return }
        account = info ?? account
        accountProblem = problem
    }

    /// Actualise toutes les listes (chaînes, films, séries). Celles d'avant restent si le fournisseur ne répond pas.
    func refreshAll() async {
        guard let repo else { return }
        var failure: Error?
        do { try await repo.refresh() } catch { failure = error }
        guard repo === self.repo else { return }
        guide.use(repo)
        await listsUpdated()
        if let failure {
            showToast(T("Listes non actualisées\u{A0}: ", "Lists not refreshed: ") + FluxError.message(failure), isError: true)
        } else {
            showToast(T("Listes actualisées", "Lists refreshed"))
        }
    }

    /// Des listes ont changé derrière l'écran.
    private func listsUpdated() async {
        guard let repo else { return }
        if let all = try? await repo.live(), repo === self.repo { await show(all) }
        listsVersion += 1
    }

    // ───────────────────────────── Direct ─────────────────────────────

    func loadLive(force: Bool = false) async {
        guard let repo, loading !== repo, live == nil || force else { return }
        loading = repo
        liveLoading = true
        liveError = nil
        do {
            let all = try await repo.live(force: force)
            guard repo === self.repo else { return }
            await show(all)
        } catch {
            guard repo === self.repo else { return }
            liveError = FluxError.message(error)
        }
        guard repo === self.repo else { return }
        loading = nil
        liveLoading = false
        if live != nil { await completeLibrary(repo) }
    }

    /// Montre le direct, sans ce qui est masqué (tri fait hors de l'interface : des dizaines de milliers de chaînes).
    private func show(_ all: LiveCatalog) async {
        allLive = all
        library.follow(all.categories, .live)
        liveTurn += 1
        let turn = liveTurn, filter = self.filter
        let shown = await Task.detached(priority: .userInitiated) { all.filtered(filter) }.value
        guard turn == liveTurn else { return }
        live = shown
        liveError = nil
        openRemindedChannel()
        library.complete { r in r.kind == .live ? all.channel(r.id).map { ($0.categoryId, $0.isAdult) } : nil }
    }

    /// Films et séries enregistrés avant la 1.3 : leur catégorie est cherchée une seule fois, pour que le masquage vaille aussi
    /// dans les favoris et les reprises.
    private func completeLibrary(_ repo: Repository) async {
        typealias Known = [String: (category: String, adult: Bool)]
        func find<T: Categorized & Sendable>(_ list: [T], _ wanted: Set<String>, _ id: @escaping @Sendable (T) -> String) async -> Known {
            let search = Task.detached(priority: .utility) { () -> Known in
                Known(list.filter { wanted.contains(id($0)) }.map { (id($0), ($0.categoryId, $0.isAdult)) }, uniquingKeysWith: { a, _ in a })
            }
            return await search.value
        }
        let movies = Set(library.data.uncategorized([.movie]).map(\.id))
        if !movies.isEmpty, let all = try? await repo.allMovies() {
            let known = await find(all, movies) { $0.id }
            guard repo === self.repo else { return }
            library.complete { $0.kind == .movie ? known[$0.id] ?? ("", false) : nil }
        }
        let series = Set(library.data.uncategorized([.series, .episode]).compactMap(\.seriesId))
        if !series.isEmpty, let all = try? await repo.allSeries() {
            let known = await find(all, series) { $0.seriesId }
            guard repo === self.repo else { return }
            library.complete { [.series, .episode].contains($0.kind) ? $0.seriesId.flatMap { known[$0] } ?? ("", false) : nil }
        }
    }

    /// Ce qui ne doit apparaître nulle part, et les pays gardés.
    var filter: ContentFilter { ContentFilter(hideAdult: settings.hideAdult, choices: library.data.choices) }

    /// Catégories de films ou de séries à montrer, dans l'ordre choisi.
    func categories(_ kind: ContentKind, force: Bool = false) async throws -> [Category] {
        guard let repo else { return [] }
        let all = try await kind == .movie ? repo.vodCategories(force: force) : repo.seriesCategories(force: force)
        guard repo === self.repo else { return [] }
        library.follow(all, kind)
        return filter.shown(all, kind)
    }

    /// À dire sur une page vide quand seuls certains pays sont gardés : la source, elle, n'est peut-être pas vide.
    var countriesHint: String? {
        let kept = library.data.choices.countries
        return kept.isEmpty ? nil : T("Rien pour les pays que tu as gardés\u{A0}: ", "Nothing for the countries you kept: ") + ChoicesView.summary(kept) + ". "
            + T("Change-les dans Réglages › Mes pays et catégories.", "Change them in Settings › My countries and categories.")
    }

    /// Toutes les catégories du fournisseur, masquées comprises (réglages).
    func allCategories(_ kind: ContentKind) async throws -> [Category] {
        guard let repo else { return [] }
        let all: [Category]
        switch kind {
        case .live: all = try await repo.live().categories
        case .movie: all = try await repo.vodCategories()
        default: all = try await repo.seriesCategories()
        }
        guard repo === self.repo else { throw CancellationError() }
        library.follow(all, kind)
        return all
    }

    /// Catégories affichées en ce moment, dans l'ordre choisi (réglages).
    func shownCategories(_ kind: ContentKind) async throws -> [Category] {
        guard kind == .live else { return filter.shown(try await allCategories(kind), kind) }
        guard let repo else { return [] }
        let all = try await repo.live(), filter = self.filter
        return await Task.detached(priority: .userInitiated) { all.filtered(filter).categories }.value
    }

    /// Pays trouvés dans les listes, sans ce qui est masqué.
    func countries() async throws -> [Country.Count] {
        guard let repo else { return [] }
        let all = try await repo.live(), filter = self.filter.allCountries
        // Une source sans films ni séries a quand même ses pays
        let movies = (try? await repo.vodCategories()) ?? [], series = (try? await repo.seriesCategories()) ?? []
        guard repo === self.repo else { throw CancellationError() }
        return await Task.detached(priority: .userInitiated) {
            Country.detect(live: all.filtered(filter), movies: filter.shown(movies, .movie), series: filter.shown(series, .series))
        }.value
    }

    /// Catégorie masquée depuis une liste (appui long). La réafficher passe par le contrôle parental.
    func hideCategory(_ id: String, _ kind: ContentKind) {
        Task {
            guard let c = try? await allCategories(kind).first(where: { $0.id == id }) else { return }
            library.setChoices { $0.setHidden(true, c, kind) }
            showToast(T("«\u{A0}\(c.name)\u{A0}» masquée · réaffiche-la dans les réglages", "“\(c.name)” hidden · unhide it in Settings", "“\(c.name)” oculta · reexiba nas Configurações"))
        }
    }

    /// Filtre pour les films et les séries de toutes les catégories à la fois (recherche).
    func fullFilter() async throws -> ContentFilter {
        guard let repo, !filter.choices.isEmpty else { return filter }
        let movies = try await repo.vodCategories(), series = try await repo.seriesCategories()
        guard repo === self.repo else { throw CancellationError() }
        library.follow(movies, .movie)
        library.follow(series, .series)
        return filter.knowing(movies: movies, series: series)
    }

    /// Chaînes affichables : toutes, ou celles d'une catégorie.
    func channels(in categoryId: String? = nil) -> [LiveChannel] {
        guard let live else { return [] }
        return categoryId.map(live.channels(in:)) ?? live.channels
    }

    func categoryName(_ id: String) -> String? { live?.categoryName(id) }

    func channel(withId id: String) -> LiveChannel? { live?.channel(id) }

    /// Chaînes favorites (dans l'ordre choisi), puis chaînes récentes.
    var favoriteChannels: [LiveChannel] {
        library.data.favorites(of: .live).compactMap { channel(withId: $0.id) }
    }

    var recentChannels: [LiveChannel] {
        Array(library.data.recentLive(limit: LibraryData.liveHistoryMax).compactMap { channel(withId: $0.id) }.prefix(12))
    }

    /// Films ou séries favoris.
    func favorites(_ kind: ContentKind) -> [ContentRef] { library.data.favorites(of: kind).filter(filter.shows) }

    /// « Continuer à regarder ».
    var continueWatching: [ContentRef] {
        Array(library.data.continueWatching(limit: LibraryData.historyMax).filter(filter.shows).prefix(20))
    }

    // ───────────────────────────── Sauvegarde ─────────────────────────────

    /// Favoris, reprises, historique et « vus » de la source en place, sans rien de son compte.
    func makeBackup() -> Data? {
        guard let source else { return nil }
        return try? Backup.make(library.data, source: source, live: allLive?.categories ?? [],
                                tracks: Backup.Tracks(audio: settings.audioLanguage, subtitles: settings.subtitleLanguage))
    }

    /// Ajoute une sauvegarde à ce qui est déjà là. Nombre d'éléments lus ; nil : ce fichier n'en est pas une.
    func restoreBackup(_ data: Data) -> Int? {
        guard let source, let found = Backup.read(data, source: source, live: allLive?.categories ?? []) else { return nil }
        library.restore(found)
        settings.audioLanguage = settings.audioLanguage ?? found.tracks.audio
        settings.subtitleLanguage = settings.subtitleLanguage ?? found.tracks.subtitles
        return found.count
    }

    // ───────────────────────────── Lecture ─────────────────────────────

    /// Lecteur refermé après `seconds` de lecture. Ni la démo ni une copie personnelle n'invitent à noter l'app.
    func watched(_ seconds: Double, failed: Bool) {
        #if os(iOS)
        guard let source, source != .demo, EmbeddedAccount.load() == nil else { return }
        var usage = settings.rating
        let ask = usage.add(seconds, failed: failed)
        if ask { usage.asked = true }
        settings.rating = usage
        if ask { asksRating = true }
        #endif
    }

    /// Format du direct qui a marché pendant cette session après l'échec de l'autre (réglage « auto »).
    var sessionLiveExtension: String?

    var liveExtension: String {
        settings.liveFormat == "auto" ? (sessionLiveExtension ?? account?.liveExtension ?? "ts") : settings.liveFormat
    }

    func url(for ref: ContentRef) -> URL? {
        guard let source else { return nil }
        return PlaybackResolver.url(for: ref, source: source, liveExtension: liveExtension)
    }

    func playItem(for channel: LiveChannel) -> PlayItem? {
        let ref = channel.ref(group: categoryName(channel.categoryId))
        guard let u = url(for: ref) else { return nil }
        return PlayItem(ref: ref, url: u, title: channel.name, subtitle: ref.group, artwork: channel.logo,
                        isLive: true, userAgent: channel.userAgent, startAt: nil)
    }

    func playItem(for episode: Episode, of series: Series, cover: String?, fromStart: Bool = false) -> PlayItem? {
        let ref = episode.ref(in: series, image: cover)
        guard let u = url(for: ref) else { return nil }
        return PlayItem(ref: ref, url: u, title: series.name, subtitle: "\(episode.label) · \(episode.title)",
                        artwork: episode.image ?? cover ?? series.cover, isLive: false, userAgent: ref.userAgent,
                        startAt: fromStart ? nil : library.resume(ref.id)?.position)
    }

    func play(channel: LiveChannel, in list: [LiveChannel]) {
        guard let item = playItem(for: channel) else { return noAddress() }
        player = PlayerRequest(item: item, channels: list, channelIndex: list.firstIndex { $0.id == channel.id })
    }

    func play(movie: Movie, group: String?, fromStart: Bool = false) {
        open(movie.ref(group: group), title: movie.name, subtitle: movie.yearText, fromStart: fromStart)
    }

    func play(episode: Episode, of series: Series, episodes: [Episode], cover: String?, fromStart: Bool = false) {
        guard let item = playItem(for: episode, of: series, cover: cover, fromStart: fromStart) else { return noAddress() }
        library.addHistory(item.ref)
        player = PlayerRequest(item: item, episodes: episodes, series: series)
    }

    /// Reprise depuis l'accueil (historique, favoris).
    func play(ref: ContentRef) {
        if ref.kind == .live, let ch = channel(withId: ref.id) {
            let list = channels(in: ch.categoryId)
            play(channel: ch, in: list.isEmpty ? [ch] : list)
        } else if ref.kind == .episode {
            open(ref, title: ref.seriesName ?? ref.name, subtitle: ref.name)
        } else {
            open(ref, title: ref.name, subtitle: ref.group)
        }
    }

    /// Ouvre un contenu enregistré à son adresse actuelle (celle d'une playlist change), là où on s'était arrêté.
    private func open(_ saved: ContentRef, title: String, subtitle: String?, fromStart: Bool = false) {
        guard let repo, player == nil else { return }
        Task {
            let ref = await repo.current(saved)
            guard repo === self.repo, player == nil else { return }
            guard let u = url(for: ref) else { return showToast(FluxError.message(FluxError.gone), isError: true) }
            if ref.kind != .live { library.addHistory(ref) }
            player = PlayerRequest(item: PlayItem(ref: ref, url: u, title: title, subtitle: subtitle, artwork: ref.image,
                                                  isLive: ref.kind == .live, userAgent: ref.userAgent,
                                                  startAt: fromStart ? nil : library.resume(ref.id)?.position))
        }
    }

    /// Série et épisodes d'un épisode lancé depuis l'accueil, pour enchaîner sur le suivant.
    func series(of ref: ContentRef) async -> (series: Series, episodes: [Episode])? {
        guard let repo, let source, ref.kind == .episode, let sid = ref.seriesId, !sid.isEmpty else { return nil }
        let card = ContentRef(id: (source.xtream == nil ? "m3us:" : "ser:") + sid, kind: .series, name: ref.seriesName ?? ref.name,
                              image: ref.image, seriesId: sid, category: ref.category, adult: ref.adult)
        guard let details = try? await repo.seriesDetails(Series(ref: card)), repo === self.repo else { return nil }
        let episodes = details.allEpisodes
        return episodes.isEmpty ? nil : (Series(ref: card), episodes)
    }

    /// Revoir un programme passé, ou celui en cours depuis le début.
    func replay(_ programme: Programme, of channel: LiveChannel) {
        guard let repo, player == nil else { return }
        Task {
            let item = await repo.replay(channel, programme)
            guard repo === self.repo, player == nil else { return }
            guard let item else { return showToast(T("Replay indisponible pour ce programme", "Replay not available for this program"), isError: true) }
            let list = channels(in: channel.categoryId)
            player = PlayerRequest(item: item, channels: list, channelIndex: list.firstIndex { $0.id == channel.id })
        }
    }

    /// Met une chaîne à l'écran, que le lecteur soit déjà ouvert ou non.
    func watch(_ channel: LiveChannel) {
        if player != nil { return zapRequest.send(channel) }
        let list = channels(in: channel.categoryId)
        play(channel: channel, in: list.isEmpty ? [channel] : list)
    }

    // ───────────────────────────── Mise en veille ─────────────────────────────

    /// « Fin du programme » : celle de `programme`.
    func setSleepTimer(_ choice: SleepTimer.Choice?, programme: Programme? = nil) {
        switch choice {
        case .minutes(let m)?: sleepTimer = SleepTimer(minutes: m)
        case .endOfProgramme?: sleepTimer = programme.map { SleepTimer(programme: $0) }
        case nil: sleepTimer = nil
        }
        if let end = sleepTimer?.end {
            showToast(T("Arrêt du lecteur à \(Format.hour(end))", "Player stops at \(Format.hour(end))", "O player para às \(Format.hour(end))"))
        } else {
            showToast(T("Mise en veille désactivée", "Sleep timer off"))
        }
    }

    /// Appelé chaque seconde par le lecteur ; une minuterie finie s'efface.
    func checkSleepTimer() -> SleepTimer.Event? {
        guard var timer = sleepTimer, let event = timer.check() else { return nil }
        sleepTimer = event == .stop ? nil : timer
        return event
    }

    // ───────────────────────────── Rappels ─────────────────────────────

    func hasReminder(_ programme: Programme, _ channel: LiveChannel) -> Bool { library.data.hasReminder(channel.id, programme) }

    func toggleReminder(_ programme: Programme, _ channel: LiveChannel) {
        if hasReminder(programme, channel) {
            library.removeReminder(Reminder.id(channel.id, programme.start))
            return showToast(T("Rappel annulé", "Reminder cancelled"))
        }
        guard programme.start > Date() else { return showToast(T("Ce programme a déjà commencé", "This program has already started"), isError: true) }
        guard library.addReminder(Reminder(channel: channel.ref(group: categoryName(channel.categoryId)), programme: programme)) else {
            let max = LibraryData.remindersMax
            return showToast(T("Tu as déjà \(max) rappels. Annules-en un d’abord.", "You already have \(max) reminders. Cancel one first.",
                               "Você já tem \(max) lembretes. Cancele um primeiro."), isError: true)
        }
        Task {
            let name = programme.title
            if await notices.ask() {
                updateNotices(library.data.reminders)
                showToast(T("On te prévient avant «\u{A0}\(name)\u{A0}»", "We’ll let you know before “\(name)”", "Avisaremos antes de “\(name)”"))
            } else {
                showToast(T("On te prévient avant «\u{A0}\(name)\u{A0}», si FluxTV est ouvert", "We’ll let you know before “\(name)”, if FluxTV is open",
                            "Avisaremos antes de “\(name)”, se o FluxTV estiver aberto"))
            }
        }
    }

    /// Ce qui est masqué n'est jamais annoncé.
    private func updateNotices(_ reminders: [Reminder]) { notices.update(reminders.filter { filter.shows($0.channel) }) }

    private func checkReminders() {
        guard reminder == nil, let due = library.data.dueReminder(), filter.shows(due.channel), channel(withId: due.channel.id) != nil else { return }
        library.removeReminder(due.id)
        // Déjà sur cette chaîne : rien à annoncer
        guard channelOnScreen != due.channel.id else { return }
        reminder = due
        reminderTask = Task {
            try? await Task.sleep(nanoseconds: 90_000_000_000)
            if !Task.isCancelled { reminder = nil }
        }
    }

    func dismissReminder() {
        reminderTask?.cancel()
        reminder = nil
    }

    /// « Regarder » du rappel affiché. False : il n'y en a pas.
    @discardableResult
    func watchReminder() -> Bool {
        guard let reminder else { return false }
        dismissReminder()
        if let ch = channel(withId: reminder.channel.id) { watch(ch) } else { showToast(FluxError.message(FluxError.gone), isError: true) }
        return true
    }

    private func openRemindedChannel() {
        guard let id = channelToOpen, let ch = channel(withId: id) else { return }
        channelToOpen = nil
        dismissReminder()
        if channelOnScreen != id { watch(ch) }
    }

    private func noAddress() { showToast(T("Adresse de lecture introuvable", "Playback address not found"), isError: true) }

    // ───────────────────────────── Messages ─────────────────────────────

    func showToast(_ text: String, isError: Bool = false) {
        toastTask?.cancel()
        withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) { toast = Toast(text: text, isError: isError) }
        toastTask = Task {
            try? await Task.sleep(nanoseconds: isError ? 6_000_000_000 : 2_600_000_000)
            if Task.isCancelled { return }
            withAnimation(.easeOut(duration: 0.3)) { toast = nil }
        }
    }

    func toggleFavorite(_ ref: ContentRef) {
        let added = library.toggleFavorite(ref)
        showToast(added ? T("Ajouté aux favoris", "Added to favorites") : T("Retiré des favoris", "Removed from favorites"))
    }
}
