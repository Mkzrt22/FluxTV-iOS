import XCTest
@testable import FluxCore

/// Guide TV : lecture au fil de l'eau, plusieurs guides, chaînes retrouvées par leur nom, programmes passés.
final class GuideTests: XCTestCase {
    private let now = Date(timeIntervalSince1970: 1_800_000_000)
    private var base = URL(fileURLWithPath: "/")

    override func setUp() { base = URL(fileURLWithPath: NSTemporaryDirectory()).appendingPathComponent("fluxtv-guide-\(UUID().uuidString)") }
    override func tearDown() { try? FileManager.default.removeItem(at: base) }

    private func stamp(_ d: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(secondsFromGMT: 0)
        f.dateFormat = "yyyyMMddHHmmss '+0000'"
        return f.string(from: d)
    }

    private func show(_ channel: String, _ title: String, _ hours: ClosedRange<Double>, from: Date, stop: Bool = true, desc: String? = nil) -> String {
        "<programme channel=\"\(channel)\" start=\"\(stamp(from.addingTimeInterval(hours.lowerBound * 3600)))\""
            + (stop ? " stop=\"\(stamp(from.addingTimeInterval(hours.upperBound * 3600)))\"" : "")
            + "><title>\(title)</title>" + (desc.map { "<desc>\($0)</desc>" } ?? "") + "</programme>"
    }

    private func channel(_ name: String, _ tvg: String?, days: Int = 0) -> LiveChannel {
        LiveChannel(id: "u:" + name, streamId: nil, rawName: name, logo: nil, categoryId: "", tvgId: tvg, num: 0, archiveDays: days,
                    catchup: days > 0 ? Catchup.Template(type: "shift") : nil, url: "http://h/" + name)
    }

    func testChainesParIdentifiantEtParNom() {
        let xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><tv>"
            + "<channel id=\"c1\"><display-name lang=\"fr\">TF1 HD</display-name><display-name>TF 1</display-name></channel>"
            + "<channel id=\"c2\"><display-name>CANAL+ HD</display-name></channel><channel id=\"c3\"><display-name>Canal</display-name></channel>"
            + "<channel id=\"c9\"><display-name>TF1</display-name></channel>"
            + show("c1", "Journal &amp; météo", 0...1, from: now, desc: "Les <![CDATA[titres]]> du jour") + show("c2", "Film", 0...2, from: now)
            + show("c3", "Autre", 0...2, from: now) + show("c9", "Doublon", 0...2, from: now) + show("Arte.FR", "Concert", 0...1, from: now) + "</tv>"
        let channels = [channel("FR| TF1 FHD", nil), channel("Canal+", "inconnu.fr"), channel("ARTE", " arte.fr "), channel("Sans rien", nil)]
        let guide = XMLTV.parse(Data(xml.utf8), XMLTV.Wanted(channels), now: now)
        XCTAssertEqual(guide[XMLTV.nameKey(channels[0].rawName)]?.map(\.title), ["Journal & météo"], "la première chaîne déclarée sous un nom le garde")
        XCTAssertEqual(guide[XMLTV.nameKey(channels[0].rawName)]?.first?.desc, "Les titres du jour")
        XCTAssertEqual(guide[XMLTV.nameKey(channels[1].rawName)]?.map(\.title), ["Film"], "« Canal » n'est pas « Canal+ »")
        XCTAssertEqual(guide["arte.fr"]?.map(\.title), ["Concert"])
        XCTAssertNil(guide[XMLTV.nameKey("Sans rien")])
    }

