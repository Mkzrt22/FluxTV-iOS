import Network
import StoreKitTest
import XCTest

/**
 Parcours de l'app sur simulateur, avec le faux fournisseur (`fournisseur.py`) : à la télécommande sur Apple TV, au doigt sur
 iPhone et iPad. Le journal dit après chaque geste quel élément est choisi (lignes « ▸ ») ; les écrans sont photographiés.
 Ces essais ne font partie ni du projet Xcode ni de l'app : `parcours.sh` les ajoute le temps d'une vérification.
 */
class Parcours: XCTestCase {
    static let server = "http://127.0.0.1:8099"
    let app = XCUIApplication()
    /// L'app n'est plus à l'écran : les gestes suivants iraient dans les réglages du simulateur.
    private var left = false

    var isOpen: Bool {
        if left { return false }
        switch app.state {
        case .runningForeground: return true
        case .notRunning: XCTFail("l'app s'est arrêtée toute seule")
        default: print("▸ sortie de l'app")
        }
        left = true
        return false
    }

    override func setUp() { continueAfterFailure = true }

    func open(_ args: String..., wait: Double = 5) { launch(args, wait: wait) }

    func launch(_ args: [String], wait: Double) {
        app.terminate()
        app.launchArguments = args
        app.launch()
        left = false
        Thread.sleep(forTimeInterval: wait)
        print("▸ ouverture \(args.joined(separator: " "))")
    }

    func photo(_ name: String) {
        let picture = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        picture.name = name
        picture.lifetime = .keepAlways
        add(picture)
        print("▸ photo \(name)")
    }

    /// Contrôle d'accessibilité d'Apple sur l'écran affiché : noms des boutons, contraste, texte coupé, zones trop petites… Les
    /// remarques vont au journal, elles ne font pas échouer l'essai.
    func audit(_ screen: String) {
        guard isOpen else { return }
        var notes: [String: Int] = [:]
        do {
            try app.performAccessibilityAudit { issue in
                let e = issue.element
                notes["\(issue.compactDescription) — \(e?.label.prefix(50) ?? "?") [\(e?.elementType.rawValue ?? 0)]", default: 0] += 1
                return true
            }
        } catch { print("▸ accessibilité \(screen) : contrôle impossible, \(error.localizedDescription)") }
        for (note, n) in notes.sorted(by: { $0.key < $1.key }).prefix(40) { print("▸ accessibilité \(screen) : \(note) ×\(n)") }
        print("▸ accessibilité \(screen) : \(notes.count) remarque(s)")
    }

    /// Fausse boutique d'Apple, avec le Pack Soutien (`Soutien.storekit`) : achats sans fenêtre et sans argent. Elle ne marche pas dans
    /// les simulateurs 26.3 à 26.5 (défaut d'Apple, forums/thread/826971) : lancer cet essai sur `macos-15`, qui a le 26.2.
    func openShop() throws -> SKTestSession {
        let shop = try SKTestSession(contentsOf: XCTUnwrap(Bundle(for: Parcours.self).url(forResource: "Soutien", withExtension: "storekit")))
        shop.resetToDefaultState()
        shop.clearTransactions()
        shop.disableDialogs = true
        return shop
    }

    /// L'achat est remboursé par Apple.
    func refund(_ shop: SKTestSession) throws {
        let bought = try XCTUnwrap(shop.allTransactions().first, "aucun achat dans la fausse boutique")
        try shop.refundTransaction(identifier: bought.identifier)
        Thread.sleep(forTimeInterval: 4)
        print("▸ achat remboursé")
    }

    func element(_ text: String, _ type: XCUIElement.ElementType = .any) -> XCUIElement {
        app.descendants(matching: type).matching(NSPredicate(format: "label CONTAINS[c] %@", text)).firstMatch
    }
}

#if os(tvOS)
final class ParcoursTV: Parcours {
    private static let keys: [String: XCUIRemote.Button] = ["up": .up, "down": .down, "left": .left, "right": .right, "select": .select, "menu": .menu,
                                                            "pause": .playPause, "long": .select]

