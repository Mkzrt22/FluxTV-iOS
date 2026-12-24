import XCTest
@testable import FluxCore

/// Favoris, reprises et historique : rien ne se perd (fichier abîmé, mise à jour, changement de fournisseur).
final class LibrarySafetyTests: XCTestCase {
    private let movie = ContentRef(id: "vod:1", kind: .movie, name: "Dune")
    private let live = ContentRef(id: "live:1", kind: .live, name: "TF1")
    private var dir = URL(fileURLWithPath: "/")

    override func setUpWithError() throws {
        dir = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("fluxtv-lib-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
    }

    override func tearDown() { try? FileManager.default.removeItem(at: dir) }

    private func episode(_ n: Int, series: String = "9", season: Int = 1) -> ContentRef {
        ContentRef(id: "ep:\(series)-\(season)-\(n)", kind: .episode, name: "S01E0\(n)", seriesId: series, seriesName: "Dark", season: season, episode: n)
    }

    private func library(_ refs: [ContentRef]) -> LibraryData {
        var lib = LibraryData()
        for r in refs { lib.toggleFavorite(r) }
        return lib
    }

    // ───────────────────────────── Fichier ─────────────────────────────

    func testAllerRetour() throws {
        let file = LibraryFile(url: dir.appendingPathComponent("library-v2.json"))
        var archive = LibraryArchive()
        var lib = archive.open("abc", now: Date(timeIntervalSince1970: 1_760_000_000))
        lib.toggleFavorite(ContentRef(id: "live:7", kind: .live, name: "Arte", num: 7, category: "12", adult: true))
        lib.addHistory(movie)
        lib.savePosition(movie, position: 600, duration: 6000, now: Date(timeIntervalSince1970: 1_760_000_000))
        lib.markWatched("vod:9")
        lib.addHistory(episode(1))
        lib.setUpNext(episode(2))
        archive.update("abc", lib)
        try file.save(archive)
        XCTAssertEqual(file.load(), archive)
        XCTAssertEqual(file.load().sources["abc"]?.favorites.first?.category, "12")
        XCTAssertEqual(file.load().sources["abc"]?.isFavorite("live:7"), true)
    }

    func testFichierAbime() throws {
        let file = LibraryFile(url: dir.appendingPathComponent("library-v2.json"))
        var archive = LibraryArchive()
        archive.update("abc", library([movie]))
        try file.save(archive)
        archive.update("abc", library([movie, live]))
        try file.save(archive)                                  // la version d'avant devient la copie de secours
        try Data("{\"version\":2,\"sources\":{\"abc\":{\"favor".utf8).write(to: file.url)
        XCTAssertEqual(file.load().sources["abc"]?.favorites.map(\.id), ["vod:1"], "la copie de secours sert")
        XCTAssertTrue(FileManager.default.fileExists(atPath: file.damagedURL.path), "le fichier illisible est mis de côté")
        // L'enregistrement suivant ne remplace pas la bonne copie par le fichier abîmé
        try file.save(file.load())
        XCTAssertEqual(file.load().sources["abc"]?.favorites.count, 1)
        // Fichier vide (coupure de courant)
        try Data().write(to: file.url)
        XCTAssertEqual(file.load().sources["abc"]?.favorites.count, 1)
    }

    func testRubriqueInconnueOuAbimee() throws {
        let json = """
        {"version":9,"nouveaute":{"a":1},"used":{"abc":1760000000},"sources":{"abc":{
          "favorites":[{"id":"live:1","kind":"live","name":"TF1"},{"kind":"live"},42,{"id":"x:1","kind":"podcast","name":"Futur","num":"douze"}],
          "positions":{"vod:1":{"position":100,"duration":5000,"updated":1760000000},"vod:2":"abîmé"},
          "watched":["vod:3",4,"vod:3"],"futur":[1,2]},
          "def":"abîmé"}}
        """
        let archive = try XCTUnwrap(LibraryCodec.decode(Data(json.utf8)))
        let lib = try XCTUnwrap(archive.sources["abc"])
        XCTAssertEqual(lib.favorites.map(\.id), ["live:1", "x:1"], "un favori illisible ne fait pas perdre les autres")
        XCTAssertEqual(lib.favorites.last?.kind, .other)
        XCTAssertEqual(lib.resume("vod:1")?.position, 100)
        XCTAssertNil(lib.positions["vod:2"])
        XCTAssertEqual(lib.watched.ids, ["vod:3"])
        XCTAssertNil(archive.sources["def"])
        XCTAssertNil(LibraryCodec.decode(Data("<html>".utf8)))
    }

    /// Fichier de la 1.2, tel qu'elle l'écrivait : tout est repris, et l'ancien fichier reste en place.
    func testMiseAJourDepuisLa12() throws {
        let old = dir.appendingPathComponent("library.json")
        let url = "http://cdn.tv/film.mp4?token=AAA&id=5"
        let oldId = Ids.legacyFromURL(url)
        try Data("""
        {"favorites":[{"id":"live:1","kind":"live","name":"TF1","num":1},{"id":"\(oldId)","kind":"movie","name":"Film","url":"\(url)"},
                      {"id":"demo:tos","kind":"movie","name":"Tears of Steel"}],
         "history":[{"id":"\(oldId)","kind":"movie","name":"Film","url":"\(url)"}],
         "positions":{"\(oldId)":{"position":900,"duration":6000,"updated":1760000000}},"watched":["ep:4"],"lastLiveId":"live:1"}
        """.utf8).write(to: old)
        let file = LibraryFile(url: dir.appendingPathComponent("library-v2.json"), oldURL: old)
        var archive = file.load()
        let account = Source.xtream(XtreamAccount(server: "http://h.tv", username: "u", password: "p"))
        // La démo essayée d'abord ne prend que ses propres contenus
        XCTAssertEqual(archive.open(Source.demo.fingerprint).favorites.map(\.id), ["demo:tos"])
        let lib = archive.open(account.fingerprint)
        let newId = Ids.fromURL(url)
        XCTAssertNotEqual(newId, oldId)
        XCTAssertEqual(newId, Ids.fromURL("http://cdn.tv/film.mp4?token=BBB&id=5"), "un jeton renouvelé ne change plus l'identifiant")
        XCTAssertEqual(lib.favorites.map(\.id), ["live:1", newId])
        XCTAssertEqual(lib.resume(newId)?.position, 900)
        XCTAssertEqual(lib.continueWatching().map(\.id), [newId])
        XCTAssertTrue(lib.isWatched("ep:4"))
        XCTAssertNil(archive.legacy)
        try file.save(archive)
        XCTAssertTrue(FileManager.default.fileExists(atPath: old.path))
        // Une autre source ne reçoit rien
        XCTAssertTrue(archive.open("autre").isEmpty)
        XCTAssertEqual(file.load().sources[account.fingerprint]?.favorites.count, 2)
    }

    /// Apple TV : tout tient dans les réglages, sous la limite, même quand les fichiers ont été effacés.
    func testAppleTV() throws {
        let suite = "fluxtv-tests-\(UUID().uuidString)"
        let defaults = try XCTUnwrap(UserDefaults(suiteName: suite))
        defer { defaults.removePersistentDomain(forName: suite) }
        var store = LibraryDefaults(defaults: defaults, copy: LibraryFile(url: dir.appendingPathComponent("library-v2.json")))
        var archive = LibraryArchive()
        _ = archive.open("ancienne", now: Date(timeIntervalSince1970: 1))
        archive.update("ancienne", library((0..<200).map { ContentRef(id: "live:\($0)", kind: .live, name: "Chaîne \($0)") }))
        _ = archive.open("actuelle", now: Date(timeIntervalSince1970: 2))
        var lib = library([movie, live])
        lib.addHistory(movie)
        lib.savePosition(movie, position: 600, duration: 6000, now: Date(timeIntervalSince1970: 1_760_000_000))
        for i in 0..<4000 { lib.markWatched("ep:\(100_000 + i)") }
        archive.update("actuelle", lib)
        try store.save(archive)
        try? FileManager.default.removeItem(at: dir)                       // le système a fait de la place
        XCTAssertEqual(store.load(), archive)
        // Place trop juste : l'autre source, puis les « vus » les plus anciens ; jamais les favoris ni les reprises en place
        // (limite d'après la taille réelle : le contenu n'est compressé que sur les appareils Apple)
        store.maxBytes = LibraryCodec.pack(try LibraryCodec.encode(archive)).count / 3
        try store.save(archive)
        try? FileManager.default.removeItem(at: dir)
        let small = store.load()
        XCTAssertLessThanOrEqual(defaults.data(forKey: LibraryDefaults.key)?.count ?? .max, store.maxBytes)
        XCTAssertNil(small.sources["ancienne"])
        XCTAssertEqual(small.sources["actuelle"]?.favorites.count, 2)
        XCTAssertEqual(small.sources["actuelle"]?.resume("vod:1")?.position, 600)
        // Rien dans les réglages (mise à jour depuis la 1.2) : le fichier, s'il existe encore
        defaults.removeObject(forKey: LibraryDefaults.key)
        try store.copy.save(archive)
        XCTAssertEqual(store.load(), archive)
    }

    // ───────────────────────────── Un abonnement, une bibliothèque ─────────────────────────────

    func testEmpreintes() {
        XCTAssertEqual(Hash.sha256Hex(""), "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")
        XCTAssertEqual(Hash.sha256Hex("abc"), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")
        XCTAssertEqual(Hash.sha256Hex(String(repeating: "a", count: 200)), "c2a908d98f5df987ade41b5fce213067efbcc21ef2240212a41e54b5e7c28ae5")
        func account(_ server: String, _ user: String = "jean", _ pass: String = "x") -> Source {
            .xtream(XtreamAccount(server: server, username: user, password: pass))
        }
        let a = account("http://www.Mon-Serveur.com:8080")
        XCTAssertEqual(a.fingerprint, Hash.short("mon-serveur.com\njean"))
        XCTAssertEqual(a.fingerprint, account("https://mon-serveur.com/", "jean", "autre code").fingerprint, "ni port, ni protocole, ni mot de passe")
        XCTAssertNotEqual(a.fingerprint, account("http://autre.com", "jean").fingerprint)
        XCTAssertNotEqual(a.fingerprint, account("http://mon-serveur.com", "luc").fingerprint)
        let list = Source.playlist(url: "http://cdn.tv/u/liste.m3u?token=1", epg: nil)
        XCTAssertEqual(list.fingerprint, Source.playlist(url: "https://CDN.tv:443/u/liste.m3u?token=2", epg: "http://g/x.xml").fingerprint)
        XCTAssertNotEqual(list.fingerprint, Source.playlist(url: "http://cdn.tv/v/liste.m3u", epg: nil).fingerprint)
        XCTAssertEqual(Source.playlist(url: "http://mon-serveur.com/x?username=jean&password=y", epg: nil).fingerprint, a.fingerprint)
        XCTAssertEqual(Source.demo.fingerprint, "demo")
        XCTAssertEqual(Source.host(of: "http://moi:secret@[2001:db8::1]:8080/x"), "2001:db8::1")
        XCTAssertEqual(Source.path(of: "http://h?x=/a"), "")

        XCTAssertTrue(a.isSameSubscription(as: account("http://nouveau.net:80")))
        XCTAssertFalse(a.isSameSubscription(as: account("http://nouveau.net", "jean", "autre")), "autre mot de passe : peut-être un autre abonnement")
        XCTAssertFalse(a.isSameSubscription(as: .demo))
        func playlist(_ u: String) -> Source { .playlist(url: u, epg: nil) }
        XCTAssertTrue(playlist("http://a.tv/p/8f3a91c2/l.m3u").isSameSubscription(as: playlist("http://b.tv/p/8f3a91c2/l.m3u")))
        XCTAssertFalse(playlist("http://a.tv/playlist.m3u").isSameSubscription(as: playlist("http://b.tv/playlist.m3u")))
        XCTAssertFalse(playlist("http://a.tv/get?username=u&password=1").isSameSubscription(as: playlist("http://b.tv/get?username=u&password=2")))
    }

    func testChaqueSourceGardeSesAffaires() {
        var archive = LibraryArchive()
        _ = archive.open("a")
        archive.update("a", library([live]))
        XCTAssertTrue(archive.open("b").favorites.isEmpty)
        archive.update("b", library([movie]))
        XCTAssertEqual(archive.open("a").favorites.map(\.id), ["live:1"], "les favoris reviennent avec leur source")
        // Nouvelle adresse du même abonnement : tout suit, sans perdre ce que la nouvelle avait déjà
        archive.move(from: "a", to: "b")
        XCTAssertEqual(archive.open("b").favorites.map(\.id), ["vod:1", "live:1"])
        XCTAssertNil(archive.sources["a"])
        archive.move(from: "b", to: "b")
        XCTAssertEqual(archive.sources["b"]?.favorites.count, 2)
    }

    func testReunion() {
        var a = LibraryData(), b = LibraryData()
        a.savePosition(movie, position: 100, duration: 5000, now: Date(timeIntervalSince1970: 10))
        b.savePosition(movie, position: 900, duration: 5000, now: Date(timeIntervalSince1970: 20))
        b.markWatched("vod:2")
        a.merge(b)
        XCTAssertEqual(a.resume("vod:1")?.position, 900, "la reprise la plus récente")
        XCTAssertTrue(a.isWatched("vod:2"))
        var c = LibraryData()
        c.savePosition(movie, position: 50, duration: 5000, now: Date(timeIntervalSince1970: 5))
        a.merge(c)
        XCTAssertEqual(a.resume("vod:1")?.position, 900)
    }

    // ───────────────────────────── Continuer à regarder ─────────────────────────────

    func testZapperNEffacePasLesFilms() {
        var lib = LibraryData()
        lib.addHistory(movie)
        lib.savePosition(movie, position: 1200, duration: 6000)
        for i in 0..<100 { lib.addHistory(ContentRef(id: "live:\(i)", kind: .live, name: "Chaîne \(i)")) }
        XCTAssertEqual(lib.continueWatching().map(\.id), ["vod:1"])
        XCTAssertEqual(lib.history.filter { $0.kind == .live }.count, LibraryData.liveHistoryMax)
        XCTAssertEqual(lib.recentLive().first?.id, "live:99")
        lib.addHistory(ContentRef(id: Ids.replay("1", start: Date()), kind: .other, name: "Replay"))
        XCTAssertFalse(lib.history.contains { Ids.isReplay($0.id) })
    }

    func testVuPendantLeGenerique() {
        XCTAssertTrue(LibraryData.isFinished(position: 23 * 60 - 90, duration: 23 * 60), "épisode de 23 min quitté à 1 min 30 de la fin")
        XCTAssertTrue(LibraryData.isFinished(position: 5700, duration: 6000))
        XCTAssertFalse(LibraryData.isFinished(position: 5400, duration: 6000), "10 min avant la fin d'un film")
        XCTAssertFalse(LibraryData.isFinished(position: 480, duration: 600), "2 min avant la fin d'une vidéo de 10 min")
        XCTAssertFalse(LibraryData.isFinished(position: 10, duration: 0))
        var lib = LibraryData()
        lib.addHistory(episode(1))
        XCTAssertTrue(lib.savePosition(episode(1), position: 23 * 60 - 90, duration: 23 * 60))
        XCTAssertTrue(lib.isWatched(episode(1).id))
    }

    func testEpisodeSuivant() {
        var lib = LibraryData()
        lib.addHistory(episode(1))
        lib.savePosition(episode(1), position: 300, duration: 1400)
        XCTAssertEqual(lib.continueWatching().map(\.id), [episode(1).id])
        lib.savePosition(episode(1), position: 1390, duration: 1400)
        lib.setUpNext(episode(2))
        XCTAssertEqual(lib.continueWatching().map(\.id), [episode(2).id], "la série reste, avec l'épisode suivant")
        XCTAssertTrue(lib.isUpNext(episode(2).id))
        // L'épisode suivant est lancé puis quitté tout de suite : toujours proposé
        lib.addHistory(episode(2))
        XCTAssertEqual(lib.continueWatching().map(\.id), [episode(2).id])
        // Un autre épisode est lancé : l'ancienne proposition tombe
        lib.addHistory(episode(5))
        XCTAssertTrue(lib.continueWatching().isEmpty)
        lib.setUpNext(episode(6))
        // « Retirer de la liste » sur la carte de l'épisode suivant
        lib.removeHistory(episode(6).id)
        XCTAssertTrue(lib.continueWatching().isEmpty)
        XCTAssertFalse(lib.history.contains { $0.seriesId == "9" })
        // Épisode suivant marqué comme vu depuis la fiche
        lib.addHistory(episode(7))
        lib.setUpNext(episode(8))
        lib.markWatched(episode(8).id)
        XCTAssertFalse(lib.isUpNext(episode(8).id))
    }

    func testProchainEpisodeEtSpeciaux() {
        func ep(_ season: Int, _ n: Int) -> Episode {
            Episode(id: "ep:\(season)\(n)", episodeId: "\(season)\(n)", title: "E", season: season, number: n, ext: "mkv", plot: nil, image: nil,
                    durationSecs: nil, url: nil)
        }
        let list = [ep(0, 1), ep(1, 1), ep(1, 2), ep(1, 3)]
        var lib = LibraryData()
        XCTAssertEqual(lib.nextEpisode(in: list)?.episode.id, "ep:11", "la saison 1 avant les épisodes spéciaux")
        lib.savePosition(ContentRef(id: "ep:11", kind: .episode, name: "E"), position: 100, duration: 2000)
        lib.markWatched("ep:12")
        XCTAssertEqual(lib.nextEpisode(in: list)?.episode.id, "ep:13", "une vieille reprise ne passe pas avant l'épisode terminé après elle")
        lib.markWatched("ep:13")
        XCTAssertEqual(lib.nextEpisode(in: list)?.episode.id, "ep:01")
        lib.markWatched("ep:01")
        XCTAssertNil(lib.nextEpisode(in: list))
        XCTAssertNil(lib.nextEpisode(in: []))
    }

    func testOrdreDesFavoris() {
        var lib = library([live, movie, ContentRef(id: "live:2", kind: .live, name: "France 2"), ContentRef(id: "live:3", kind: .live, name: "Masquée"),
                           ContentRef(id: "live:4", kind: .live, name: "Arte")])
        XCTAssertTrue(lib.moveFavorite("live:4", by: -1, among: { $0.id != "live:3" }), "une chaîne masquée n'absorbe pas le déplacement")
        XCTAssertEqual(lib.favorites(of: .live).map(\.id), ["live:1", "live:4", "live:3", "live:2"])
        XCTAssertEqual(lib.favorites[1].id, "vod:1", "les films ne bougent pas")
        XCTAssertFalse(lib.moveFavorite("live:1", by: -1))
        XCTAssertTrue(lib.moveFavorite("live:1", by: 99))
        XCTAssertEqual(lib.favorites(of: .live).last?.id, "live:1")
        XCTAssertFalse(lib.moveFavorite("inconnu", by: 1))
    }
}
