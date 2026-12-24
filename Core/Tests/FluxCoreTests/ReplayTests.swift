import XCTest
@testable import FluxCore

/// Replay des playlists et des comptes Xtream (mêmes cas que l'app Android).
final class ReplayTests: XCTestCase {
    // 5 mars 2024, 20 h 30 → 21 h 15 (heure universelle) ; « maintenant » : 22 h
    private let start = Date(timeIntervalSince1970: 1_709_670_600)
    private var stop: Date { start.addingTimeInterval(45 * 60) }
    private let now = Date(timeIntervalSince1970: 1_709_676_000)

    private func url(_ live: String, _ type: String?, _ source: String? = nil) -> String? {
        Catchup.template(type: type, source: source).flatMap { Catchup.url(live: live, $0, start: start, stop: stop, now: now) }
    }

    func testAdressesParType() {
        let cases: [(live: String, type: String?, source: String?, expected: String?)] = [
            ("http://h/live/1.m3u8", "shift", nil, "http://h/live/1.m3u8?utc=1709670600&lutc=1709676000"),
            ("http://h/1.m3u8?token=a", "timeshift", nil, "http://h/1.m3u8?token=a&utc=1709670600&lutc=1709676000"),
            ("http://h/live/1", "default", "http://h/arch/1?start={utc}&end={utcend}&dur={duration}&now={lutc}",
             "http://h/arch/1?start=1709670600&end=1709673300&dur=2700&now=1709676000"),
            ("http://h/live/1", "default", "http://h/arch/1?s=${start}&e=${end}&d=${duration}&t=${timestamp}&o=${offset}",
             "http://h/arch/1?s=1709670600&e=1709673300&d=2700&t=1709676000&o=5400"),
            ("http://h/live/1", "default", "http://h/{duration:60}/x", "http://h/45/x"),
            ("http://h/live/1.ts", "default", "?from={utc}", "http://h/live/1.ts?from=1709670600"),
            ("http://h/live/1.ts?tok=z", "default", "?from={utc}", "http://h/live/1.ts?tok=z&from=1709670600"),
            ("http://h/1.m3u8", "append", "?utc={utc}&lutc={lutc}", "http://h/1.m3u8?utc=1709670600&lutc=1709676000"),
            ("http://h/1.m3u8?a=1", "append", "?utc={utc}", "http://h/1.m3u8?a=1&utc=1709670600"),
            ("http://h/video/", "append", "{utc}.ts", "http://h/video/1709670600.ts"),
            ("http://h/tf1/index.m3u8", "flussonic", nil, "http://h/tf1/archive-1709670600-2700.m3u8"),
            ("http://h/tf1/video.m3u8?token=a", "fs", nil, "http://h/tf1/archive-1709670600-2700.m3u8?token=a"),
            ("http://h:80/tf1/mpegts", "flussonic", nil, "http://h:80/tf1/archive-1709670600-2700.ts"),
            ("http://h/tf1/index.m3u8", "flussonic-ts", nil, "http://h/tf1/archive-1709670600-2700.ts"),
            ("http://h/tf1/mpegts", "flussonic-hls", nil, "http://h/tf1/archive-1709670600-2700.m3u8"),
            ("http://h/tf1/live", "flussonic", nil, nil),
            ("http://h/1", "inconnu", "http://x/{utc}", "http://x/1709670600"),
            ("http://h/1", nil, "http://x/{utc}", "http://x/1709670600"),
            ("http://h/1", nil, nil, nil), ("http://h/1", "append", nil, nil), ("http://h/1", "default", " ", nil),
            ("http://h/1", "none", "http://x/{utc}", nil), ("http://h/1", "xyz", nil, nil),
        ]
        for c in cases { XCTAssertEqual(url(c.live, c.type, c.source), c.expected, "\(c.type ?? "—") \(c.live)") }
    }

    func testReperesDeDate() {
        func fill(_ t: String, _ zone: String = "UTC") -> String {
            Catchup.expand(t, start: start, stop: stop, now: now, local: TimeZone(identifier: zone) ?? .current)
        }
        XCTAssertEqual(fill("{utc:Y-m-d_H-M-S}|{utcend:YmdHMS}|{lutc:y}"), "2024-03-05_20-30-00|20240305211500|24")
        XCTAssertEqual(fill("${(b)yyyyMMdd'T'HHmmss|UTC}-${(e)HHmm|UTC}"), "20240305T203000-2115")
        XCTAssertEqual(fill("${(b)HH:mm|Europe/Paris}"), "21:30")
        XCTAssertEqual(fill("{Y}-{m}-{d}:{H}-{M}-{S}", "Europe/Paris"), "2024-03-05:21-30-00", "heure de l'appareil")
        XCTAssertEqual(fill("http://h/{zzz}/{utc}"), "http://h/{zzz}/1709670600", "repère inconnu laissé tel quel")
        XCTAssertEqual(fill("{offset:60}"), "90")
    }