    /// Élément choisi à la télécommande.
    private var focus: String {
        let e = app.descendants(matching: .any).matching(NSPredicate(format: "hasFocus == true")).firstMatch
        guard e.exists else { return "RIEN" }
        let text = e.label.isEmpty ? e.staticTexts.allElementsBoundByIndex.prefix(3).map(\.label).joined(separator: ", ") : e.label
        return "\(text) [\(e.elementType.rawValue)]"
    }

    private func press(_ word: String) {
        guard isOpen else { return }
        guard let key = Self.keys[word] else { return XCTFail("touche inconnue : \(word)") }
        if word == "long" { XCUIRemote.shared.press(key, forDuration: 1.3) } else { XCUIRemote.shared.press(key) }
        Thread.sleep(forTimeInterval: 0.6)
        print("▸ \(word) → \(focus)")
    }

    /// « down 3 select wait:2 photo:reglages » : touches (répétées autant de fois que le nombre qui suit), attentes, photos.
    private func remote(_ script: String) {
        var last = ""
        for word in script.split(separator: " ").map(String.init) {
            if word.hasPrefix("photo:") { photo(String(word.dropFirst(6))) }
            else if word.hasPrefix("wait:") { Thread.sleep(forTimeInterval: Double(word.dropFirst(5)) ?? 1) }
            else if let n = Int(word) { for _ in 1..<max(n, 2) { press(last) } }
            else { last = word; press(word) }
        }
    }

    /// Ouvre l'app et attend que la télécommande soit placée ; le journal dit si elle l'était d'elle-même.
    private func start(_ args: String..., photo name: String? = nil, wait: Double = 8) {
        launch(args, wait: wait)
        if let name { photo(name) }
        let placed = focus
        print("▸ à l'ouverture → \(placed)")
        if placed == "RIEN" { press("down") }
    }

    /// Avance jusqu'à l'élément voulu.
    @discardableResult private func reach(_ text: String, _ key: String, max: Int = 18) -> Bool {
        for _ in 0...max {
            guard isOpen else { return false }
            if focus.localizedCaseInsensitiveContains(text) { return true }
            press(key)
        }
        photo("introuvable-\(text.prefix(12))")
        XCTFail("« \(text) » introuvable avec « \(key) »")
        return false
    }

    /// Ce que la télé répond au téléphone.
    private func phone(_ url: URL, _ request: String) -> String {
        let done = expectation(description: "réponse")
        let line = NWConnection(host: NWEndpoint.Host(url.host ?? ""), port: NWEndpoint.Port(rawValue: UInt16(url.port ?? 80))!, using: .tcp)
        var out = Data(), ended = false
        func end() { if !ended { ended = true; done.fulfill() } }
        func read() {
            line.receive(minimumIncompleteLength: 1, maximumLength: 65536) { data, _, last, error in
                if let data { out += data }
                if last || error != nil { end() } else { read() }
            }
        }
        line.start(queue: .main)
        line.send(content: Data(request.utf8), completion: .contentProcessed { _ in })
        read()
        wait(for: [done], timeout: 12)
        line.cancel()
        return String(decoding: out, as: UTF8.self)
    }

    private func send(_ url: URL, _ form: String) {
        let answer = phone(url, "POST \(url.path) HTTP/1.1\r\nHost: \(url.host ?? ""):\(url.port ?? 80)\r\nContent-Type: application/x-www-form-urlencoded\r\nContent-Length: \(form.utf8.count)\r\n\r\n\(form)")
        print("▸ téléphone : \(answer.prefix(40).replacingOccurrences(of: "\r\n", with: " | "))")
    }

    /// Premier lancement, page du téléphone (mauvais mot de passe puis le bon) : la source sert aux essais suivants.
    func test1Depart() {
        open()
        photo("01-langue")
        remote("down up 2")
        start("-FluxTVLang", "fr", photo: "02-bienvenue", wait: 5)
        remote("down 5 up 8 photo:03-bienvenue-haut")
        guard reach("Depuis mon téléphone", "down") else { return }
        remote("select wait:3 photo:04-telephone")
        let address = app.staticTexts.matching(NSPredicate(format: "label BEGINSWITH 'http://'")).firstMatch.label
        print("▸ adresse \(address)")
        guard let url = URL(string: address), url.host != nil else { return XCTFail("aucune adresse affichée") }
        let page = phone(url, "GET \(url.path) HTTP/1.1\r\nHost: \(url.host ?? ""):\(url.port ?? 80)\r\n\r\n")
        XCTAssertTrue(page.contains("Ajoute ta source"), String(page.prefix(200)))
        let form = "type=xtream&server=http%3A%2F%2F127.0.0.1%3A8099&user=essai&pass="
        send(url, form + "faux")
        remote("wait:5 photo:05-telephone-refus")
        send(url, form + "essai")
        remote("wait:12 photo:06-accueil")
    }

