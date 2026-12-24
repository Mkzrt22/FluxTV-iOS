import XCTest
@testable import FluxCore

/// « Mes pays et catégories », catégories masquées, code parental.
final class CatalogueTests: XCTestCase {
    private func channel(_ id: Int, _ name: String, _ category: String, adult: Bool = false) -> LiveChannel {
        LiveChannel(id: "live:\(id)", streamId: "\(id)", rawName: name, logo: nil, categoryId: category, tvgId: nil, num: id, isAdult: adult)
    }

    private var catalog: LiveCatalog {
        LiveCatalog(categories: [Category(id: "1", rawName: "FR| SPORTS"), Category(id: "2", rawName: "UK| MOVIES"), Category(id: "3", rawName: "DIVERS"),
                                 Category(id: "4", rawName: "FR| ADULTES")],
                    channels: [channel(1, "FR| TF1 HD", "1"), channel(2, "UK: BBC One", "1"), channel(3, "Film4", "2"), channel(4, "Musique", "3"),
                               channel(5, "FR| XXX", "4", adult: true), channel(6, "Eurosport", "1")])
    }

    private func names(_ c: LiveCatalog) -> [String] { c.channels.map(\.name) }

    override func tearDown() { Tr.language = .fr }

    // ─────────────── Pays ───────────────

    func testPaysAnnonceParLePrefixe() {
        for (raw, code) in [("FR| TF1", "FR"), ("|UK| BBC", "GB"), ("[USA] CNN", "US"), ("EN: News", "en"), ("AR - MBC", "ar"), ("AFR| Canal", "AFR"),
                            ("⭐ BR: GLOBO", "BR"), ("PT-BR | FILMES", "BR"), ("VIP| FR| Ciné", "FR"), ("SE| SVT", "SE"), ("(DE) ZDF", "DE")] {
            XCTAssertEqual(TextTools.country(raw), code, raw)
        }
        // Qualité, bouquet, rubrique, simple nom : aucun pays
        for raw in ["[SD] Chaîne", "VIP| Ciné", "TF1", "France 2", "SPORT: Ligue 1", "4K| Nature", ""] { XCTAssertNil(TextTools.country(raw), raw) }
    }

    func testNomsDesPays() {
        XCTAssertEqual(Country.name("FR"), "France")
        XCTAssertEqual(Country.name("GB"), "Royaume-Uni")
        XCTAssertEqual(Country.name("en"), "Anglais")
        XCTAssertEqual(Country.name("AFR"), "Afrique")
        XCTAssertEqual(Country.name(""), "Sans pays précisé")
        Tr.language = .pt
        XCTAssertEqual(Country.name("DE"), "Alemanha")
        XCTAssertEqual(Country.name("ar"), "Árabe")
    }

    func testPaysTrouvesDuPlusFourniAuMoinsFourni() {
        let found = Country.detect(live: catalog, movies: [Category(id: "9", rawName: "FR| ACTION"), Category(id: "8", rawName: "IT| CINEMA")], series: [])
        XCTAssertEqual(found.map(\.code), ["FR", "GB", "IT", ""], "ce qui n'a pas de pays vient à la fin")
        XCTAssertEqual(found.map(\.channels), [3, 2, 0, 1], "« Film4 » suit sa catégorie anglaise, « Eurosport » la catégorie française")
        XCTAssertEqual(found[0].categories, 1)
    }

    func testChoixDesPays() {
        var c = CatalogChoices()
        let known: Set<String> = ["FR", "GB", ""]
        c.toggle(country: "FR", known: known)
        XCTAssertEqual(c.countries, ["FR", ""], "le premier pays choisi garde aussi ce qui n'en précise pas")
        c.toggle(country: "", known: known)
        XCTAssertEqual(c.countries, ["FR"])
        c.toggle(country: "GB", known: known)
        c.toggle(country: "", known: known)
        XCTAssertTrue(c.countries.isEmpty, "tout coché : tous les pays")
        c.toggle(country: "GB", known: ["GB", "FR"])
        c.toggle(country: "GB", known: ["GB", "FR"])
        XCTAssertTrue(c.countries.isEmpty, "plus rien de coché : tous les pays")
    }