    func testReplayAnnonceParLaPlaylist() {
        let c = M3U.catalog(from: """
            #EXTM3U
            #EXTINF:-1 tvg-id="a" catchup="shift" catchup-days="2",A
            http://h/live/1.m3u8
            #EXTINF:-1 tvg-id="b" catchup="default" catchup-source="http://h/arch/2?s={utc}" tvg-rec="4",B
            http://h/live/2
            #EXTINF:-1 tvg-id="c",C sans replay
            http://h/live/3
            #EXTINF:-1 tvg-id="d" catchup="append",D sans gabarit
            http://h/live/4
            #EXTINF:-1 tvg-id="e" catchup="shift" catchup-days="0",E replay coupé
            http://h/live/5
            #EXTINF:-1 catchup="flussonic",F
            http://h/live/6/index.m3u8
            #EXTINF:-1 catchup="shift" catchup-days="30",G
            http://h/live/7.m3u8
            """).live
        XCTAssertEqual(c.map(\.archiveDays), [2, 4, 0, 0, 0, 5, 7])
        XCTAssertEqual(c.map(\.hasReplay), [true, true, false, false, false, true, true])
        XCTAssertEqual(c[1].catchup, Catchup.Template(type: "default", source: "http://h/arch/2?s={utc}"))
        let all = M3U.catalog(from: """
            #EXTM3U catchup="shift" catchup-days="3" x-tvg-url="http://g/guide.xml"
            #EXTINF:-1 tvg-id="a",A
            http://h/live/1.m3u8
            #EXTINF:-1 tvg-id="b" catchup-days="1",B
            http://h/live/2.m3u8
            #EXTINF:-1 tvg-id="c" catchup="none",C
            http://h/live/3.m3u8
            """).live
        XCTAssertEqual(all.map(\.archiveDays), [3, 1, 0], "l'en-tête vaut pour toutes les chaînes")
    }

    func testCeQuiPeutEtreRevu() {
        func channel(_ days: Int) -> LiveChannel { LiveChannel(id: "live:1", streamId: "1", rawName: "A", logo: nil, categoryId: "", tvgId: nil, num: 1, archiveDays: days) }
        func show(_ hoursAgo: Double, _ archive: Bool? = nil) -> Programme {
            Programme(start: now.addingTimeInterval(-hoursAgo * 3600), stop: now.addingTimeInterval(-hoursAgo * 3600 + 5400), title: "x", hasArchive: archive)
        }
        XCTAssertTrue(Catchup.canReplay(channel(3), show(20), now: now))
        XCTAssertFalse(Catchup.canReplay(channel(3), show(80), now: now), "trop ancien")
        XCTAssertFalse(Catchup.canReplay(channel(0), show(20), now: now))
        XCTAssertFalse(Catchup.canReplay(channel(3), show(-1), now: now), "pas commencé")
        XCTAssertFalse(Catchup.canReplay(channel(3), show(20, false), now: now), "le serveur dit ne pas l'avoir")
        XCTAssertTrue(Catchup.canReplay(channel(3), show(1, false), now: now), "en cours : depuis le début, le serveur ne marque que ce qui est fini")
        XCTAssertFalse(Catchup.canReplay(channel(30), show(9 * 24), now: now), "7 jours au plus")
        XCTAssertEqual(Catchup.minutes(from: start.addingTimeInterval(20), to: stop), 45, "de la minute du début à la fin")
        XCTAssertEqual(Catchup.minutes(from: start, to: stop.addingTimeInterval(1)), 46, "minute entamée comprise")
        XCTAssertEqual(Catchup.minutes(from: start, to: start.addingTimeInterval(30 * 3600)), 360, "6 h au plus")
    }

    func testHeureDuServeur() throws {
        func clock(_ zone: String?, _ utc: Int?, _ local: String?) -> ServerClock {
            var o: JSONObject = [:]
            o["timezone"] = zone; o["timestamp_now"] = utc; o["time_now"] = local
            return ServerClock(o)
        }
        let summer = Date(timeIntervalSince1970: 1_780_000_000)
        XCTAssertEqual(clock("Europe/Paris", nil, nil).timeZone.secondsFromGMT(for: summer), 7200)
        // L'heure envoyée confirme le nom : l'heure d'été suit
        let winter = clock("Europe/Paris", 1_709_676_000, "2024-03-05 23:00:04")
        XCTAssertEqual(winter.timeZone.secondsFromGMT(for: summer), 7200)
        // Elle le contredit : c'est elle qui fait foi
        XCTAssertEqual(clock("Europe/Paris", 1_709_676_000, "2024-03-05 22:00:00").timeZone.secondsFromGMT(for: summer), 0)
        // Nom inconnu : l'heure envoyée
        XCTAssertEqual(clock("Mars/Olympus", 1_709_676_000, "2024-03-06 03:30:00").timeZone.secondsFromGMT(), 19_800)
        XCTAssertEqual(clock("", 1_709_676_000, "2030-01-01 00:00:00").timeZone, .current, "heure absurde ignorée")
        XCTAssertFalse(ServerClock().isKnown)
        XCTAssertEqual(try JSONDecoder().decode(ServerClock.self, from: JSONEncoder().encode(winter)), winter)
    }

