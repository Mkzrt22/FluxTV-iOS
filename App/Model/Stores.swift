import Foundation
import Security
import SwiftUI

/**
 Compte ou playlist de l'utilisateur, chiffré sur l'appareil : dans le trousseau d'Apple, ou à
 défaut (app signée sans les droits du trousseau, simulateur) dans un fichier chiffré par iOS,
 lisible uniquement par FluxTV et exclu des sauvegardes.
 */
enum SourceKeychain {
    private static let service = "bzh.fluxtv.source"
    private static let account = "current"

    /// À côté de la bibliothèque ; sur Apple TV, seul le dossier des caches accepte des fichiers.
    private static var fallbackURL: URL {
        #if os(tvOS)
        let base = (try? FileManager.default.url(for: .cachesDirectory, in: .userDomainMask, appropriateFor: nil, create: true))
            ?? URL(fileURLWithPath: NSTemporaryDirectory())
        return base.appendingPathComponent("FluxTV", isDirectory: true).appendingPathComponent("source.json")
        #else
        return LibraryFile.directory.appendingPathComponent("source.json")
        #endif
    }

    private static var item: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: service, kSecAttrAccount as String: account]
    }

    static func load() -> Source? {
        let query = item.merging([kSecReturnData as String: true, kSecMatchLimit as String: kSecMatchLimitOne]) { $1 }
        var found: CFTypeRef?
        if SecItemCopyMatching(query as CFDictionary, &found) == errSecSuccess, let data = found as? Data,
           let source = try? JSONDecoder().decode(Source.self, from: data) {
            return source
        }
        guard let data = try? Data(contentsOf: fallbackURL) else { return nil }
        return try? JSONDecoder().decode(Source.self, from: data)
    }

    @discardableResult
    static func save(_ source: Source) -> Bool {
        guard let data = try? JSONEncoder().encode(source) else { return false }
        let values: [String: Any] = [kSecValueData as String: data,
                                     kSecAttrAccessible as String: kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly]
        var status = SecItemUpdate(item as CFDictionary, values as CFDictionary)
        if status == errSecItemNotFound { status = SecItemAdd(item.merging(values) { $1 } as CFDictionary, nil) }
        if status == errSecSuccess {
            try? FileManager.default.removeItem(at: fallbackURL)
            return true
        }
        // Trousseau refusé : fichier chiffré par iOS (sinon le compte serait redemandé à chaque lancement)
        do {
            var url = fallbackURL
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: url, options: [.atomic, .completeFileProtectionUntilFirstUserAuthentication])
            var resource = URLResourceValues()
            resource.isExcludedFromBackup = true
            try? url.setResourceValues(resource)
            // L'ancien compte ne doit pas passer avant celui du fichier
            SecItemDelete(item as CFDictionary)
            return true
        } catch {
            return false
        }
    }

    static func delete() {
        SecItemDelete(item as CFDictionary)
        try? FileManager.default.removeItem(at: fallbackURL)
    }
}

/**
 Compte intégré à une copie personnelle de l'app : fichier « compte.flux » ajouté au .ipa par
 `Ajouter-Compte.py`, jamais présent dans la version publiée. FluxTV s'y connecte tout seul tant
 qu'aucune autre source n'a été choisie dans l'app.
 */
enum EmbeddedAccount {
    static func load() -> Source? {
        guard let url = Bundle.main.url(forResource: "compte", withExtension: "flux"),
              let text = try? String(contentsOf: url, encoding: .utf8),
              let data = Data(base64Encoded: text.trimmingCharacters(in: .whitespacesAndNewlines)),
              let fields = try? JSONDecoder().decode([String: String].self, from: data),
              let server = fields["serveur"], let user = fields["utilisateur"], let password = fields["motdepasse"]
        else { return nil }
        let account = XtreamAccount(server: server, username: user, password: password)
        return account.isComplete ? .xtream(account) : nil
    }
}

/**
 Favoris, historique et reprises, enregistrés sur l'appareil. Chaque abonnement garde les siens : `data` est la
 bibliothèque de la source en place, les autres reviennent avec leur source.
 */