    func testFenetreEtFinsManquantes() {
        let xml = "<tv>" + show("a", "Trop vieux", -50...(-49), from: now) + show("a", "Hier", -20...(-19), from: now) + show("a", "Récent", -2...(-1), from: now)
            + show("b", "Hier aussi", -20...(-19), from: now) + show("b", "Trop vieux", -80...(-79), from: now) + show("a", "Après-demain", 40...41, from: now)
            + show("a", "Sans fin", 0...0, from: now, stop: false) + show("a", "Suivant", 1.5...1.5, from: now, stop: false)
            + show("a", "Suivant", 1.5...3, from: now) + show("a", String(repeating: "long ", count: 3), 5...6, from: now, desc: String(repeating: "mot ", count: 300)) + "</tv>"
        let guide = XMLTV.parse(Data(xml.utf8), XMLTV.Wanted([channel("A", "a"), channel("B", "b", days: 3)]), now: now)
        let a = guide["a"] ?? []
        XCTAssertEqual(a.map(\.title), ["Récent", "Sans fin", "Suivant", "long long long"])
        XCTAssertEqual(a[1].stop, a[2].start, "la fin manquante est le début du suivant")
        XCTAssertLessThanOrEqual(a[3].desc?.count ?? 0, XMLTV.descriptionMax)
        XCTAssertTrue(a[3].desc?.hasSuffix("mot…") ?? false)
        XCTAssertEqual(guide["b"]?.map(\.title), ["Hier aussi"], "3 jours gardés : la chaîne a le replay")
    }

    func testGuideCoupeOuAbime() {
        let xml = "<tv>" + show("a", "Lu", 0...1, from: now) + "<programme channel=\"a\" start=\"\(stamp(now.addingTimeInterval(7200)))\"><title>Cou"
        XCTAssertEqual(XMLTV.parse(Data(xml.utf8), wanted: ["a"], now: now)["a"]?.map(\.title), ["Lu"])
        XCTAssertTrue(XMLTV.parse(Data("<html>Maintenance".utf8), wanted: ["a"], now: now).isEmpty)
        XCTAssertTrue(XMLTV.parse(Data(), wanted: ["a"], now: now).isEmpty)
    }

    func testGuideRangeSurLAppareil() throws {
        let list = [Programme(start: now, stop: now.addingTimeInterval(3600), title: "Un\ttitre\nsur deux lignes", desc: "Résumé « long »…"),
                    Programme(start: now.addingTimeInterval(3600), stop: now.addingTimeInterval(7200), title: "Suite")]
        let file = base.appendingPathComponent("guide.txt")
        try GuideFile.write(["a": list, "\u{1}tf1": [list[1]], "vide": []], signature: "s1", to: file)
        let read = try XCTUnwrap(GuideFile(file, signature: "s1"))
        XCTAssertEqual(read.programmes("a").map(\.title), ["Un titre sur deux lignes", "Suite"])
        XCTAssertEqual(read.programmes("a")[0].desc, "Résumé « long »…")
        XCTAssertNil(read.programmes("a")[1].desc)
        XCTAssertEqual(read.programmes("\u{1}tf1"), [list[1]])
        XCTAssertEqual(read.programmes("inconnue"), [])
        XCTAssertNil(GuideFile(file, signature: "s2"), "fait pour d'autres chaînes")
        XCTAssertNotNil(GuideFile(file, signature: nil))
        try Data("n'importe quoi\n".utf8).write(to: file)
        XCTAssertNil(GuideFile(file, signature: nil))
    }

    func testFenetrePropre() {
        func p(_ a: Double, _ b: Double, _ t: String) -> Programme { Programme(start: now.addingTimeInterval(a * 60), stop: now.addingTimeInterval(b * 60), title: t) }
        let list = [p(60, 120, "B"), p(0, 70, "A"), p(1, 30, "a"), p(120, 120, "vide"), p(60, 90, "doublon"), p(200, 260, "C")]
        XCTAssertEqual(Programme.window(list, from: now, to: now.addingTimeInterval(180 * 60)), [p(0, 60, "A"), p(60, 120, "B")])
        XCTAssertEqual(Programme.window(list, from: now.addingTimeInterval(3600), to: now.addingTimeInterval(86_400)).map(\.title), ["B", "C"])
        XCTAssertEqual(Programme.window([], from: now, to: now), [])
    }

    func testAdressesDeGuide() {
        XCTAssertEqual(M3U.guideURLs("http://a/g.xml, https://b/g.xml.gz;http://c/x?ids=1,2 http://a/g.xml"),
                       ["http://a/g.xml", "https://b/g.xml.gz", "http://c/x?ids=1,2"])
        XCTAssertEqual(M3U.guideURLs(nil), [])
        XCTAssertEqual(M3U.guideURLs("guide.xml"), [])
    }

