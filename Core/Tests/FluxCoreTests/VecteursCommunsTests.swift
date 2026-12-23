import XCTest
@testable import FluxCore

/**
 Jeu d'essais commun à toutes les apps FluxTV (Xbox, Android, iPhone, Apple TV) : noms nettoyés et contenus
 pour adultes. Le fichier « vecteurs-communs.json » est le même partout : une correction se fait dans tous
 les dépôts à la fois.
 */
final class VecteursCommunsTests: XCTestCase {
    private struct Vecteurs: Decodable {
        struct Nom: Decodable { let brut: String; let nom: String; let annee: Int?; let badges: [String]? }
        let adulte_oui: [String]
        let adulte_non: [String]
        let chaines: [Nom]
        let titres: [Nom]
        let categories: [Nom]
    }

    private func vecteurs() throws -> Vecteurs {
        let url = try XCTUnwrap(Bundle.module.url(forResource: "vecteurs-communs", withExtension: "json", subdirectory: "Fixtures"))
        return try JSONDecoder().decode(Vecteurs.self, from: Data(contentsOf: url))
    }

    func testContenusAdultes() throws {
        let v = try vecteurs()
        XCTAssertGreaterThan(v.adulte_oui.count, 30)
        for nom in v.adulte_oui { XCTAssertTrue(TextTools.isAdult(nom), "« \(nom) » devrait être masqué") }
        for nom in v.adulte_non { XCTAssertFalse(TextTools.isAdult(nom), "« \(nom) » ne devrait pas être masqué") }
    }

    func testNomsDesChaines() throws {
        for c in try vecteurs().chaines {
            let r = TextTools.cleanChannel(c.brut)
            XCTAssertEqual(r.name, c.nom, "chaîne « \(c.brut) »")
            XCTAssertEqual(r.badges, c.badges ?? [], "étiquettes de « \(c.brut) »")
        }
    }

    func testTitres() throws {
        for t in try vecteurs().titres {
            let r = TextTools.cleanTitle(t.brut)
            XCTAssertEqual(r.name, t.nom, "titre « \(t.brut) »")
            XCTAssertEqual(r.year, t.annee, "année de « \(t.brut) »")
            XCTAssertEqual(r.badges, t.badges ?? [], "étiquettes de « \(t.brut) »")
        }
    }

    func testCategories() throws {
        for c in try vecteurs().categories { XCTAssertEqual(TextTools.cleanCategory(c.brut), c.nom, "catégorie « \(c.brut) »") }
    }

    func testPliDesLettresLiees() {
        XCTAssertEqual(TextTools.fold("Cœur, Æon, Straße"), "coeur, aeon, strasse")
        XCTAssertTrue(TextTools.matches("Le Cœur a ses raisons", query: TextTools.queryWords("coeur")))
        XCTAssertEqual(TextTools.foldKey("Cœur"), "cœur", "les identifiants déjà enregistrés ne changent pas")
    }
}
