import XCTest
@testable import FluxCore

/// Lecture simulée : une seconde de lecture par appel, sans attendre.
private struct Film {
    var s: PlaybackSupervisor
    var now = Date(timeIntervalSince1970: 1_800_000_000)
    var t: Double
    var actions: [PlaybackSupervisor.Action] = []

    init(live: Bool = false, local: Bool = false, startAt: Double? = nil) {
        s = PlaybackSupervisor(isLive: live, isLocal: local, startAt: startAt, now: now)
        t = startAt ?? 0
    }

    private mutating func add(_ a: PlaybackSupervisor.Action?) { if let a { actions.append(a) } }

    /// L'image avance pendant `seconds`.
    mutating func play(_ seconds: Int, duration: Double = 0) {
        s.pictureAppeared()
        s.time(t, duration: duration, now: now)
        for _ in 0..<seconds {
            now += 1; t += 1
            s.time(t, duration: duration, now: now)
            add(s.tick(now: now))
        }
    }
    /// Rien ne vient pendant `seconds`.
    mutating func wait(_ seconds: Int) { for _ in 0..<seconds { now += 1; add(s.tick(now: now)) } }
    mutating func signal(_ x: PlaybackSupervisor.Signal) { add(s.signal(x, now: now)) }
    mutating func take() -> [PlaybackSupervisor.Action] { defer { actions = [] }; return actions }
}

final class LectureTests: XCTestCase {

    func testVraieFin() {
        var f = Film()
        f.play(5990, duration: 6000)
        f.signal(.ended)
        XCTAssertEqual(f.take(), [.finish])
        // Générique quitté par le fichier à 4 min de la fin d'un film de 2 h : c'est la fin
        var g = Film(startAt: 6900)
        g.play(60, duration: 7200)
        g.signal(.ended)
        XCTAssertEqual(g.take(), [.finish])
        // Vidéo courte : deux minutes avant la fin d'une vidéo de 5 min, ce n'est pas la fin
        var h = Film()
        h.play(180, duration: 300)
        h.signal(.ended)
        XCTAssertEqual(h.take(), [])
        XCTAssertEqual(h.s.phase, .reconnecting)
        // Vidéo de la démonstration
        var d = Film(local: true)
        d.play(3, duration: 600)
        d.signal(.ended)
        XCTAssertEqual(d.take(), [.finish])
        // Durée inconnue
        var u = Film()
        u.play(90)
        u.signal(.ended)
        XCTAssertEqual(u.take(), [.finish])
        var v = Film()
        v.play(20)
        v.signal(.ended)
        XCTAssertEqual(v.take(), [])
    }

    func testCoupureDuServeurPendantUnFilm() {
        var f = Film()
        f.play(1800, duration: 6000)
        f.signal(.ended)
        XCTAssertEqual(f.take(), [], "ni « vu », ni fermé")
        XCTAssertEqual(f.s.phase, .reconnecting)
        f.wait(2)
        XCTAssertEqual(f.take(), [.reopen(at: 1800, otherFormat: false)])
        // Le moteur annonce zéro avant de sauter au bon endroit : la position gardée ne bouge pas
        f.s.time(0, duration: 6000, now: f.now)
        f.s.time(0.4, duration: 6000, now: f.now + 0.5)
        XCTAssertEqual(f.s.position, 1800)
        f.now += 1
        f.play(40, duration: 6000)
        XCTAssertEqual(f.s.phase, .playing)
        XCTAssertEqual(f.s.position, 1840)
        // Après 30 s de lecture stable, trois nouveaux essais sont possibles
        f.signal(.failed)
        var opened = 0
        for _ in 0..<60 { f.wait(1); if !f.take().isEmpty { opened += 1; f.signal(.failed) } }
        XCTAssertEqual(opened, 3)
        XCTAssertEqual(f.s.phase, .stopped(.interrupted))
        XCTAssertEqual(f.s.position, 1840, "la reprise n'est pas perdue")
        f.wait(600)
        XCTAssertEqual(f.take(), [], "un film arrêté attend « Réessayer »")
        XCTAssertEqual(f.s.retry(now: f.now), .reopen(at: 1840, otherFormat: false))
        XCTAssertEqual(f.s.phase, .reconnecting)
    }