    func testChainesDesPaysGardes() {
        var f = ContentFilter()
        f.choices.countries = ["GB"]
        let uk = catalog.filtered(f)
        XCTAssertEqual(names(uk), ["BBC One", "Film4"])
        XCTAssertEqual(uk.categories.map(\.id), ["1", "2"], "une catégorie reste s'il lui reste une chaîne")
        // Un favori d'un autre pays ne disparaît pas
        XCTAssertTrue(f.shows(catalog.channels[0].ref(group: nil)))
        // Films : le pays est celui de la catégorie ; inconnu, rien ne s'affiche avant de le savoir
        let film = Movie(id: "vod:1", streamId: "1", rawName: "Un film", poster: nil, rating: nil, added: nil, ext: "mkv", categoryId: "9")
        XCTAssertFalse(f.shows(film))
        let known = f.knowing(movies: [Category(id: "9", rawName: "UK| ACTION")], series: [])
        XCTAssertTrue(known.shows(film))
        XCTAssertFalse(f.knowing(movies: [Category(id: "9", rawName: "FR| ACTION")], series: []).shows(film))
        XCTAssertTrue(ContentFilter().shows(film), "aucun pays choisi : rien à savoir")
    }

    // ─────────────── Catégories ───────────────

    func testCategorieMasqueePartout() {
        var f = ContentFilter()
        f.choices.setHidden(true, catalog.categories[0], .live)
        let left = catalog.filtered(f)
        XCTAssertEqual(left.categories.map(\.id), ["2", "3", "4"])
        XCTAssertEqual(left.channels.map(\.id), ["live:3", "live:4", "live:5"])
        XCTAssertFalse(f.shows(catalog.channels[0].ref(group: nil)), "favoris, reprises, historique")
        // Films et chaînes d'une playlist : même nom de catégorie, deux choses différentes
        XCTAssertTrue(f.shows(Category(id: "1", rawName: "FR| SPORTS"), .movie))
        f.hideAdult = true
        XCTAssertEqual(catalog.filtered(f).channels.map(\.id), ["live:3", "live:4"])
    }

    func testCategorieMasqueeSuitSonNom() {
        var c = CatalogChoices()
        c.setHidden(true, Category(id: "12", rawName: "FR| ENFANTS"), .live)
        c.setHidden(true, Category(id: "12", rawName: "HORREUR"), .movie)
        // Le fournisseur a renuméroté : « 12 » est devenu autre chose
        c.follow([Category(id: "12", rawName: "FR| NEWS"), Category(id: "40", rawName: "FR| ENFANTS")], .live)
        XCTAssertEqual(c.hidden, ["live:40": "FR| ENFANTS", "vod:12": "HORREUR"])
        // Liste incomplète ou panne : elle reste masquée
        c.follow([Category(id: "1", rawName: "ACTION")], .movie)
        XCTAssertTrue(c.hides(.movie, "12"))
        // Renommée à la même place : c'est toujours elle
        c.follow([Category(id: "40", rawName: "UK| ENFANTS")], .live)
        XCTAssertTrue(c.hides(.live, "40"))
        c.setHidden(false, Category(id: "40", rawName: ""), .live)
        XCTAssertFalse(c.hides(.live, "40"))
    }

    func testOrdreDesCategories() {
        var c = CatalogChoices()
        c.setOrder(["3", "1"], .live)
        XCTAssertEqual(c.sorted(catalog.categories, .live).map(\.id), ["3", "1", "2", "4"], "les autres suivent, dans l'ordre du fournisseur")
        let f = ContentFilter(choices: c)
        XCTAssertEqual(names(catalog.filtered(f)), ["Musique", "TF1", "BBC One", "Eurosport", "Film4", "XXX"], "le zapping suit")
        // Ordre refait alors que seules 2 catégories sont affichées : la place des autres est gardée
        c.setOrder(["2", "3"], .live)
        XCTAssertEqual(c.order["live"], ["2", "3", "1"])
        XCTAssertTrue(c.hasOrder(.live))
        c.resetOrder(.live)
        XCTAssertFalse(c.hasOrder(.live))
        XCTAssertEqual(names(catalog.filtered(ContentFilter())), names(catalog))
    }