    func test2Accueil() {
        start("-FluxTVLang", "fr", "-lastTab", "home", photo: "07-accueil")
        remote("down right 2 photo:08-accueil-rangee down 3 photo:09-accueil-bas menu wait:1 photo:10-accueil-retour")
    }

    func test3Direct() {
        start("-FluxTVLang", "fr", "-lastTab", "live", photo: "11-direct")
        remote("down 2 right photo:12-direct-chaines down 4 long photo:13-direct-menu-chaine menu left long photo:14-direct-menu-categorie menu")
        reach("Guide TV", "up")
        remote("select wait:3 photo:15-guide down 2 photo:16-guide-case right 3 photo:16-guide-suite long photo:16-guide-menu menu select wait:1 photo:17-guide-programme right wait:1 photo:17-guide-programme-focus menu wait:1")
        remote("left 9 wait:1 photo:18-guide-passe select wait:1 photo:18-guide-revoir menu wait:1 menu wait:1 photo:19-direct-retour")
    }

    func test4Reglages() {
        start("-FluxTVLang", "fr", "-lastTab", "settings", photo: "20-reglages")
        remote("down 8 photo:21-reglages-milieu down 9 photo:22-reglages-bas")
        if reach("Mes pays", "up") {
            remote("select wait:3 photo:23-pays")
            if reach("France", "down") { remote("select photo:24-pays-choisi") }
            if reach("Ordre des catégories", "up") { remote("select wait:2 photo:25-ordre down 3 photo:26-ordre-focus select wait:1 photo:27-ordre-menu menu menu wait:1") }
            remote("menu wait:1")
        }
        if reach("Contrôle parental", "down") {
            remote("select wait:2 photo:28-parental")
            if reach("Créer un code", "down") {
                remote("select wait:2 photo:29-code select 4 wait:1 photo:30-code-confirmer right select 4 wait:1 photo:31-code-different")
                remote("select 4 wait:1 select 4 wait:2 photo:32-code-cree")
            }
            remote("menu wait:1")
            if reach("Contrôle parental", "down") { remote("select wait:2 photo:33-code-demande right select 4 wait:1 photo:34-code-faux left select 4 wait:2 photo:35-parental-ouvert") }
            if reach("Catégories masquées", "down") { remote("select wait:2 photo:36-masquees down 3 select photo:37-masquee menu wait:1") }
            remote("menu wait:1")
        }
        if reach("Sauvegarde", "down") { remote("select wait:2 photo:38-sauvegarde-code select 4 wait:3 photo:39-sauvegarde menu wait:1") }
        if reach("Assistance", "down") { remote("select wait:2 photo:40-assistance down 4 photo:41-assistance-bas menu wait:1") }
        if reach("Licences", "down") { remote("select wait:2 photo:42-licences down 6 photo:43-licences-bas menu wait:1") }
        remote("photo:44-reglages-retour")
        // Tout est remis comme avant pour les essais suivants
        if reach("Contrôle parental", "up") {
            remote("select wait:2 select 4 wait:2")
            if reach("Catégories masquées", "down") { remote("select wait:2 down 3 select wait:1 menu wait:1") }
            if reach("Supprimer le code", "up") { remote("select wait:1 photo:45-code-supprime") }
            remote("menu wait:1")
        }
        if reach("Mes pays", "up") {
            remote("select wait:3")
            if reach("Tous les pays", "down") { remote("select wait:1 photo:46-tous-les-pays") }
        }
    }

