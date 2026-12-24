import XCTest
@testable import FluxCore

/// Recherche classée (mêmes cas que les tests de la version Xbox).
final class RechercheTests: XCTestCase {
    func testRang() {
        XCTAssertEqual(SearchRank.of("Dune", "dune"), 0, "égal")
        XCTAssertEqual(SearchRank.of("  Été  ", "ete"), 0, "égal, accents et espaces ignorés")
        XCTAssertEqual(SearchRank.of("Dune : deuxième partie", "dune"), 1, "commence par")
        XCTAssertEqual(SearchRank.of("The Dark Knight", "knight"), 2, "un mot commence par")
        XCTAssertEqual(SearchRank.of("Spider-Man", "man"), 2, "après un tiret")
        XCTAssertEqual(SearchRank.of("L’Odyssée de Pi", "odyssee"), 2, "après une apostrophe")
        XCTAssertEqual(SearchRank.of("«\u{A0}Dune\u{A0}»", "dune"), 2, "entre guillemets")
        XCTAssertEqual(SearchRank.of("The Dark Knight", "DARK  knight"), 2, "phrase au début d'un mot")
        XCTAssertEqual(SearchRank.of("Batman", "man"), 3, "contient")
        XCTAssertEqual(SearchRank.of("Batman et Superman, man", "man"), 2, "le meilleur endroit compte")
        XCTAssertEqual(SearchRank.of("The Dark Knight", "knight dark"), 3, "tous les mots, dans le désordre")
        XCTAssertEqual(SearchRank.of("Le Cœur des hommes", "le coeur"), 1, "ligature")
        XCTAssertEqual(SearchRank.of("Канал Дождь", "дождь"), 2, "cyrillique")
        XCTAssertNil(SearchRank.of("Dune", "dunes"), "absent")
        XCTAssertNil(SearchRank.of("The Dark Knight", "dark day"), "un mot absent")
        XCTAssertNil(SearchRank.of("", "x"), "nom vide")
        XCTAssertNil(SearchRank.of("Dune", "  "), "recherche vide")
        // Tout ce que trouvait la recherche d'avant reste trouvé
        for (name, query) in [("Les Misérables", "misera les"), ("Die Straße", "strasse"), ("TF1 Séries Films", "films tf1")] {
            XCTAssertTrue(TextTools.matches(name, query: TextTools.queryWords(query)) && SearchRank.of(name, query) != nil, name)
        }
    }

    func testMeilleursResultats() {
        let index = SearchIndex(["Batman Begins", "Le Batman", "Batman", "Batman Returns", "Lego Batman", "Superman", "Batman & Robin", "batman"]) { $0 }
        let all = ["Batman", "batman", "Batman Begins", "Batman Returns", "Batman & Robin", "Le Batman", "Lego Batman"]
        XCTAssertEqual(index.top(100, SearchQuery("batman")), all, "rang, longueur, puis ordre d'origine")
        XCTAssertEqual(index.top(5, SearchQuery("BATMAN")), Array(all.prefix(5)))
        XCTAssertEqual(index.top(5, SearchQuery(" ")), [])
        XCTAssertEqual(index.top(0, SearchQuery("batman")), [])
        XCTAssertEqual(SearchIndex<String>().top(5, SearchQuery("batman")), [])
    }

    func testGrandCatalogue() {
        let names = (0..<60_000).map { "Film numéro \($0) : l’été à Orléans" }
        let index = SearchIndex(names) { $0 }
        let start = Date()
        XCTAssertEqual(index.top(3, SearchQuery("numero 59999")), [names[59_999]])
        XCTAssertEqual(index.top(60, SearchQuery("orleans")).count, 60)
        #if !DEBUG
        // Mesuré dans la version optimisée seulement : c'est celle de l'app
        XCTAssertLessThan(Date().timeIntervalSince(start), 1, "recherche trop lente")
        #endif
    }

    func testDernieresRecherches() {
        var list = RecentSearches.adding("  Dune   2 ", to: [])
        XCTAssertEqual(list, ["Dune 2"])
        list = RecentSearches.adding("Été", to: RecentSearches.adding("ete", to: list))
        XCTAssertEqual(list, ["Été", "Dune 2"])
        XCTAssertEqual(RecentSearches.adding("x", to: list), list, "trop court")
        for i in 0..<20 { list = RecentSearches.adding("film \(i)", to: list) }
        XCTAssertEqual(list.count, 8)
        XCTAssertEqual(list.first, "film 19")
        XCTAssertEqual(RecentSearches.removing("FILM 19", from: list).first, "film 18")
    }
}