    func testDeplacementDansUnReplay() throws {
        let channel = LiveChannel(id: "live:1", streamId: "1", rawName: "A", logo: nil, categoryId: "", tvgId: nil, num: 1, archiveDays: 3)
        let r = Replay(channel: channel, programme: Programme(start: start.addingTimeInterval(20), stop: stop, title: "x"), from: start.addingTimeInterval(20))
        XCTAssertEqual(r.jump(to: 600, from: 0, now: now), start.addingTimeInterval(600))
        XCTAssertEqual(r.jump(to: 610, from: 590, now: now), start.addingTimeInterval(660), "une avance va à la minute d'après")
        XCTAssertEqual(r.jump(to: 570, from: 610, now: now), start.addingTimeInterval(540))
        XCTAssertEqual(r.jump(to: -5, from: 30, now: now), start)
        XCTAssertNil(r.jump(to: 2690, from: 2685, now: now), "jamais une avance qui ramène en arrière")
        // Programme en cours : pas plus loin que ce qui est déjà enregistré
        XCTAssertNil(r.jump(to: 1800, from: 60, now: start.addingTimeInterval(900)))
        XCTAssertEqual(Replay(channel: channel, programme: r.programme, from: start.addingTimeInterval(1220)).offset, 1200)
    }

    func testAdresseDuReplay() async throws {
        let panel = FakePanel()
        panel["compte"] = #"{"user_info":{"auth":1,"status":"Active"},"server_info":{"timezone":"Europe/Paris"}}"#
        StubServer.respond { panel.answer($0) }
        let base = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("fluxtv-replay-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: base) }
        let source = Source.xtream(XtreamAccount(server: "http://panel.test:8080", username: "u", password: "p"))
        let channel = LiveChannel(id: "live:42", streamId: "42", rawName: "FR| Arte HD", logo: nil, categoryId: "7", tvgId: nil, num: 1, archiveDays: 3)
        let show = Programme(start: start, stop: stop, title: "Le film")
        // Heure du serveur : demandée si elle n'est pas connue, puis gardée
        let first = await Repository(source: source, http: StubServer.makeHTTP(), cacheBase: base).replay(channel, show, now: now)
        let item = try XCTUnwrap(first)
        XCTAssertEqual(item.url.absoluteString, "http://panel.test:8080/timeshift/u/p/45/2024-03-05:21-30/42.ts")
        XCTAssertEqual(item.title, "Le film")
        XCTAssertFalse(item.isLive)
        XCTAssertTrue(item.subtitle?.hasPrefix("Arte · ") ?? false)
        panel.status = 503
        let later = await Repository(source: source, http: StubServer.makeHTTP(), cacheBase: base).replay(channel, show, from: start.addingTimeInterval(600), now: now)
        XCTAssertEqual(later?.url.absoluteString, "http://panel.test:8080/timeshift/u/p/35/2024-03-05:21-40/42.ts")
        XCTAssertEqual(later?.replay?.offset, 600)
        XCTAssertEqual(panel.calls("compte"), 1)
        // Un replay ne laisse aucune trace
        var lib = LibraryData()
        lib.addHistory(item.ref)
        lib.toggleFavorite(item.ref)
        lib.savePosition(item.ref, position: 900, duration: 2700)
        XCTAssertTrue(lib.isEmpty)
        // Playlist
        let list = LiveChannel(id: "u:1", streamId: nil, rawName: "B", logo: nil, categoryId: "", tvgId: nil, num: 1, archiveDays: 3,
                               catchup: Catchup.Template(type: "shift"), url: "http://h/1.m3u8", userAgent: "Essai")
        let repo = Repository(source: .playlist(url: "http://h/l.m3u", epg: nil), http: StubServer.makeHTTP(), cacheBase: base)
        let other = await repo.replay(list, show, now: now)
        XCTAssertEqual(other?.url.absoluteString, "http://h/1.m3u8?utc=1709670600&lutc=1709676000")
        XCTAssertEqual(other?.userAgent, "Essai")
        let none = await repo.replay(LiveChannel(id: "u:2", streamId: nil, rawName: "C", logo: nil, categoryId: "", tvgId: nil, num: 1, url: "http://h/2"), show, now: now)
        XCTAssertNil(none)
    }
}