    func test5Film() {
        start("-FluxTVLang", "fr", "-lastTab", "movies", photo: "50-films")
        guard reach("Film d", "down") else { return }
        remote("right 2 photo:51-films-focus select wait:3 photo:52-fiche down photo:53-fiche-bas")
        remote("up")
        guard reach("Lecture", "left", max: 2) else { return }
        remote("select wait:12 photo:54-film select wait:1 photo:55-film-pause select right 3 wait:1 photo:56-film-avance wait:3 down wait:1 photo:57-film-options")
        if reach("Portugais", "down") { remote("photo:58-film-son select wait:3 photo:58-film-son-choisi") }
        remote("down 6 photo:58-film-options-bas menu wait:1 photo:59-film-ferme-options wait:6 photo:60-film-seul menu wait:3 photo:61-fiche-retour")
        // La reprise : proposée sur la fiche, puis à l'accueil
        remote("select wait:8 photo:61-film-reprise wait:6 menu wait:3")
    }

    func test6Lecteur() {
        start("-FluxTVLang", "fr", "-lastTab", "live")
        remote("down 2 right select wait:10 photo:62-chaine down wait:6 photo:63-zapping select wait:1 photo:64-liste-chaines down 3 photo:65-liste-focus select wait:8 photo:66-chaine-choisie")
        remote("right wait:1 photo:67-programme down 2 photo:68-programme-focus menu wait:1 pause wait:1 photo:69-options-direct down 2 photo:69-options-focus menu wait:6 menu wait:2 photo:70-sortie")
        // Une chaîne que le fournisseur refuse : le message prend la télécommande, haut ou bas passe à une autre chaîne
        if reach("Refusée", "down", max: 30) { remote("select wait:20 photo:70-panne right left down wait:8 photo:70-panne-zapping menu wait:6 menu wait:2") }
    }

    func test7Recherche() {
        start("-FluxTVLang", "fr", "-lastTab", "search", photo: "71-recherche")
        remote("down photo:72-recherche-bas")
    }

    func test9Serie() {
        start("-FluxTVLang", "fr", "-lastTab", "series", photo: "73-series")
        guard reach("Série d", "down") else { return }
        remote("select wait:3 photo:74-serie down 2 photo:75-serie-episodes")
        if reach("Épisode 2", "down", max: 6) { remote("select wait:10 photo:76-episode menu wait:6 menu wait:3 photo:77-serie-retour") }
    }

    /// Pack Soutien. Sans boutique d'abord : l'offre, le thème Or sur les écrans, et la télécommande qui reste sur son réglage.
    /// Puis avec la fausse boutique : achat, thème Or gardé au lancement suivant, remboursement.
    func testSoutien() throws {
        start("-FluxTVLang", "fr", "-lastTab", "settings", "-FluxTVSupport", "offre")
        if reach("Pack Soutien", "down", max: 30) { photo("85-soutien") }
        for tab in ["home", "live", "movies"] {
            start("-FluxTVLang", "fr", "-lastTab", tab, "-FluxTVSupport", "or", photo: "86-or-\(tab)")
        }
        start("-FluxTVLang", "fr", "-lastTab", "settings", "-FluxTVSupport", "or")
        if reach("Thème Or", "down", max: 30) {
            remote("photo:87-soutien-or select wait:3 photo:87-soutien-indigo")
            XCTAssertTrue(focus.contains("Thème Or"), "la télécommande doit rester sur le thème Or : \(focus)")
            remote("select wait:3 photo:87-soutien-or-remis")
            XCTAssertTrue(focus.contains("Thème Or"), "la télécommande doit rester sur le thème Or : \(focus)")
        }
        for l in ["en", "pt"] {
            start("-FluxTVLang", l, "-lastTab", "settings", "-FluxTVSupport", "offre")
            if reach(l == "en" ? "Supporter Pack" : "Pacote de Apoio", "down", max: 30) { photo("85-\(l)-soutien") }
        }
        let shop = try openShop()
        start("-FluxTVLang", "fr", "-lastTab", "settings")
        guard reach("Pack Soutien", "down", max: 30) else { return }
        remote("select wait:5 photo:88-soutien-achete")
        XCTAssertTrue(focus.contains("Thème Or"), "la télécommande doit être sur le thème Or : \(focus)")
        start("-FluxTVLang", "fr", "-lastTab", "home", photo: "88-accueil-achete")
        try refund(shop)
        start("-FluxTVLang", "fr", "-lastTab", "home", photo: "89-accueil-rembourse")
    }

