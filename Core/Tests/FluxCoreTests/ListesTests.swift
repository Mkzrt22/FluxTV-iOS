import XCTest
@testable import FluxCore

/// Faux fournisseur Xtream : une réponse par demande, comptées, modifiables en cours de test.
final class FakePanel: @unchecked Sendable {
    private let lock = NSLock()
    private var answers: [String: String] = [:]
    private var counts: [String: Int] = [:]
    private var code = 200
    private var pause: TimeInterval = 0

    /// « get_live_streams », « get_vod_streams/12 » (catégorie), « compte ».
    subscript(_ action: String) -> String? {
        get { lock.lock(); defer { lock.unlock() }; return answers[action] }
        set { lock.lock(); answers[action] = newValue; lock.unlock() }
    }
    var status: Int {
        get { lock.lock(); defer { lock.unlock() }; return code }
        set { lock.lock(); code = newValue; lock.unlock() }
    }
    var delay: TimeInterval {
        get { lock.lock(); defer { lock.unlock() }; return pause }
        set { lock.lock(); pause = newValue; lock.unlock() }
    }
    func calls(_ action: String) -> Int { lock.lock(); defer { lock.unlock() }; return counts[action] ?? 0 }

    func answer(_ url: URL) -> (Int, Data) {
        let q = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems ?? []
        func value(_ n: String) -> String? { q.first { $0.name == n }?.value }
        var key = value("action") ?? "compte"
        if let c = value("category_id") ?? value("series_id") ?? value("vod_id") { key += "/" + c }
        lock.lock()
        counts[key, default: 0] += 1
        let (body, c, p) = (answers[key] ?? "[]", code, pause)
        lock.unlock()
        if p > 0 { Thread.sleep(forTimeInterval: p) }
        return (c, Data(body.utf8))
    }

    static func channels(_ names: String...) -> String {
        "[" + names.enumerated().map { "{\"stream_id\":\($0.offset + 1),\"name\":\"\($0.element)\",\"category_id\":\"1\"}" }.joined(separator: ",") + "]"
    }
}

final class ListesTests: XCTestCase {
    private var base = URL(fileURLWithPath: "/")
    private var panel = FakePanel()
    private var http = HTTPClient.shared
    private let source = Source.xtream(XtreamAccount(server: "http://panel.test:8080", username: "u", password: "p"))

    override func setUp() {
        base = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("fluxtv-listes-\(UUID().uuidString)")
        panel = FakePanel()
        panel["get_live_categories"] = #"[{"category_id":"1","category_name":"France"}]"#
        panel["get_live_streams"] = FakePanel.channels("TF1", "France 2")
        let p = panel
        StubServer.respond { p.answer($0) }
        http = StubServer.makeHTTP()
    }

    override func tearDown() { try? FileManager.default.removeItem(at: base) }

    /// Nouveau lancement de l'app.
    private func launch() -> Repository { Repository(source: source, http: http, cacheBase: base) }

    private func age(_ file: String, hours: Double) throws {
        let all = FileManager.default.enumerator(at: base, includingPropertiesForKeys: nil)?.compactMap { $0 as? URL } ?? []
        let f = try XCTUnwrap(all.first { $0.lastPathComponent == file }, file)
        try FileManager.default.setAttributes([.modificationDate: Date().addingTimeInterval(-hours * 3600)], ofItemAtPath: f.path)
    }

    private func names(_ repo: Repository, force: Bool = false) async throws -> [String] { try await repo.live(force: force).channels.map(\.name) }

    func testUnePageDErreurNeVidePasLesListes() async throws {
        let first = try await names(launch())
        XCTAssertEqual(first, ["TF1", "France 2"])
        try age("live_streams.json", hours: 13)
        try age("live_categories.json", hours: 13)
        for junk in ["<html>Maintenance</html>", "[]", "{}", "", "null", #"{"user_info":{"auth":0}}"#, #"[{"stream_id":1,"name":"TF1"},{"stream_"#] {
            panel["get_live_streams"] = junk
            let forced = try await names(launch(), force: true)
            XCTAssertEqual(forced, ["TF1", "France 2"], junk)
            let next = try await names(launch())
            XCTAssertEqual(next, ["TF1", "France 2"], "lancement suivant, après « \(junk) »")
        }
        panel.status = 503
        let down = try await names(launch(), force: true)
        XCTAssertEqual(down.count, 2)
        // Serveur réparé
        panel.status = 200
        panel["get_live_streams"] = FakePanel.channels("TF1", "France 2", "Arte")
        let back = try await names(launch(), force: true)
        XCTAssertEqual(back.count, 3)
    }

