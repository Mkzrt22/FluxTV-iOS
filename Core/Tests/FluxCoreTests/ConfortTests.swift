import XCTest
@testable import FluxCore

/// Langues des pistes, rappels, mise en veille, sauvegarde.
final class ConfortTests: XCTestCase {
    override func tearDown() { Tr.language = .fr }

    // ─────────────── Langues ───────────────

    func testNomsDesLangues() {
        for (code, name) in [("fre", "Français"), ("fra", "Français"), ("fr-FR", "Français"), ("fr-CA", "Français (Canada)"), ("ENG", "Anglais"),
                             ("en-GB", "Anglais (Royaume-Uni)"), ("pt-BR", "Portugais (Brésil)"), ("es-419", "Espagnol (Amérique latine)"),
                             ("French", "Français"), ("Deutsch", "Deutsch"), ("german", "Allemand"), ("zh-Hant", "Chinois (traditionnel)")] {
            XCTAssertEqual(Languages.name(code) ?? code, name, code)
        }
        XCTAssertNil(Languages.name(""))
        XCTAssertNil(Languages.name("Piste 1"))
        Tr.language = .en
        XCTAssertEqual(Languages.name("fre"), "French")
        Tr.language = .pt
        XCTAssertEqual(Languages.name("fre"), "Francês")
        XCTAssertEqual(Languages.name("pt-BR"), "Português (Brasil)")
    }

    func testCleDeLangue() {
        for (raw, key) in [("fre", "fr"), ("fra", "fr"), ("fr-CA", "fr"), ("Français", "fr"), ("ger", "de"), ("deu", "de"), ("por", "pt"), ("pt-BR", "pt")] {
            XCTAssertEqual(Languages.key(raw), key, raw)
        }
        for raw in ["", "und", "mul", "zxx", "mis", "qaa", "Commentaires"] { XCTAssertNil(Languages.key(raw), raw) }
        XCTAssertNil(Languages.key(nil))
    }

    func testPisteDeLaLangueRetenue() {
        let audio = [TrackInfo(id: 1, language: "eng"), TrackInfo(id: 2, language: "fre", title: "Audiodescription"), TrackInfo(id: 3, language: "fra", title: "VFF")]
        XCTAssertEqual(TrackMemory.audio("fr", in: audio), 3, "la piste ordinaire avant l'audiodescription")
        XCTAssertNil(TrackMemory.audio("de", in: audio), "langue absente : le choix du lecteur reste")
        XCTAssertNil(TrackMemory.audio(nil, in: audio))
        let subs = [TrackInfo(id: 5, language: "fre", title: "Forcés"), TrackInfo(id: 6, language: nil, title: "French")]
        XCTAssertEqual(TrackMemory.subtitle("fr", in: subs), 6)
        XCTAssertEqual(TrackMemory.subtitle(TrackMemory.off, in: subs), -1)
        XCTAssertNil(TrackMemory.subtitle("en", in: subs))
        XCTAssertEqual(TrackMemory.audio("fr", in: [audio[1]]), 2, "rien d'autre dans cette langue")
        XCTAssertEqual(audio[2].label(number: 3), "Français · VFF")
        XCTAssertEqual(subs[1].label(number: 2), "Français")
        XCTAssertEqual(TrackInfo(id: 9).label(number: 2), "Piste 2")
        XCTAssertEqual(TrackInfo(id: 9, title: "Commentaires").label(number: 2), "Commentaires")
    }

    // ─────────────── Rappels et mise en veille ───────────────

    private let now = Date(timeIntervalSince1970: 1_800_000_000)
    private let channel = ContentRef(id: "live:1", kind: .live, name: "TF1")
    private func reminder(_ minutes: Double, _ title: String = "Film", on c: ContentRef? = nil) -> Reminder {
        Reminder(channel: c ?? channel, programme: Programme(start: now.addingTimeInterval(minutes * 60), stop: now.addingTimeInterval(minutes * 60 + 5400), title: title))
    }