    func test8Langues() {
        for l in ["en", "pt"] {
            for tab in ["home", "live", "settings"] {
                start("-FluxTVLang", l, "-lastTab", tab, wait: 7)
                remote("down 2 photo:80-\(l)-\(tab)")
            }
        }
    }
}
#else
final class ParcoursMobile: Parcours {
    /// Touche un élément, en faisant défiler l'écran s'il le faut.
    @discardableResult private func tap(_ text: String, wait: Double = 1.2) -> Bool {
        for step in 0..<9 {
            for type in [XCUIElement.ElementType.button, .switch, .cell, .staticText, .any] {
                let e = element(text, type)
                if e.exists, e.isHittable {
                    e.tap()
                    Thread.sleep(forTimeInterval: wait)
                    print("▸ touché : \(text)")
                    return true
                }
            }
            if step < 6 { app.swipeUp(velocity: .slow) } else { app.swipeDown() }
        }
        photo("introuvable-\(text.prefix(12))")
        XCTFail("« \(text) » introuvable")
        return false
    }

    /// Touche une commande du lecteur, en faisant revenir les commandes si elles se sont cachées.
    private func command(_ text: String, wait: Double = 1.5) {
        for _ in 0..<4 {
            let e = element(text, .button)
            if e.exists, e.isHittable {
                e.tap()
                Thread.sleep(forTimeInterval: wait)
                return print("▸ commande : \(text)")
            }
            controls()
        }
        photo("introuvable-\(text.prefix(12))")
        XCTFail("commande « \(text) » introuvable")
    }