    func testAncienneListeTouteDeSuitePuisMiseAJour() async throws {
        _ = try await names(launch())
        try age("live_streams.json", hours: 13)
        try age("live_categories.json", hours: 13)
        panel["get_live_streams"] = FakePanel.channels("TF1", "Arte")
        panel.delay = 0.4
        let repo = launch()
        let updated = expectation(description: "avis de mise à jour")
        await repo.onListsUpdated { updated.fulfill() }
        let start = Date()
        let shown = try await names(repo)
        XCTAssertLessThan(Date().timeIntervalSince(start), 0.3, "pas d'attente du serveur")
        XCTAssertEqual(shown, ["TF1", "France 2"])
        await fulfillment(of: [updated], timeout: 5)
        let after = try await names(repo)
        XCTAssertEqual(after, ["TF1", "Arte"])
        XCTAssertEqual(panel.calls("get_live_streams"), 2)

        // Copie identique : redevient fraîche, sans avis ni nouvelle demande
        try age("live_streams.json", hours: 13)
        let quiet = launch()
        await quiet.onListsUpdated { XCTFail("rien n'a changé") }
        _ = try await names(quiet)
        try await Task.sleep(nanoseconds: 900_000_000)
        _ = try await names(launch())
        XCTAssertEqual(panel.calls("get_live_streams"), 3)
    }

    func testUneSeuleDemandeALaFois() async throws {
        panel.delay = 0.2
        let repo = launch()
        async let a = repo.live()
        async let b = repo.live()
        async let c = repo.live(force: true)
        let counts = try await [a.channels.count, b.channels.count, c.channels.count]
        XCTAssertEqual(counts, [2, 2, 2])
        XCTAssertEqual(panel.calls("get_live_streams"), 1)
        XCTAssertEqual(panel.calls("get_live_categories"), 1)
    }

    func testActualiser() async throws {
        panel["get_vod_categories"] = #"[{"category_id":"7","category_name":"Films"}]"#
        panel["get_vod_streams/7"] = #"[{"stream_id":70,"name":"Dune","category_id":"7"}]"#
        let repo = launch()
        _ = try await repo.live()
        _ = try await repo.movies(category: "7")
        // Panne : l'erreur est rendue, et les listes restent
        panel.status = 500
        do {
            try await repo.refresh()
            XCTFail("une erreur était attendue")
        } catch let e as FluxError { XCTAssertEqual(e, .http(500)) }
        let kept = try await names(repo)
        XCTAssertEqual(kept.count, 2)
        panel.status = 200
        panel["get_live_streams"] = FakePanel.channels("TF1", "France 2", "Arte")
        panel["get_vod_streams/7"] = #"[{"stream_id":70,"name":"Dune","category_id":"7"},{"stream_id":71,"name":"Dune 2","category_id":"7"}]"#
        try await repo.refresh()
        let live = try await names(repo)
        XCTAssertEqual(live.count, 3)
        let before = panel.calls("get_live_streams")
        let movies = try await repo.movies(category: "7")
        XCTAssertEqual(movies.count, 2, "les films sont redemandés à leur prochaine ouverture")
        _ = try await repo.movies(category: "7")
        XCTAssertEqual(panel.calls("get_vod_streams/7"), 2)
        _ = try await names(repo)
        XCTAssertEqual(panel.calls("get_live_streams"), before, "une seule fois")
        // Une catégorie peut se vider pour de bon
        panel["get_vod_streams/7"] = "[]"
        let empty = try await repo.movies(category: "7", force: true)
        XCTAssertTrue(empty.isEmpty)
        // Fournisseur sans séries : ce n'est pas un échec
        panel["get_series_categories"] = "<html>"
        try await repo.refresh()
    }

    func testPremiereConnexionSansListe() async throws {
        panel["get_live_streams"] = "<html>Erreur</html>"
        do {
            _ = try await names(launch())
            XCTFail("une erreur était attendue")
        } catch let e as FluxError { XCTAssertEqual(e, .unexpectedResponse) }
        // Catégories en erreur : pas de chaînes sans elles (le filtre des contenus pour adultes en dépend)
        try FileManager.default.removeItem(at: base)
        panel["get_live_streams"] = FakePanel.channels("TF1")
        panel["get_live_categories"] = #"{"user_info":{"auth":0}}"#
        do {
            _ = try await names(launch())
            XCTFail("une erreur était attendue")
        } catch let e as FluxError { XCTAssertEqual(e, .unexpectedResponse) }
        // Liste coupée : montrée, mais redemandée au lancement suivant
        try FileManager.default.removeItem(at: base)
        panel["get_live_categories"] = #"[{"category_id":"1","category_name":"France"}]"#
        panel["get_live_streams"] = #"[{"stream_id":1,"name":"TF1","category_id":"1"},{"stream_"#
        let cut = try await names(launch())
        XCTAssertEqual(cut, ["TF1"])
        panel["get_live_streams"] = FakePanel.channels("TF1", "France 2")
        let whole = try await names(launch())
        XCTAssertEqual(whole.count, 2)
    }