    func testRappels() throws {
        var lib = LibraryData()
        XCTAssertTrue(lib.addReminder(reminder(120), now: now))
        XCTAssertFalse(lib.addReminder(reminder(120), now: now), "déjà là")
        XCTAssertFalse(lib.addReminder(reminder(-10), now: now), "déjà commencé")
        XCTAssertTrue(lib.addReminder(reminder(30, "Avant"), now: now))
        XCTAssertEqual(lib.reminders.map(\.title), ["Avant", "Film"], "rangés par heure")
        XCTAssertEqual(lib.nextReminder(now: now), now.addingTimeInterval(29 * 60))
        XCTAssertNil(lib.dueReminder(now: now.addingTimeInterval(28 * 60)))
        XCTAssertEqual(lib.dueReminder(now: now.addingTimeInterval(29 * 60))?.title, "Avant", "une minute avant")
        XCTAssertNil(lib.dueReminder(now: now.addingTimeInterval(40 * 60)), "commencé depuis trop longtemps")
        XCTAssertTrue(lib.hasReminder("live:1", Programme(start: now.addingTimeInterval(7200), stop: now.addingTimeInterval(9000), title: "?")))
        XCTAssertEqual(try JSONDecoder().decode(LibraryData.self, from: JSONEncoder().encode(lib)), lib)
        lib.purgeReminders(now: now.addingTimeInterval(125 * 60))
        XCTAssertEqual(lib.reminders.map(\.title), ["Film"])
        lib.removeReminder(lib.reminders[0].id)
        XCTAssertTrue(lib.isEmpty)
        for i in 0..<60 { lib.addReminder(reminder(Double(i + 1)), now: now) }
        XCTAssertEqual(lib.reminders.count, LibraryData.remindersMax)
    }

    func testMiseEnVeille() {
        var t = SleepTimer(minutes: 30, now: now)
        XCTAssertNil(t.check(now: now.addingTimeInterval(28 * 60)))
        XCTAssertEqual(t.check(now: now.addingTimeInterval(29 * 60 + 1)), .warning)
        XCTAssertNil(t.check(now: now.addingTimeInterval(29 * 60 + 5)), "un seul message")
        XCTAssertEqual(t.check(now: now.addingTimeInterval(30 * 60)), .stop)
        XCTAssertEqual(SleepTimer(programme: reminderProgramme).end, reminderProgramme.stop)
    }
    private var reminderProgramme: Programme { Programme(start: now, stop: now.addingTimeInterval(1800), title: "x") }

    // ─────────────── Sauvegarde ───────────────

    private let account = Source.xtream(XtreamAccount(server: "http://panel.test:8080", username: "moi", password: "motdepasse"))

    private var library: LibraryData {
        var lib = LibraryData()
        lib.toggleFavorite(ContentRef(id: "live:12", kind: .live, name: "TF1", image: "http://i/1.png", group: "France", tvgId: "tf1.fr", num: 4, category: "3"))
        lib.toggleFavorite(ContentRef(id: "ser:7", kind: .series, name: "Une série", seriesId: "7", seriesName: "Une série"))
        let film = ContentRef(id: "vod:34", kind: .movie, name: "Un film", image: "http://panel.test:8080/images/a.jpg?token=abc", ext: "mkv")
        let episode = ContentRef(id: "ep:56", kind: .episode, name: "S01E02 · Suite", group: "Une série", ext: "mp4", seriesId: "7", seriesName: "Une série", season: 1, episode: 2)
        lib.addHistory(film)
        lib.addHistory(episode)
        lib.savePosition(film, position: 1200, duration: 6000, now: now)
        lib.markWatched("ep:55")
        lib.choices.countries = ["FR", ""]
        lib.choices.order = ["live": ["3", "1"], "vod": ["20"], "series": ["7"]]
        lib.choices.setHidden(true, Category(id: "9", rawName: "CACHÉE"), .live)
        return lib
    }
    private let live = [Category(id: "1", rawName: "SPORT"), Category(id: "3", rawName: "FR| FRANCE")]