    /// Réponses par adresse, modifiables, comptées.
    private final class Site: @unchecked Sendable {
        private let lock = NSLock()
        private var pages: [String: String] = [:]
        private var counts: [String: Int] = [:]
        subscript(_ path: String) -> String? {
            get { lock.lock(); defer { lock.unlock() }; return pages[path] }
            set { lock.lock(); pages[path] = newValue; lock.unlock() }
        }
        func calls(_ path: String) -> Int { lock.lock(); defer { lock.unlock() }; return counts[path] ?? 0 }
        func answer(_ url: URL) -> (Int, Data) {
            lock.lock(); defer { lock.unlock() }
            counts[url.path, default: 0] += 1
            return pages[url.path].map { (200, Data($0.utf8)) } ?? (404, Data())
        }
    }

    func testPlusieursGuidesPourUnePlaylist() async throws {
        let site = Site(), now = Date()
        StubServer.respond { site.answer($0) }
        site["/l.m3u"] = "#EXTM3U x-tvg-url=\"http://s.test/g1.xml,http://s.test/perdu.xml,http://s.test/g2.xml\"\n"
            + "#EXTINF:-1 tvg-id=\"a\",A\nhttp://s.test/live/1.m3u8\n#EXTINF:-1,FR| Bé HD\nhttp://s.test/live/2.m3u8\n#EXTINF:-1,C\nhttp://s.test/live/3.m3u8\n"
        site["/g1.xml"] = "<tv>" + show("a", "Premier guide", -0.5...1, from: now) + "</tv>"
        site["/g2.xml"] = "<tv><channel id=\"b\"><display-name>BE</display-name></channel>" + show("a", "Second guide", -0.5...1, from: now) + show("b", "Par le nom", -0.5...1, from: now) + "</tv>"
        let source = Source.playlist(url: "http://s.test/l.m3u", epg: nil)
        func open() -> Repository { Repository(source: source, http: StubServer.makeHTTP(), cacheBase: base) }
        func titles(_ repo: Repository, _ i: Int) async throws -> [String] {
            let channels = try await repo.live().channels
            return await repo.programmes(for: channels[i]).map(\.title)
        }
        let repo = open()
        let first = try await titles(repo, 0), byName = try await titles(repo, 1), nothing = try await titles(repo, 2)
        XCTAssertEqual(first, ["Premier guide"], "le premier guide qui connaît la chaîne")
        XCTAssertEqual(byName, ["Par le nom"])
        XCTAssertEqual(nothing, [])
        let channels = try await repo.live().channels
        let gap = await repo.guideGap(for: channels[2])
        XCTAssertEqual(gap, .notListed)
        let day = await repo.programmes(for: channels[0], from: now.addingTimeInterval(-3600), to: now.addingTimeInterval(3600))
        XCTAssertEqual(day.map(\.title), ["Premier guide"])
        XCTAssertEqual(site.calls("/g1.xml"), 1)
        // Lancement suivant : le guide rangé sur l'appareil sert, sans téléchargement
        let again = try await titles(open(), 1)
        XCTAssertEqual(again, ["Par le nom"])
        XCTAssertEqual(site.calls("/g1.xml"), 1)
        let left = try FileManager.default.subpathsOfDirectory(atPath: base.path).filter { $0.hasSuffix(".tmp") }
        XCTAssertEqual(left, [], "les fichiers téléchargés ne restent pas")
        // Serveurs en panne au moment de refaire le guide : l'ancien sert encore
        site["/g1.xml"] = nil; site["/g2.xml"] = nil
        let third = open()
        try await third.refresh()
        let kept = try await titles(third, 0)
        XCTAssertEqual(kept, ["Premier guide"])
    }

    func testPlaylistSansGuide() async throws {
        let site = Site()
        StubServer.respond { site.answer($0) }
        site["/l.m3u"] = "#EXTM3U\n#EXTINF:-1,A\nhttp://s.test/live/1.m3u8\n"
        let repo = Repository(source: .playlist(url: "http://s.test/l.m3u", epg: nil), http: StubServer.makeHTTP(), cacheBase: base)
        let a = try await repo.live().channels[0]
        let list = await repo.programmes(for: a), gap = await repo.guideGap(for: a)
        XCTAssertEqual(list, [])
        XCTAssertEqual(gap, .noGuide)
        // Guide indiqué mais injoignable
        let other = Repository(source: .playlist(url: "http://s.test/l.m3u", epg: "http://s.test/perdu.xml"), http: StubServer.makeHTTP(), cacheBase: base)
        _ = await other.programmes(for: a)
        let missing = await other.guideGap(for: a)
        XCTAssertEqual(missing, .unavailable)
    }