    func testFicheSerieVideJamaisGardee() async throws {
        let s = Series(seriesId: "9", rawName: "Dark", cover: "http://i/x.jpg", plot: nil, genre: nil, rating: nil, categoryId: "1", lastModified: nil)
        panel["get_series_info/9"] = #"{"episodes":[]}"#
        let repo = launch()
        let empty = try await repo.seriesDetails(s)
        XCTAssertTrue(empty.seasons.isEmpty)
        panel["get_series_info/9"] = #"{"info":{"plot":"P"},"episodes":{"1":[{"id":"5","episode_num":1,"title":"E1","container_extension":"mkv"}]}}"#
        let full = try await repo.seriesDetails(s)
        XCTAssertEqual(full.allEpisodes.map(\.id), ["ep:5"])
        XCTAssertEqual(full.cover, "http://i/x.jpg")
        XCTAssertEqual(panel.calls("get_series_info/9"), 2)
        _ = try await repo.seriesDetails(s)
        XCTAssertEqual(panel.calls("get_series_info/9"), 2, "gardée 6 h")
        // « Réessayer » redemande vraiment ; une panne rend la fiche connue
        panel.status = 500
        let kept = try await repo.seriesDetails(s, force: true)
        XCTAssertEqual(panel.calls("get_series_info/9"), 3)
        XCTAssertEqual(kept.allEpisodes.count, 1)
    }