    func testSauvegardeRelue() throws {
        let data = try Backup.make(library, source: account, live: live, tracks: .init(audio: "fr", subtitles: TrackMemory.off), now: now)
        let text = String(decoding: data, as: UTF8.self)
        for secret in ["motdepasse", "moi", "panel.test", "token", "CACHÉE"] { XCTAssertFalse(text.contains(secret), secret) }
        let root = try XCTUnwrap(JSON.object(data))
        XCTAssertEqual(root.int("format"), 2)
        XCTAssertEqual(root.str("source"), account.fingerprint)
        let favorites = try XCTUnwrap(root.arr("favorites") as? [JSONObject])
        XCTAssertEqual(favorites.compactMap { $0.str("url") }, ["{H}/live/{U}/{P}/12.ts", "fluxtv://series/7"])
        XCTAssertEqual(favorites[1].str("id"), "series:7", "la forme d'Android")
        XCTAssertEqual((root.obj("positions")?["vod:34"] as? [Any])?.count, 4)
        XCTAssertEqual(root.obj("settings")?.obj("channel_choices")?.arr("order_live") as? [String], ["FR| FRANCE", "SPORT"])

        let back = try XCTUnwrap(Backup.read(data, source: account, live: live))
        XCTAssertEqual(back.tracks, .init(audio: "fr", subtitles: TrackMemory.off))
        XCTAssertTrue(back.others.isEmpty)
        XCTAssertEqual(back.count, 5)
        XCTAssertEqual(back.library.favorites, library.favorites)
        XCTAssertEqual(back.library.history.map(\.id), ["ep:56", "vod:34"])
        XCTAssertEqual(back.library.history[0], library.history[0])
        XCTAssertEqual(back.library.positions["vod:34"], library.positions["vod:34"])
        XCTAssertTrue(back.library.isWatched("ep:55"))
        XCTAssertEqual(back.library.choices.countries, ["FR", ""])
        XCTAssertEqual(back.library.choices.order, library.choices.order)
        XCTAssertTrue(back.library.choices.hidden.isEmpty)

        // Une reprise plus récente que la sauvegarde n'est pas remplacée
        var mine = LibraryData()
        mine.savePosition(ContentRef(id: "vod:34", kind: .movie, name: "Un film"), position: 3000, duration: 6000, now: now.addingTimeInterval(60))
        mine.merge(back.library)
        XCTAssertEqual(mine.resume("vod:34")?.position, 3000)
        XCTAssertEqual(mine.favorites.count, 2)
    }

    /// Série d'une playlist : son identifiant n'est pas un nombre, elle revient telle quelle (et non comme celle d'un compte).
    func testSauvegardeDUneSerieDePlaylist() throws {
        let playlist = Source.playlist(url: "http://liste.test/l.m3u", epg: nil)
        var lib = LibraryData()
        lib.toggleFavorite(ContentRef(id: "m3us:0a1b2c3d", kind: .series, name: "Une série", seriesId: "0a1b2c3d", seriesName: "Une série"))
        let back = try XCTUnwrap(Backup.read(Backup.make(lib, source: playlist, live: [], tracks: .init(), now: now), source: playlist))
        XCTAssertEqual(back.library.favorites, lib.favorites)
    }

