import XCTest
@testable import FluxCore

/// Options du lecteur (avance rapide, pistes, infos techniques) et cases du guide en grille.
final class OptionsTests: XCTestCase {
    private let t0 = Date(timeIntervalSince1970: 1_800_000_000)

    override func setUp() { Tr.language = .fr }
    override func tearDown() { Tr.language = .fr }

    func testAvanceRapide() {
        var ramp = SeekRamp(), now = t0
        // Appuis espacés : toujours 10 secondes
        for _ in 0..<5 { now += 2; XCTAssertEqual(ramp.step(forward: true, now: now), 10) }
        // Touche maintenue : les pas grandissent, sans dépasser cinq minutes
        now += 5
        let held = (0..<30).map { _ -> Double in now += 0.2; return ramp.step(forward: true, now: now) }
        XCTAssertEqual(held.first, 10)
        XCTAssertEqual(held.last, 300)
        XCTAssertEqual(held, held.sorted())
        // Changer de sens repart de 10 secondes
        XCTAssertEqual(ramp.step(forward: false, now: now + 0.2), -10)
        XCTAssertEqual(ramp.step(forward: true, now: now + 0.4), 10)
    }

    /// Replay : le serveur annonce souvent une durée fausse, celle du programme fait foi.
    func testDureeConnueDAvance() {
        var s = PlaybackSupervisor(isLive: false, length: 3600, now: t0)
        s.pictureAppeared()
        s.time(0, duration: 120, now: t0)
        s.time(1, duration: 120, now: t0 + 1)
        XCTAssertEqual(s.duration, 3600)
        // Coupé à deux minutes : ce n'est pas la fin du programme
        for i in 2...119 { s.time(Double(i), duration: 120, now: t0 + Double(i)) }
        XCTAssertNil(s.signal(.ended, now: t0 + 120))
        XCTAssertEqual(s.phase, .reconnecting)
        // Sans durée connue, celle du moteur compte
        var film = PlaybackSupervisor(isLive: false, now: t0)
        film.time(0, duration: 5400, now: t0)
        XCTAssertEqual(film.duration, 5400)
    }

    func testNomsDesPistesDeVLC() {
        func track(_ raw: String) -> TrackInfo { TrackInfo(id: 1, vlcName: raw) }
        XCTAssertEqual(track("VFF - [French]").label(number: 1), "Français · VFF")
        XCTAssertEqual(track("Track 2 - [English]").label(number: 2), "Anglais")
        XCTAssertEqual(track("Track 3").label(number: 3), "Piste 3")
        XCTAssertEqual(track("Commentaires").label(number: 4), "Commentaires")
        XCTAssertEqual(track("Track 1 - [Greek, Modern]").languageKey, "el")
        XCTAssertEqual(track("SDH - [Portuguese]").languageKey, "pt")
        XCTAssertEqual(track(" Track 12 - [Portuguese] ").label(number: 1), "Portugais")
    }

    func testInfosTechniques() {
        var i = MediaInfo()
        XCTAssertEqual(i.lines.map(\.title), ["Images perdues"])
        i.width = 1920; i.height = 1080; i.frameRate = 23.976
        i.videoCodec = "H.264"; i.audioCodec = "AAC"; i.channels = 2; i.sampleRate = 44_100
        i.bitrate = 4_250_000; i.lostPictures = 3; i.container = "mkv"
        XCTAssertEqual(i.lines.map(\.value), ["1920 × 1080 · 23,98 images/s", "H.264", "AAC · Stéréo · 44,1 kHz", "MKV", "4,25 Mbit/s", "3"])
        Tr.language = .en
        XCTAssertEqual(i.lines[0].value, "1920 × 1080 · 23.98 fps")
        XCTAssertEqual(MediaInfo.number(50), "50")
        XCTAssertEqual(MediaInfo.number(4.5), "4.5")
        XCTAssertEqual(MediaInfo.number(100), "100")
        func fourcc(_ s: String) -> UInt32 { s.utf8.reversed().reduce(0) { $0 << 8 | UInt32($1) } }
        XCTAssertEqual(MediaInfo.codec(fourcc("h264")), "H.264")
        XCTAssertEqual(MediaInfo.codec(fourcc("a52 ")), "AC3 (Dolby Digital)")
        XCTAssertEqual(MediaInfo.codec(fourcc("xyz1")), "XYZ1")
        Tr.language = .fr
        XCTAssertEqual(PlaybackSpeed.all.map(PlaybackSpeed.label), ["0,75×", "Normale", "1,25×", "1,5×", "2×"])
    }