@MainActor
final class LibraryStore: ObservableObject {
    @Published private(set) var data = LibraryData()
    private var archive: LibraryArchive
    /// Empreinte de la source en place.
    private var current: String?
    private let storage: LibraryStorage
    /// Une écriture à la fois, dans l'ordre.
    private let queue = DispatchQueue(label: "bzh.fluxtv.library", qos: .utility)
    private var pending: DispatchWorkItem?

    init(storage: LibraryStorage? = nil) {
        #if os(tvOS)
        let place: LibraryStorage = storage ?? LibraryDefaults(defaults: .standard, copy: .standard)
        #else
        let place: LibraryStorage = storage ?? LibraryFile.standard
        #endif
        self.storage = place
        archive = place.load()
    }

    /// Source mise en place. `old` : celle d'avant ; si c'est le même abonnement à une autre adresse, tout la suit.
    func open(_ source: Source, replacing old: Source? = nil) {
        let key = source.fingerprint
        if let old, old.isSameSubscription(as: source) { archive.move(from: old.fingerprint, to: key) }
        data = archive.open(key)
        current = key
        scheduleSave()
    }

    /// Source retirée : ses favoris et ses reprises sont gardés pour son retour.
    func close() {
        flush()
        current = nil
        data = LibraryData()
    }

    private func update(_ change: (inout LibraryData) -> Void) {
        guard let current else { return }
        var d = data
        change(&d)
        guard d != data else { return }
        data = d
        archive.update(current, d)
        scheduleSave()
    }

    private func scheduleSave() {
        pending?.cancel()
        let snapshot = archive, storage = self.storage
        let work = DispatchWorkItem { try? storage.save(snapshot) }
        pending = work
        queue.asyncAfter(deadline: .now() + 0.6, execute: work)
    }

    /// Enregistrement immédiat (passage en arrière-plan).
    func flush() {
        guard let work = pending else { return }
        work.cancel()
        pending = nil
        let snapshot = archive, storage = self.storage
        queue.sync { try? storage.save(snapshot) }
    }

    func isFavorite(_ id: String) -> Bool { data.isFavorite(id) }

    @discardableResult
    func toggleFavorite(_ ref: ContentRef) -> Bool {
        var now = false
        update { now = $0.toggleFavorite(ref) }
        return now
    }

    func addHistory(_ ref: ContentRef) { update { $0.addHistory(ref) } }
    func removeHistory(_ id: String) { update { $0.removeHistory(id) } }
    func setUpNext(_ ref: ContentRef) { update { $0.setUpNext(ref) } }

    /// True si le contenu vient d'être terminé.
    @discardableResult
    func savePosition(_ ref: ContentRef, position: Double, duration: Double) -> Bool {
        var finished = false
        update { finished = $0.savePosition(ref, position: position, duration: duration) }
        return finished
    }

    func resume(_ id: String) -> PlaybackPosition? { data.resume(id) }
    func isWatched(_ id: String) -> Bool { data.isWatched(id) }
    func setWatched(_ id: String, _ watched: Bool) {
        update { lib in
            if watched { lib.markWatched(id) } else { lib.markUnwatched(id) }
        }
    }

    /// Catégorie ajoutée aux contenus enregistrés avant la 1.3 (voir `LibraryData.complete`).
    func complete(_ find: (ContentRef) -> (category: String, adult: Bool)?) { update { $0.complete(find) } }

    /// Déplace un favori parmi ceux qui sont affichés.
    func moveFavorite(_ id: String, by delta: Int, among shown: @escaping (ContentRef) -> Bool) {
        update { $0.moveFavorite(id, by: delta, among: shown) }
    }

    /// Pays gardés, ordre des catégories, catégories masquées.
    func setChoices(_ change: (inout CatalogChoices) -> Void) { update { change(&$0.choices) } }

    /// Catégories du fournisseur relues : celles qui sont masquées le restent, même renumérotées.
    func follow(_ categories: [Category], _ kind: ContentKind) {
        if !data.choices.hidden.isEmpty { update { $0.choices.follow(categories, kind) } }
    }

    /// False : déjà commencé, déjà là, ou plus de place (`LibraryData.remindersMax`).
    func addReminder(_ r: Reminder) -> Bool {
        var added = false
        update { added = $0.addReminder(r) }
        return added
    }
    func removeReminder(_ id: String) { update { $0.removeReminder(id) } }