    func testSauvegardeDAndroid() throws {
        let mark = account.fingerprint
        let json = """
            {"app":"FluxTV","format":2,"exported":1800000000,"source":"\(mark)","favorites":[
              {"id":"live:12","name":"TF1","url":"{H}/live/{U}/{P}/12.ts","group":"France","num":4,"arch":3,"src":"\(mark)"},
              {"id":"series:7","name":"Une série","url":"fluxtv://series/7","series":"7","src":"\(mark)"},
              {"id":"u:0123456789abcdef0123456789abcdef","name":"Radio","url":"http://radio.test/flux.mp3","src":"autresource1"},
              {"id":"vod:9","name":"Ailleurs","url":"{H}/movie/{U}/{P}/9.mp4","src":"autresource1"}],
             "history":[{"id":"vod:34","name":"Film","url":"{H}/movie/{U}/{P}/34.mkv","at":1000,"src":"\(mark)"},
                        {"id":"ep:56","name":"Une série S02E05 Titre","url":"{H}/series/{U}/{P}/56.mp4","series":"7","group":"Séries","at":2000,"src":"\(mark)"}],
             "positions":{"vod:34":[1200000,6000000,1799999000000,"\(mark)"],"vod:9":[60000,0,5,"autresource1"]},
             "watched":["ep:55"],"series":{"7":"ep:56"},"others":{"autresource1":{"watched":["vod:8"],"positions":{"vod:34":[30000,60000,9,"autresource1"]}}},
             "settings":{"audio_lang":"fra","sub_lang":"en","subs_off":false,"sort":0,"channel_choices":{"countries":["FR"],"order_vod":["vod:20"]}}}
            """
        let c = try XCTUnwrap(Backup.read(Data(json.utf8), source: account, live: live))
        XCTAssertEqual(c.library.favorites.map(\.id), ["live:12", "ser:7"])
        XCTAssertEqual(c.library.favorites.map(\.kind), [.live, .series])
        XCTAssertEqual(c.library.history.map(\.id), ["ep:56", "vod:34"], "le plus récent d'abord")
        XCTAssertEqual(c.library.history[0].season, 2)
        XCTAssertEqual(c.library.history[0].episode, 5)
        XCTAssertEqual(c.library.history[0].seriesName, "Une série")
        XCTAssertEqual(c.library.history[1].ext, "mkv")
        XCTAssertNil(c.library.history[1].url, "adresse refaite avec le compte en place")
        XCTAssertEqual(c.library.resume("vod:34")?.position, 1200)
        XCTAssertEqual(c.tracks, .init(audio: "fr", subtitles: "en"))
        XCTAssertEqual(c.library.choices.countries, ["FR"])
        XCTAssertEqual(c.library.choices.order, ["vod": ["20"]])
        let other = try XCTUnwrap(c.others["autresource1"])
        XCTAssertEqual(other.favorites.map(\.id), [Ids.fromURL("http://radio.test/flux.mp3"), "vod:9"], "identifiant recalculé d'après l'adresse")
        XCTAssertEqual(other.resume("vod:34")?.position, 30)
        XCTAssertTrue(other.isWatched("vod:8"))
    }

    func testFichiersRefuses() {
        for bad in ["", "null", "[]", "{}", "<html>", #"{"format":1,"favorites":[]}"#, #"{"format":2}"#] {
            XCTAssertNil(Backup.read(Data(bad.utf8), source: account), bad)
        }
        XCTAssertEqual(Backup.read(Data(#"{"format":2,"favorites":[null,3,{"name":"sans identifiant"},{"id":"live:1"}],"positions":{"vod:1":"?","vod:2":[]}}"#.utf8), source: account)?.count, 1)
    }

    func testAdressesQuiNeSortentPas() {
        for url in ["http://h/live/u/p/12.ts", "http://h:80/u/p/12", "http://moi:code@h/x.m3u8", "http://h/x.m3u8?token=1", "http://h/get?password=x",
                    "http://h/play/8f3a9b2c1d0e4f56/tf1", "http://h/x.m3u8?k=1", "http://h/timeshift/u/p/60/2026-01-01:20-00/5.ts"] {
            XCTAssertFalse(Backup.isShareable(url), url)
        }
        for url in ["http://radio.test/flux.mp3", "https://cdn.test/tv/france/tf1.m3u8"] { XCTAssertTrue(Backup.isShareable(url), url) }
        XCTAssertFalse(Backup.carriesAccount("https://image.tmdb.org/t/p/w500/abc.jpg"))
        XCTAssertFalse(Backup.carriesAccount("http://h/images/logo.png?v=3"))
    }
}