    // ───────────────────────────── Guide en grille ─────────────────────────────

    private func programme(_ start: Double, _ stop: Double, _ title: String) -> Programme {
        Programme(start: t0 + start * 60, stop: t0 + stop * 60, title: title)
    }

    private func row(_ list: [Programme], _ from: Double = 0, _ to: Double = 120) -> [String] {
        GuideCell.row(list, from: t0 + from * 60, to: t0 + to * 60).map {
            "\(Int($0.start.timeIntervalSince(t0) / 60))-\(Int($0.stop.timeIntervalSince(t0) / 60)) \($0.programme?.title ?? "—")"
        }
    }

    func testCasesDUneLigne() {
        XCTAssertEqual(row([]), ["0-120 —"])
        // Coupées aux bords de la fenêtre
        XCTAssertEqual(row([programme(-30, 40, "A"), programme(40, 200, "B")]), ["0-40 A", "40-120 B"])
        // Trous comblés, au début, au milieu et à la fin
        XCTAssertEqual(row([programme(10, 40, "A"), programme(60, 90, "B")]), ["0-10 —", "10-40 A", "40-60 —", "60-90 B", "90-120 —"])
        // Trou d'une minute : pas de case illisible
        XCTAssertEqual(row([programme(0, 59, "A"), programme(60, 120, "B")]), ["0-60 A", "60-120 B"])
        XCTAssertEqual(row([programme(1, 60, "A"), programme(60, 119, "B")]), ["0-60 A", "60-120 B"])
        // Hors de la fenêtre
        XCTAssertEqual(row([programme(-60, 0, "A"), programme(120, 150, "B")]), ["0-120 —"])
        XCTAssertEqual(GuideCell.row([], from: t0, to: t0), [])
    }

    /// Quelle que soit la liste, les cases se suivent et couvrent exactement la fenêtre.
    func testLigneToujoursPleine() {
        var seed: UInt64 = 42
        func random(_ n: Int) -> Double { seed = seed &* 6364136223846793005 &+ 1442695040888963407; return Double((seed >> 33) % UInt64(n)) }
        for _ in 0..<300 {
            let raw = (0..<Int(random(12))).map { i -> Programme in let s = random(300) - 90; return programme(s, s + random(120), "P\(i)") }
            let from = t0, to = t0 + 7200
            let cells = GuideCell.row(Programme.window(raw, from: from, to: to), from: from, to: to)
            XCTAssertEqual(cells.first?.start, from)
            XCTAssertEqual(cells.last?.stop, to)
            for (a, b) in zip(cells, cells.dropFirst()) { XCTAssertEqual(a.stop, b.start) }
            XCTAssertTrue(cells.allSatisfy { $0.length > 0 })
            XCTAssertEqual(Set(cells.map(\.id)).count, cells.count)
        }
    }

    func testFenetreDuGuide() {
        let w = GuideWindow.now(7200, t0 + 1000)
        XCTAssertEqual(w.start.timeIntervalSince1970.truncatingRemainder(dividingBy: 1800), 0)
        XCTAssertTrue(w.start <= t0 + 1000 && t0 + 1000 < w.start + 1800)
        XCTAssertEqual(w.marks.count, 4)
        XCTAssertEqual(w.moved(by: 3600).start, w.start + 3600)
        XCTAssertEqual(w.place(w.start + 1800), 0.25)
        XCTAssertNil(w.place(w.start - 1))
        XCTAssertNil(w.place(w.end + 1))
    }
}