    func testDureeAnnonceeTropLongue() {
        var f = Film()
        f.play(5400, duration: 6000)
        f.signal(.ended)
        f.wait(2)
        XCTAssertEqual(f.take(), [.reopen(at: 5400, otherFormat: false)])
        f.play(2, duration: 6000)
        f.signal(.ended)
        XCTAssertEqual(f.take(), [.finish], "arrêté deux fois au même endroit, vers la fin")
        // Au début du film, deux arrêts au même endroit restent une panne
        var g = Film()
        g.play(300, duration: 6000)
        for _ in 0..<4 { g.signal(.ended); g.wait(8) }
        XCTAssertFalse(g.take().contains(.finish))
        XCTAssertEqual(g.s.phase, .stopped(.interrupted))
    }

    func testDirectFige() {
        var f = Film(live: true)
        f.play(100)
        f.wait(4)
        XCTAssertEqual(f.s.phase, .waiting, "indicateur au bout de quelques secondes")
        XCTAssertEqual(f.take(), [])
        f.wait(6)
        XCTAssertEqual(f.take(), [.reopen(at: nil, otherFormat: false)])
        XCTAssertEqual(f.s.phase, .reconnecting)
        // Toujours rien : autre format au 2e essai, puis message après cinq essais
        f.wait(200)
        let more = f.take()
        XCTAssertEqual(more.first, .reopen(at: nil, otherFormat: true))
        XCTAssertEqual(f.s.phase, .stopped(.interrupted))
        XCTAssertGreaterThan(more.count, 5, "et un essai discret toutes les 30 s derrière le message")
        // La chaîne revient toute seule : le message disparaît
        f.play(40)
        XCTAssertEqual(f.s.phase, .playing)
        XCTAssertFalse(f.s.needsOtherFormat, "elle marchait dans le format habituel")
    }

    func testDirectQuiSArretePuisRepart() {
        var f = Film(live: true)
        f.play(60)
        f.signal(.ended)
        f.signal(.failed)                                    // le moteur annonce parfois les deux
        f.wait(1)
        XCTAssertEqual(f.take(), [.reopen(at: nil, otherFormat: false)])
        // Flux qui démarre puis casse aussitôt : pas de boucle sans fin
        var n = 0
        while f.s.failure == nil, n < 50 {
            f.play(2)
            f.signal(.failed)
            f.s.time(f.t + 0.3, now: f.now)                  // dernière position annoncée après l'erreur
            for _ in 0..<10 where f.actions.isEmpty { f.wait(1) }
            n += f.take().count
        }
        XCTAssertEqual(n, 4)
        XCTAssertEqual(f.s.phase, .stopped(.interrupted))
    }

    func testChaineSeulementEnHLS() {
        var f = Film(live: true)
        f.signal(.failed)
        XCTAssertEqual(f.s.phase, .opening)
        f.wait(1)
        XCTAssertEqual(f.take(), [.reopen(at: nil, otherFormat: false)])
        f.signal(.failed)
        f.wait(2)
        XCTAssertEqual(f.take(), [.reopen(at: nil, otherFormat: true)])
        f.play(3)
        XCTAssertTrue(f.s.needsOtherFormat, "l'autre format servira pour les chaînes suivantes")
        f.play(40)
        f.signal(.failed)
        f.wait(1)
        XCTAssertEqual(f.take(), [.reopen(at: nil, otherFormat: true)], "rouverte d'abord dans le format qui marche")
        // Chaîne morte dans les deux formats : message au bout de trois ouvertures
        var g = Film(live: true)
        g.signal(.failed); g.wait(1); g.signal(.failed); g.wait(2); g.signal(.failed)
        XCTAssertEqual(g.take().count, 2)
        XCTAssertEqual(g.s.phase, .stopped(.noAnswer))
    }