    /// Sauvegarde restaurée : elle s'ajoute à ce qui est déjà là, source par source.
    func restore(_ content: Backup.Content) {
        for (source, lib) in content.others {
            var mine = archive.sources[source] ?? LibraryData()
            mine.merge(lib)
            archive.update(source, mine)
        }
        update { $0.merge(content.library) }
        scheduleSave()
    }

    /// « Tout effacer » : ce qui était masqué le reste.
    func clearAll() { update { $0 = $0.cleared } }
}

/// Réglages de l'utilisateur.
@MainActor
final class SettingsStore: ObservableObject {
    private let defaults = UserDefaults.standard

    @Published var hideAdult: Bool { didSet { defaults.set(hideAdult, forKey: "hideAdult") } }
    @Published var autoplayNext: Bool { didSet { defaults.set(autoplayNext, forKey: "autoplayNext") } }
    /// Format du direct : "auto", "ts" ou "m3u8".
    @Published var liveFormat: String { didSet { defaults.set(liveFormat, forKey: "liveFormat") } }
    /// Mémoire tampon du lecteur, en millisecondes.
    @Published var networkCaching: Int { didSet { defaults.set(networkCaching, forKey: "networkCaching") } }
    @Published var lastTab: String { didSet { defaults.set(lastTab, forKey: "lastTab") } }
    /// Langue du son retenue d'une vidéo à l'autre (« fr ») ; nil : celle que choisit le lecteur.
    @Published var audioLanguage: String? { didSet { defaults.set(audioLanguage, forKey: "audioLanguage") } }
    /// La même chose pour les sous-titres, avec en plus `TrackMemory.off` : aucun.
    @Published var subtitleLanguage: String? { didSet { defaults.set(subtitleLanguage, forKey: "subtitleLanguage") } }
    @Published var subtitleStyle: SubtitleStyle {
        didSet {
            defaults.set(subtitleStyle.size.rawValue, forKey: "subtitleSize")
            defaults.set(subtitleStyle.background, forKey: "subtitleBackground")
        }
    }
    /// Code parental (son empreinte) ; nil : pas de code.
    @Published var parentalCode: ParentalCode? { didSet { defaults.set(parentalCode.flatMap { try? JSONEncoder().encode($0) }, forKey: "parentalCode") } }
    /// Temps passé dans le lecteur, pour savoir quand inviter à noter l'app.
    var rating: RatePolicy { didSet { defaults.set(try? JSONEncoder().encode(rating), forKey: "rating") } }
    @Published private(set) var recentSearches: [String] { didSet { defaults.set(recentSearches, forKey: "recentSearches") } }

    init() {
        // (self n'est utilisable qu'une fois toutes les propriétés initialisées)
        let d = UserDefaults.standard
        d.register(defaults: ["hideAdult": true, "autoplayNext": true, "liveFormat": "auto",
                              "networkCaching": 1500, "lastTab": "home"])
        hideAdult = d.bool(forKey: "hideAdult")
        autoplayNext = d.bool(forKey: "autoplayNext")
        liveFormat = d.string(forKey: "liveFormat") ?? "auto"
        networkCaching = d.integer(forKey: "networkCaching")
        lastTab = d.string(forKey: "lastTab") ?? "home"
        audioLanguage = d.string(forKey: "audioLanguage")
        subtitleLanguage = d.string(forKey: "subtitleLanguage")
        subtitleStyle = SubtitleStyle(size: d.string(forKey: "subtitleSize").flatMap(SubtitleSize.init(rawValue:)) ?? .normal,
                                      background: d.bool(forKey: "subtitleBackground"))
        parentalCode = d.data(forKey: "parentalCode").flatMap { try? JSONDecoder().decode(ParentalCode.self, from: $0) }
        rating = d.data(forKey: "rating").flatMap { try? JSONDecoder().decode(RatePolicy.self, from: $0) } ?? RatePolicy()
        recentSearches = d.stringArray(forKey: "recentSearches") ?? []
    }

    /// Recherche validée, ou qui a mené à un contenu (pas chaque lettre tapée).
    func rememberSearch(_ text: String) { keepSearches(RecentSearches.adding(text, to: recentSearches)) }
    func forgetSearch(_ text: String) { keepSearches(RecentSearches.removing(text, from: recentSearches)) }
    func forgetSearches() { keepSearches([]) }
    private func keepSearches(_ list: [String]) { if list != recentSearches { recentSearches = list } }
}