    func testGuideCompletDUnCompte() async throws {
        let panel = FakePanel(), now = Date()
        func listing(_ title: String, _ hours: Double, _ archive: Int?) -> String {
            "{\"title\":\"\(Data(title.utf8).base64EncodedString())\",\"start_timestamp\":\"\(Int(now.timeIntervalSince1970 + hours * 3600))\","
                + "\"stop_timestamp\":\"\(Int(now.timeIntervalSince1970 + hours * 3600 + 3600))\"" + (archive.map { ",\"has_archive\":\($0)" } ?? "") + "}"
        }
        panel["get_simple_data_table"] = "{\"epg_listings\":[" + [listing("Vieux", -100, 1), listing("Hier", -20, 1), listing("Coupé", -10, 0), listing("Direct", -0.5, 0)].joined(separator: ",") + "]}"
        panel["get_short_epg"] = "{\"epg_listings\":[" + listing("Direct", -0.5, nil) + "]}"
        StubServer.respond { panel.answer($0) }
        let source = Source.xtream(XtreamAccount(server: "http://panel.test", username: "u", password: "p"))
        let repo = Repository(source: source, http: StubServer.makeHTTP(), cacheBase: base)
        let c = LiveChannel(id: "live:1", streamId: "1", rawName: "A", logo: nil, categoryId: "", tvgId: nil, num: 1, archiveDays: 2)
        let from = now.addingTimeInterval(-7 * 86_400), to = now.addingTimeInterval(86_400)
        let list = await repo.programmes(for: c, from: from, to: to)
        XCTAssertEqual(list.map(\.title), ["Hier", "Coupé", "Direct"], "les jours gardés par la chaîne")
        XCTAssertEqual(list.map(\.hasArchive), [true, false, false])
        XCTAssertEqual(list.map { Catchup.canReplay(c, $0, now: now) }, [true, false, true])
        let short = await repo.programmes(for: c)
        XCTAssertEqual(short.map(\.hasArchive), [nil], "le serveur n'en dit rien")
        _ = await repo.programmes(for: c, from: from, to: to)
        XCTAssertEqual(panel.calls("get_simple_data_table"), 1, "gardé 20 min")
        // Serveur qui ne connaît pas cette demande : les prochains programmes
        panel["get_simple_data_table"] = #"{"user_info":{"auth":1}}"#
        let c2 = LiveChannel(id: "live:2", streamId: "2", rawName: "B", logo: nil, categoryId: "", tvgId: nil, num: 2)
        let fallback = await repo.programmes(for: c2, from: from, to: to)
        XCTAssertEqual(fallback.map(\.title), ["Direct"])
        // Panne : rien, et on sait pourquoi
        panel.status = 503
        let c3 = LiveChannel(id: "live:3", streamId: "3", rawName: "C", logo: nil, categoryId: "", tvgId: nil, num: 3)
        let none = await repo.programmes(for: c3, from: from, to: to), gap = await repo.guideGap(for: c3)
        XCTAssertEqual(none, [])
        XCTAssertEqual(gap, .unavailable)
    }

    func testGuideDeLaDemonstration() async {
        let repo = Repository(source: .demo, cacheBase: base), now = Date()
        let channel = Demo.channels[1]
        let day = await repo.programmes(for: channel, from: now.addingTimeInterval(-6 * 3600), to: now.addingTimeInterval(6 * 3600))
        XCTAssertEqual(day.count, 13)
        XCTAssertEqual(day.filter { Catchup.canReplay(channel, $0, now: now) }.count, 7, "programmes passés et en cours")
        let onNow = await repo.programmes(for: channel)
        XCTAssertEqual(Programme.nowNext(onNow).now, Programme.nowNext(day).now, "les mêmes programmes partout")
    }
}