    func testServeurMuet() {
        var f = Film()
        f.wait(29)
        XCTAssertEqual(f.take(), [])
        f.wait(1)
        XCTAssertEqual(f.take(), [.reopen(at: nil, otherFormat: false)])
        f.wait(120)
        XCTAssertEqual(f.s.phase, .stopped(.noAnswer))
        XCTAssertEqual(f.take().count, 2)
        // Image présente mais heure immobile (certains flux) : on n'y touche pas
        var g = Film(live: true)
        g.s.pictureAppeared()
        g.wait(120)
        XCTAssertEqual(g.take(), [])
        // Rouverte après une coupure, première image affichée puis plus rien : surveillée quand même
        var r = Film()
        r.play(100, duration: 6000)
        r.wait(20)
        XCTAssertEqual(r.take(), [.reopen(at: 100, otherFormat: false)])
        r.s.pictureAppeared()
        r.wait(30)
        XCTAssertEqual(r.take(), [.reopen(at: 100, otherFormat: false)])
        // Film lent : 15 s de chargement au milieu ne relancent rien
        var h = Film()
        h.play(100, duration: 6000)
        h.wait(15)
        XCTAssertEqual(h.take(), [])
        h.play(1, duration: 6000)
        XCTAssertEqual(h.s.phase, .playing)
    }

    /// Une pause tient jusqu'à « Lecture », même si le serveur coupe la connexion.
    func testPause() {
        var f = Film()
        f.play(600, duration: 6000)
        f.s.pause()
        f.signal(.paused)
        f.wait(1200)
        f.signal(.ended)
        f.wait(600)
        XCTAssertEqual(f.take(), [])
        XCTAssertTrue(f.s.isPaused)
        XCTAssertNil(f.s.failure)
        XCTAssertEqual(f.s.resume(now: f.now), .reopen(at: 600, otherFormat: false))
        // Pause courte : la lecture reprend sans rien rouvrir
        var g = Film()
        g.play(600, duration: 6000)
        g.s.pause()
        g.wait(60)
        XCTAssertNil(g.s.resume(now: g.now))
        g.wait(5)
        XCTAssertEqual(g.take(), [])
    }

    func testSautDansLeFilm() {
        var f = Film()
        f.play(100, duration: 6000)
        f.s.seek(to: 3000, now: f.now)
        f.s.time(100.5, duration: 6000, now: f.now + 0.3)
        XCTAssertEqual(f.s.position, 3000, "ancienne position annoncée juste après le saut")
        f.t = 3000
        f.play(5, duration: 6000)
        XCTAssertEqual(f.s.position, 3005)
        f.s.seek(to: 10, now: f.now)
        f.t = 10
        f.play(3, duration: 6000)
        XCTAssertEqual(f.s.position, 13)
        // Serveur qui ne sait pas reprendre au milieu : lu depuis le début, la position suit
        var g = Film(startAt: 2000)
        g.t = 0
        g.play(8, duration: 6000)
        XCTAssertEqual(g.s.position, 2000)
        g.play(20, duration: 6000)
        XCTAssertEqual(g.s.position, 28)
    }

    func testRetourDansLApp() {
        var f = Film(live: true)
        f.play(60)
        f.s.leave(now: f.now)
        f.wait(3600)
        XCTAssertEqual(f.take(), [], "rien pendant l'absence")
        XCTAssertEqual(f.s.comeBack(now: f.now), .reopen(at: nil, otherFormat: false))
        // Bref aller-retour
        var g = Film(live: true)
        g.play(60)
        g.s.leave(now: g.now)
        g.now += 5
        XCTAssertNil(g.s.comeBack(now: g.now))
        // Film : il reprend, surveillé à partir du retour
        var h = Film()
        h.play(60, duration: 6000)
        h.s.leave(now: h.now)
        h.now += 7200
        XCTAssertNil(h.s.comeBack(now: h.now))
        h.wait(19)
        XCTAssertEqual(h.take(), [])
        h.wait(1)
        XCTAssertEqual(h.take(), [.reopen(at: 60, otherFormat: false)])
        // Direct en pause : rouvert à la reprise seulement
        var p = Film(live: true)
        p.play(60)
        p.s.pause()
        p.s.leave(now: p.now)
        p.now += 100
        XCTAssertNil(p.s.comeBack(now: p.now))
        XCTAssertEqual(p.s.resume(now: p.now), .reopen(at: nil, otherFormat: false))
    }

    func testDirectDeDemonstration() {
        var f = Film(live: true, local: true)
        for _ in 0..<50 {
            f.play(10)
            f.signal(.ended)
            XCTAssertEqual(f.take(), [.reopen(at: nil, otherFormat: false)])
            f.t = 0
        }
        var g = Film(live: true, local: true)
        g.signal(.failed)
        XCTAssertEqual(g.s.phase, .stopped(.noAnswer))
        g.wait(100)
        XCTAssertEqual(g.take(), [])
    }
}