    /// Fait venir les commandes du lecteur : un appui en haut de l'image, loin de Pause.
    private func controls() {
        app.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.25)).tap()
        Thread.sleep(forTimeInterval: 0.8)
    }

    /// Le système propose d'enregistrer le mot de passe : non.
    private func declinePassword() {
        for owner in [app, XCUIApplication(bundleIdentifier: "com.apple.springboard")] {
            let no = owner.buttons["Not Now"].firstMatch
            if no.waitForExistence(timeout: 2) { no.tap(); Thread.sleep(forTimeInterval: 1); return print("▸ mot de passe : pas maintenant") }
        }
    }

    private func back() {
        app.navigationBars.buttons.firstMatch.tap()
        Thread.sleep(forTimeInterval: 1)
    }

    private func type(_ field: XCUIElement, _ text: String) {
        field.tap()
        field.typeText(text)
    }

    private func code(_ digits: String) {
        for d in digits { app.buttons[String(d)].firstMatch.tap() }
        Thread.sleep(forTimeInterval: 1.2)
    }

    func test1Depart() {
        open()
        photo("01-langue")
        open("-FluxTVLang", "fr", wait: 1.0)
        photo("02-ouverture")
        Thread.sleep(forTimeInterval: 3)
        photo("03-bienvenue")
        type(app.textFields.firstMatch, Self.server)
        type(app.textFields.element(boundBy: 1), "essai")
        type(app.secureTextFields.firstMatch, "faux")
        photo("04-formulaire")
        app.typeText("\n")
        tap("Se connecter", wait: 5)
        photo("05-refus")
        let secret = app.secureTextFields.firstMatch
        type(secret, String(repeating: XCUIKeyboardKey.delete.rawValue, count: 8) + "essai\n")
        tap("Se connecter", wait: 12)
        declinePassword()
        photo("06-accueil")
        app.swipeUp()
        photo("07-accueil-bas")
    }

    func test2Direct() {
        // Commandes du lecteur laissées à l'écran : sur un simulateur lent, elles se cachaient entre deux gestes de l'essai
        open("-FluxTVLang", "fr", "-lastTab", "live", "-FluxTVKeepControls", "YES", wait: 8)
        photo("10-direct")
        element("Essai Deux", .button).press(forDuration: 1.3)
        Thread.sleep(forTimeInterval: 1)
        photo("11-menu-chaine")
        if tap("Programme du jour", wait: 3) { photo("11-programme-chaine"); back() }
        if tap("Guide TV", wait: 4) {
            photo("12-guide")
            app.swipeLeft()
            Thread.sleep(forTimeInterval: 1)
            photo("13-guide-suite")
            // La fiche d'un programme se referme en la tirant vers le bas
            if tap("Journal", wait: 2) { photo("13-guide-programme"); app.swipeDown(velocity: .fast); Thread.sleep(forTimeInterval: 1) }
            back()
        }
        tap("Essai Un", wait: 10)
        photo("15-chaine-commandes")
        command("Chaînes")
        photo("15-chaine-liste")
        command("Fermer")
        command("Programme", wait: 2)
        photo("16-programme")
        XCUIDevice.shared.orientation = .landscapeLeft
        Thread.sleep(forTimeInterval: 2)
        photo("17-programme-couche")
        XCUIDevice.shared.orientation = .portrait
    }

    func test3Reglages() {
        open("-FluxTVLang", "fr", "-lastTab", "home", "-FluxTVSettings", "YES", wait: 7)
        photo("20-reglages")
        app.swipeUp()
        photo("21-reglages-milieu")
        if tap("Mes pays", wait: 3) {
            photo("23-pays")
            tap("Brésil")
            photo("24-pays-choisi")
            if tap("Ordre des catégories", wait: 2) { photo("25-ordre"); back() }
            back()
        }
        if tap("Contrôle parental", wait: 2) {
            photo("28-parental")
            if tap("Créer un code", wait: 2) {
                photo("29-code")
                code("1234")
                code("4321")
                photo("31-code-different")
                code("1234")
                code("1234")
                photo("32-code-cree")
            }
            back()
            if tap("Contrôle parental", wait: 2) {
                code("0000")
                photo("34-code-faux")
                code("1234")
                photo("35-parental-ouvert")
                if tap("Catégories masquées", wait: 2) { tap("SPORT"); photo("37-masquee"); back() }
            }
            back()
        }
        if tap("Sauvegarde", wait: 2) {
            code("1234")
            photo("39-sauvegarde")
            if tap("Enregistrer une sauvegarde", wait: 8) { photo("40-enregistrer") }
            app.terminate()
        }
        open("-FluxTVLang", "fr", "-lastTab", "home", "-FluxTVSettings", "YES", wait: 7)
        if tap("Assistance", wait: 2) { photo("41-assistance"); back() }
        app.swipeUp()
        photo("44-reglages-bas")
        // Tout est remis comme avant pour les essais suivants
        open("-FluxTVLang", "fr", "-lastTab", "home", "-FluxTVSettings", "YES", wait: 7)
        if tap("Mes pays", wait: 3) { tap("Tous les pays"); photo("45-tous-les-pays"); back() }
        if tap("Contrôle parental", wait: 2) {
            code("1234")
            if tap("Catégories masquées", wait: 2) { tap("SPORT"); back() }
            tap("Supprimer le code")
            photo("46-code-supprime")
        }
    }

    func test4Film() {
        open("-FluxTVLang", "fr", "-lastTab", "movies", wait: 8)
        photo("50-films")
        tap("Film d’essai 1", wait: 3)
        photo("52-fiche")
        tap("Lecture", wait: 12)
        photo("54-film")
        controls()
        photo("55-film-commandes")
        command("Options")
        photo("55-film-options")
        XCUIDevice.shared.orientation = .landscapeLeft
        Thread.sleep(forTimeInterval: 2)
        photo("56-film-options-couche")
        command("Fermer")
        photo("56-film-couche")
        XCUIDevice.shared.orientation = .portrait
    }

    func test8SerieRecherche() {
        open("-FluxTVLang", "fr", "-lastTab", "series", wait: 8)
        photo("73-series")
        if tap("Série d’essai 1", wait: 3) {
            photo("74-serie")
            app.swipeUp()
            photo("75-serie-episodes")
        }
        open("-FluxTVLang", "fr", "-lastTab", "search", wait: 6)
        photo("71-recherche")
        let field = app.searchFields.firstMatch.exists ? app.searchFields.firstMatch : app.textFields.firstMatch
        if field.exists { type(field, "essai 2"); Thread.sleep(forTimeInterval: 3); photo("72-recherche-resultats") }
    }

    /// Fait défiler l'écran jusqu'à un bouton.
    @discardableResult private func show(_ text: String, _ type: XCUIElement.ElementType = .button) -> Bool {
        for _ in 0..<8 {
            let e = element(text, type)
            if e.exists, e.isHittable { return true }
            app.swipeUp(velocity: .slow)
        }
        photo("introuvable-\(text.prefix(12))")
        XCTFail("« \(text) » introuvable")
        return false
    }

    /// Touche le réglage du thème Or. Après un changement de couleurs, la page doit être revenue à cet endroit.
    private func switchGold() {
        let gold = element("Thème Or", .switch)
        let back = gold.exists && gold.isHittable
        XCTAssertTrue(back, "la page doit être revenue au Pack Soutien")
        guard back || show("Thème Or", .switch) else { return }
        let inner = gold.switches.firstMatch
        inner.exists ? inner.tap() : gold.tap()
        Thread.sleep(forTimeInterval: 3)
    }

    /// Pack Soutien : proposé, acheté, thème Or coupé puis remis, gardé au lancement suivant, remboursé.
    func testSoutien() throws {
        let shop = try openShop()
        // Par la roue dentée, comme tout le monde : `-FluxTVSettings` rouvrirait les réglages à la place de l'app
        launch(["-FluxTVLang", "fr", "-lastTab", "home"], wait: 7)
        tap("Réglages", wait: 2)
        guard show("Pack Soutien") else { return }
        photo("85-soutien")
        tap("Pack Soutien", wait: 5)
        photo("86-soutien-achete")
        switchGold()
        photo("87-soutien-indigo")
        switchGold()
        photo("87-soutien-or")
        for tab in ["home", "live", "movies"] {
            launch(["-FluxTVLang", "fr", "-lastTab", tab], wait: 7)
            photo("88-or-\(tab)")
        }
        try refund(shop)
        launch(["-FluxTVLang", "fr", "-lastTab", "home"], wait: 7)
        photo("89-accueil-rembourse")
        for l in ["en", "pt"] {
            launch(["-FluxTVLang", l, "-lastTab", "home", "-FluxTVSettings", "YES"], wait: 7)
            if show(l == "en" ? "Supporter Pack" : "Pacote de Apoio") { photo("85-\(l)-soutien") }
        }
    }

    func test5Langues() {
        for l in ["en", "pt"] {
            open("-FluxTVLang", l, "-lastTab", "home", "-FluxTVSettings", "YES", wait: 7)
            photo("80-\(l)-reglages")
            app.swipeUp()
            photo("81-\(l)-reglages-bas")
            open("-FluxTVLang", l, "-lastTab", "live", wait: 7)
            photo("82-\(l)-direct")
        }
    }

    /// Contrôle d'accessibilité des écrans principaux.
    func test6Accessibilite() {
        for tab in ["home", "live", "movies", "series", "search"] {
            open("-FluxTVLang", "fr", "-lastTab", tab, wait: 7)
            audit(tab)
        }
        open("-FluxTVLang", "fr", "-lastTab", "home", "-FluxTVSettings", "YES", wait: 7)
        audit("réglages")
        open("-FluxTVLang", "fr", "-lastTab", "movies", wait: 7)
        if tap("Film d’essai 1", wait: 3) { audit("fiche d'un film") }
        open("-FluxTVLang", "fr", "-lastTab", "live", wait: 7)
        if tap("Guide TV", wait: 4) { audit("guide") }
        open("-FluxTVLang", "fr", "-lastTab", "live", "-FluxTVKeepControls", "YES", wait: 7)
        if tap("Essai Un", wait: 8) { audit("lecteur") }
    }

    /// Textes de l'iPhone réglés en très grand : rien ne doit être coupé ni se recouvrir.
    func test7GrandTexte() {
        let big = ["-UIPreferredContentSizeCategoryName", "UICTContentSizeCategoryAccessibilityM", "-FluxTVLang", "fr"]
        for tab in ["home", "live", "movies"] {
            launch(big + ["-lastTab", tab], wait: 7)
            photo("90-grand-\(tab)")
        }
        if tap("Film d’essai 1", wait: 3) { photo("91-grand-fiche") }
        launch(big + ["-lastTab", "home", "-FluxTVSettings", "YES"], wait: 7)
        photo("92-grand-reglages")
        launch(big + ["-lastTab", "live"], wait: 7)
        if tap("Guide TV", wait: 4) { photo("93-grand-guide"); back() }
        if tap("Essai Un", wait: 8) { controls(); photo("94-grand-lecteur") }
    }
}
#endif