    func testCompte() async throws {
        func message(_ json: String) async -> String? {
            panel["compte"] = json
            do { _ = try await launch().checkAccount(); return nil } catch { return FluxError.message(error) }
        }
        let ok = await message(#"{"user_info":{"auth":1,"status":"Active"}}"#)
        XCTAssertNil(ok)
        let expired = await message(#"{"user_info":{"auth":1,"status":"Expired","exp_date":"1772539200"}}"#)
        XCTAssertEqual(expired, "Ton abonnement a expiré le 3 mars 2026.")
        let refused = await message(#"{"user_info":{"auth":0,"status":"Expired"}}"#)
        XCTAssertEqual(refused, "Ton abonnement a expiré.")
        let banned = await message(#"{"user_info":{"auth":1,"status":"Banned"}}"#)
        XCTAssertEqual(banned, "Ton compte a été banni par le fournisseur.")
        let off = await message(#"{"user_info":{"auth":1,"status":"Disabled"}}"#)
        XCTAssertEqual(off, "Ton compte a été désactivé par le fournisseur.")
        let odd = await message(#"{"user_info":{"auth":1,"status":"Paused"}}"#)
        XCTAssertEqual(odd, "Ton compte n’est pas actif chez le fournisseur (état\u{A0}: «\u{A0}Paused\u{A0}»).")
        let wrong = await message(#"{"user_info":{"auth":0}}"#)
        XCTAssertEqual(wrong, "Identifiants refusés par le serveur.")
        Tr.english = true
        defer { Tr.english = false }
        let english = await message(#"{"user_info":{"auth":1,"status":"Expired","exp_date":"1772539200"}}"#)
        XCTAssertEqual(english, "Your subscription expired on March 3, 2026.")
    }

    /// Déconnexion pendant un téléchargement : rien n'est réécrit dans le cache effacé.
    func testSourceRetiree() async throws {
        let repo = launch()
        _ = try await repo.live()
        panel.delay = 0.3
        let running = Task { try? await repo.live(force: true) }
        try await Task.sleep(nanoseconds: 80_000_000)
        await repo.close()
        _ = await running.value
        let left = FileManager.default.enumerator(at: base, includingPropertiesForKeys: nil)?.compactMap { ($0 as? URL)?.lastPathComponent } ?? []
        XCTAssertFalse(left.contains("live_streams.json"))
    }

    /// Favori de playlist enregistré avec un jeton périmé : lu avec l'adresse actuelle.
    /// Contenus pour adultes : signalés par le fournisseur ou rangés dans une catégorie pour adultes, masqués partout.
    func testContenusPourAdultes() async throws {
        panel["get_live_categories"] = #"[{"category_id":"1","category_name":"France"},{"category_id":"9","category_name":"XXX | ADULTES"}]"#
        panel["get_live_streams"] = #"[{"stream_id":1,"name":"TF1","category_id":"1"},{"stream_id":2,"name":"Nuit","category_id":"9"},{"stream_id":3,"name":"Autre","category_id":"1","is_adult":"1"}]"#
        panel["get_vod_categories"] = #"[{"category_id":"5","category_name":"Action"},{"category_id":"6","category_name":"Adultos"}]"#
        panel["get_vod_streams"] = #"[{"stream_id":10,"name":"Film A","category_id":"5"},{"stream_id":11,"name":"Film B","category_id":"6"}]"#
        panel["get_vod_streams/6"] = #"[{"stream_id":11,"name":"Film B","category_id":"6"}]"#
        panel["get_series_categories"] = "[]"
        let repo = launch(), hidden = ContentFilter(hideAdult: true)
        let live = try await repo.live()
        XCTAssertEqual(live.channels.map(\.isAdult), [false, true, true])
        XCTAssertEqual(live.filtered(ContentFilter()).channels.count, 3)
        let shown = live.filtered(hidden)
        XCTAssertEqual(shown.channels.map(\.name), ["TF1"])
        XCTAssertEqual(shown.categories.map(\.id), ["1"])
        XCTAssertNil(shown.channel("live:2"))
        XCTAssertEqual(shown.channel("live:1")?.name, "TF1")
        XCTAssertEqual(live.channels(in: "1").map(\.id), ["live:1", "live:3"])
        XCTAssertEqual(live.categoryName("1"), "France")
        let all = try await repo.allMovies()
        XCTAssertEqual(all.map(\.isAdult), [false, true])
        XCTAssertEqual(all.filter(hidden.shows).map(\.id), ["vod:10"])
        let one = try await repo.movies(category: "6")
        XCTAssertEqual(one.first?.ref(group: nil).adult, true, "la marque part avec le favori et la reprise")
        XCTAssertFalse(hidden.shows(try XCTUnwrap(one.first?.ref(group: nil))))

        // Favoris d'avant la 1.3 : complétés quand on les retrouve dans les listes
        var lib = LibraryData()
        lib.toggleFavorite(ContentRef(id: "live:2", kind: .live, name: "Nuit"))
        lib.toggleFavorite(ContentRef(id: "vod:77", kind: .movie, name: "Inconnu"))
        lib.complete { r in live.channel(r.id).map { ($0.categoryId, $0.isAdult) } }
        XCTAssertEqual(lib.favorites.map(\.category), ["9", nil])
        XCTAssertEqual(lib.favorites.filter(hidden.shows).map(\.id), ["vod:77"])
    }

    func testAdresseActuelleDUnFavori() async throws {
        StubServer.respond { _ in (200, Data("#EXTM3U\n#EXTINF:-1 group-title=\"Films\",Dune\nhttp://cdn.test/dune.mp4?id=5&token=NEUF\n".utf8)) }
        let repo = Repository(source: .playlist(url: "http://cdn.test/l.m3u", epg: nil), http: http, cacheBase: base)
        let old = ContentRef(id: Ids.fromURL("http://cdn.test/dune.mp4?id=5&token=VIEUX"), kind: .movie, name: "Dune",
                             url: "http://cdn.test/dune.mp4?id=5&token=VIEUX")
        let now = await repo.current(old)
        XCTAssertEqual(now.url, "http://cdn.test/dune.mp4?id=5&token=NEUF")
        let gone = ContentRef(id: "u:autre", kind: .movie, name: "X", url: "http://cdn.test/x.mp4")
        let same = await repo.current(gone)
        XCTAssertEqual(same, gone)
        // Compte Xtream : un contenu enregistré du temps de la playlist est relu avec le mot de passe actuel
        let ref = ContentRef(id: "live:12", kind: .live, name: "TF1", url: "http://panel.test/live/u/ANCIEN/12.ts")
        XCTAssertEqual(PlaybackResolver.url(for: ref, source: source)?.absoluteString, "http://panel.test:8080/live/u/p/12.ts")
    }

    func testEtatDUneReponse() {
        func scan(_ s: String) -> JSON.Scan { JSON.scan(Data(s.utf8)) }
        XCTAssertEqual(scan("[]"), JSON.Scan(isList: true, isComplete: true, items: 0))
        XCTAssertEqual(scan("\u{FEFF} {\"1\":{\"a\":[]},\"2\":{}} "), JSON.Scan(isList: true, isComplete: true, items: 2))
        XCTAssertEqual(scan(#"[{"a":"]"},{"b"#), JSON.Scan(isList: true, isComplete: false, items: 1))
        XCTAssertEqual(scan(" \n"), JSON.Scan(isBlank: true))
        XCTAssertEqual(scan("null"), JSON.Scan(isBlank: true))
        XCTAssertEqual(scan("<html>[]</html>"), JSON.Scan())
        XCTAssertEqual(scan("[]]"), JSON.Scan(isList: true, isComplete: true, items: 0))
    }
}