    func testChoixEnregistresEtGardes() throws {
        var lib = LibraryData()
        lib.choices.setHidden(true, Category(id: "1", rawName: "SPORT"), .live)
        lib.choices.countries = ["FR"]
        lib.toggleFavorite(catalog.channels[0].ref(group: nil))
        lib.clearHistory()
        XCTAssertFalse(lib.choices.isEmpty)
        XCTAssertEqual(lib.cleared.choices, lib.choices, "tout effacer ne fait pas réapparaître ce qui est masqué")
        XCTAssertTrue(lib.cleared.favorites.isEmpty)
        let again = try JSONDecoder().decode(LibraryData.self, from: JSONEncoder().encode(lib))
        XCTAssertEqual(again, lib)
        // Même abonnement à une nouvelle adresse
        var a = LibraryArchive()
        a.sources = ["x": lib]
        a.move(from: "x", to: "y")
        XCTAssertEqual(a.sources["y"]?.choices, lib.choices)
        // Place limitée : la source oubliée garde ses catégories masquées
        XCTAssertTrue(a.dropOldest(except: nil))
        XCTAssertEqual(a.sources["y"], lib.cleared)
        XCTAssertFalse(a.dropOldest(except: nil), "plus rien à oublier")
    }

    // ─────────────── Code parental ───────────────

    func testCalculDeLEmpreinte() {
        func hex(_ b: [UInt8]) -> String { b.map { String(format: "%02x", $0) }.joined() }
        for (password, salt, rounds, expected) in [("passwd", "salt", 1, "55ac046e56e3089fec1691c22544b605f94185216dde0465e68b9d57c20dacbc"),
                                                   ("1234", "sel", 1000, "6cb1449f83dc3805b2cf57d2ba2209458292005c3a1355254d6579b9511e162d"), (String(repeating: "x", count: 70), "NaCl", 3, "80a36c6f818705f1cb67206c2350a627d0519e3bc9688a5d90e8aef9bd4bde09")] {
            XCTAssertEqual(hex(Hash.pbkdf2Plain(password: Array(password.utf8), salt: Array(salt.utf8), rounds: rounds)), expected)
            XCTAssertEqual(hex(Hash.pbkdf2(password: Array(password.utf8), salt: Array(salt.utf8), rounds: rounds)), expected)
        }
    }

    func testCodeParental() throws {
        for bad in ["", "123", "12345", "12a4", "１２３４", "12 4"] { XCTAssertNil(ParentalCode(bad, rounds: 1), bad) }
        var code = try XCTUnwrap(ParentalCode("0427", rounds: 2))
        let now = Date(timeIntervalSince1970: 1_800_000_000)
        XCTAssertFalse(String(decoding: try JSONEncoder().encode(code), as: UTF8.self).contains("0427"), "jamais en clair")
        for left in [4, 3, 2, 1] { XCTAssertEqual(code.check("1111", now: now), .wrong(left: left)) }
        XCTAssertEqual(code.check("1111", now: now), .locked(30))
        // Même le bon code attend, et l'attente survit à une relance
        code = try JSONDecoder().decode(ParentalCode.self, from: JSONEncoder().encode(code))
        XCTAssertEqual(code.check("0427", now: now.addingTimeInterval(10)), .locked(20))
        XCTAssertEqual(code.check("2222", now: now.addingTimeInterval(31)), .locked(60))
        // Horloge reculée d'un an : jamais plus que l'attente prévue
        XCTAssertEqual(code.remaining(now: now.addingTimeInterval(-31_536_000)), 60)
        XCTAssertEqual(code.check("0427", now: now.addingTimeInterval(200)), .right)
        XCTAssertEqual(code.failures, 0)
        XCTAssertEqual((5...12).map { ParentalCode.wait(after: $0) }, [30, 60, 120, 300, 900, 1800, 1800, 1800])
    }
}
