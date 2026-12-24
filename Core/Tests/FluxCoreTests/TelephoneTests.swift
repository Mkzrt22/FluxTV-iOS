import XCTest
@testable import FluxCore

/// Page ouverte par le téléphone (ajout de la source, sauvegarde) et invitation à noter l'app.
final class TelephoneTests: XCTestCase {
    override func setUp() { Tr.language = .fr }

    private func head(_ raw: String, maxBody: Int = MiniHTTP.maxForm) throws -> HTTPHead? {
        try MiniHTTP.head(Data(raw.replacingOccurrences(of: "\n", with: "\r\n").utf8), maxBody: maxBody)
    }

    private func get(_ path: String, host: String? = "192.168.1.20:8765", method: String = "GET") -> HTTPHead {
        HTTPHead(method: method, path: path, host: host, length: 0)
    }

    private func text(_ data: Data) -> String { String(decoding: data, as: UTF8.self) }
    private func status(_ data: Data) -> String { String(text(data).prefix(12).suffix(3)) }

    func testHead() throws {
        let raw = "POST /ABC?x=1 HTTP/1.1\nHost: 192.168.1.20:8765\ncontent-length: 12\n\n"
        XCTAssertEqual(try head(raw), HTTPHead(method: "POST", path: "/ABC", host: "192.168.1.20:8765", bodyLength: 12, length: raw.count + 4))
        XCTAssertNil(try head("GET / HTTP/1.1\nHost: x\n"))
        XCTAssertThrowsError(try head("GET /\n\n"))
        XCTAssertThrowsError(try head("GET / HTTP/1.1\nContent-Length: -1\n\n"))
        XCTAssertThrowsError(try head("GET / HTTP/1.1\nContent-Length: 999999\n\n"))
        // Essai d'un navigateur en HTTPS, en-tête sans fin
        XCTAssertThrowsError(try MiniHTTP.head(Data([0x16, 0x03, 0x01])))
        XCTAssertThrowsError(try MiniHTTP.head(Data(repeating: 65, count: MiniHTTP.maxHead)))
        // Morceau d'une réception plus longue (indices qui ne partent pas de zéro)
        let slice = Data(("xx" + raw.replacingOccurrences(of: "\n", with: "\r\n")).utf8).dropFirst(2)
        XCTAssertEqual(try MiniHTTP.head(slice)?.length, raw.count + 4)
    }

    func testForm() {
        let f = MiniHTTP.form(Data("server=http%3A%2F%2Fa.tv%3A80&user=mo+i&pass=%26%2B%3D&vide=&abc".utf8))
        XCTAssertEqual(f, ["server": "http://a.tv:80", "user": "mo i", "pass": "&+=", "vide": "", "abc": ""])
    }

    func testTypedSource() {
        XCTAssertEqual(Source.typed(server: "a.tv:8080", username: " u ", password: "p"), .xtream(XtreamAccount(server: "http://a.tv:8080", username: "u", password: "p")))
        XCTAssertEqual(Source.typed(server: "http://a.tv/get.php?username=u&password=p", username: "", password: ""),
                       .xtream(XtreamAccount(server: "http://a.tv", username: "u", password: "p")))
        XCTAssertNil(Source.typed(server: "a.tv", username: "u", password: ""))
        XCTAssertEqual(Source.typed(playlist: "a.tv/liste.m3u ", epg: "a.tv/guide.xml"), .playlist(url: "http://a.tv/liste.m3u", epg: "http://a.tv/guide.xml"))
        XCTAssertEqual(Source.typed(playlist: "https://a.tv/liste.m3u", epg: " "), .playlist(url: "https://a.tv/liste.m3u", epg: nil))
        XCTAssertEqual(Source.typed(playlist: "http://a.tv/get.php?username=u&password=p&type=m3u", epg: "")?.xtream?.username, "u")
        XCTAssertNil(Source.typed(playlist: "  ", epg: "http://a.tv/guide.xml"))
    }

    func testCodeAndHost() {
        let link = PhoneLink(.source, code: "ABC234")
        XCTAssertEqual(link.open(host: "192.168.1.20", port: 8765), "http://192.168.1.20:8765/ABC234")
        XCTAssertEqual(status(link.answer(get("/abc234/")).response), "200")
        XCTAssertTrue(link.visited)
        XCTAssertEqual(status(link.answer(get("/ABC234", host: "piege.example:8765")).response), "400")
        XCTAssertEqual(status(link.answer(get("/ABC235")).response), "404")
        XCTAssertEqual(status(link.answer(get("/ABC234/autre")).response), "404")
        XCTAssertEqual(status(link.answer(get("/favicon.ico")).response), "404")
        XCTAssertEqual(status(link.answer(get("/ABC234", method: "PUT")).response), "405")
        XCTAssertNotEqual(PhoneLink(.source).code, PhoneLink(.source).code)
        XCTAssertEqual(PhoneLink(.source).code.count, 6)
    }

    func testTooManyWrongCodes() {
        let link = PhoneLink(.source, code: "ABC234")
        for _ in 0..<PhoneLink.maxBad { _ = link.answer(get("/FAUX"), from: "10.0.0.5") }
        // Cet appareil n'est plus servi, les autres si ; insister ne ferme pas la page à lui seul
        XCTAssertEqual(status(link.answer(get("/ABC234"), from: "10.0.0.5").response), "404")
        XCTAssertEqual(status(link.answer(get("/ABC234"), from: "10.0.0.6").response), "200")
        for _ in 0..<500 { _ = link.answer(get("/FAUX"), from: "10.0.0.5") }
        XCTAssertFalse(link.closed)
        for n in 10..<14 { for _ in 0..<PhoneLink.maxBad { _ = link.answer(get("/FAUX"), from: "10.0.0.\(n)") } }
        XCTAssertTrue(link.closed)
        XCTAssertEqual(status(link.answer(get("/ABC234"), from: "10.0.0.6").response), "404")
    }

    func testSourceSent() {
        let link = PhoneLink(.source, code: "ABC234")
        var r = link.answer(get("/ABC234", method: "POST"), Data("type=xtream&server=a.tv&user=moi&pass=".utf8))
        XCTAssertNil(r.source)
        XCTAssertTrue(text(r.response).contains("Remplis le serveur"))
        XCTAssertEqual(link.state, .waiting)
        r = link.answer(get("/ABC234", method: "POST"), Data("type=xtream&server=a.tv&user=%3Cmoi%3E&pass=secret".utf8))
        XCTAssertEqual(r.source?.xtream?.password, "secret")
        XCTAssertEqual(link.state, .connecting)
        XCTAssertTrue(text(link.answer(get("/ABC234/etat")).response).contains(#"{"etat":"connexion"}"#))
        // Deuxième envoi pendant la connexion : pas pris
        XCTAssertNil(link.answer(get("/ABC234", method: "POST"), Data("type=m3u&url=http://b.tv/l.m3u".utf8)).source)
        // Refusé : le formulaire revient rempli, sans le mot de passe
        link.state = .failed("Refusé \"ici\" </script>")
        XCTAssertTrue(text(link.answer(get("/ABC234/etat")).response).contains(#""message":"Refusé \"ici\" \u003c/script\u003e""#))
        let form = text(link.answer(get("/ABC234")).response)
        XCTAssertTrue(form.contains("&lt;moi&gt;") && form.contains("&lt;/script&gt;"))
        XCTAssertFalse(form.contains("secret"))
        link.state = .connected
        XCTAssertTrue(text(link.answer(get("/ABC234")).response).contains("C’est fait"))
        XCTAssertNil(link.answer(get("/ABC234", method: "POST"), Data("type=m3u&url=http://b.tv/l.m3u".utf8)).source)
    }

    func testBackupPage() {
        let link = PhoneLink(.backup, code: "ABC234")
        var received: Data?
        link.export = { Data("{\"app\":\"FluxTV\"}".utf8) }
        link.restore = { received = $0; return $0.isEmpty ? nil : 3 }
        XCTAssertTrue(text(link.answer(get("/ABC234")).response).contains("Télécharger la sauvegarde"))
        let file = text(link.answer(get("/ABC234/" + Backup.fileName)).response)
        XCTAssertTrue(file.contains("attachment; filename=\"fluxtv-sauvegarde.json\"") && file.hasSuffix("{\"app\":\"FluxTV\"}"))
        XCTAssertTrue(text(link.answer(get("/ABC234/restaurer", method: "POST"), Data("x".utf8)).response).contains(#"{"ok":true,"message":"3 éléments restaurés"}"#))
        XCTAssertEqual(received, Data("x".utf8))
        XCTAssertTrue(text(link.answer(get("/ABC234/restaurer", method: "POST")).response).contains(#""ok":false"#))
        XCTAssertEqual(status(link.answer(get("/ABC234/etat")).response), "404")
        link.export = { nil }
        XCTAssertTrue(text(link.answer(get("/ABC234/" + Backup.fileName)).response).contains("n’a pas pu être préparée"))
    }

    func testPagesInEveryLanguage() {
        defer { Tr.language = .fr }
        for (language, word) in [(Tr.Language.fr, "Ajoute ta source"), (.en, "Add your source"), (.pt, "Adicione sua fonte")] {
            Tr.language = language
            let page = text(PhoneLink(.source, code: "ABC234").answer(get("/ABC234")).response)
            XCTAssertTrue(page.contains(word), "\(language)")
            XCTAssertFalse(page.contains("Optional(") || page.contains("\\("), "\(language)")
        }
    }

    func testHomeNetwork() {
        for ip in ["10.0.0.1", "172.16.0.2", "172.31.255.1", "192.168.1.20"] { XCTAssertTrue(PhoneLink.isHome(ip), ip) }
        for ip in ["172.32.0.1", "8.8.8.8", "169.254.1.1", "192.168.1", "192.168.1.300", "", "127.0.0.1"] { XCTAssertFalse(PhoneLink.isHome(ip), ip) }
    }

    func testRating() {
        var p = RatePolicy(), calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(identifier: "UTC") ?? .current
        let day = 86_400.0, start = Date(timeIntervalSince1970: 1_800_000_000)
        XCTAssertFalse(p.add(4000, failed: false, now: start, calendar: calendar))
        XCTAssertFalse(p.add(4000, failed: false, now: start.addingTimeInterval(60), calendar: calendar))       // même jour
        XCTAssertFalse(p.add(4000, failed: false, now: start.addingTimeInterval(day), calendar: calendar))
        XCTAssertFalse(p.add(300, failed: false, now: start.addingTimeInterval(2 * day), calendar: calendar))    // trop court
        XCTAssertFalse(p.add(900, failed: true, now: start.addingTimeInterval(2 * day), calendar: calendar))     // s'est mal passé
        XCTAssertTrue(p.add(900, failed: false, now: start.addingTimeInterval(2 * day), calendar: calendar))
        p.asked = true
        XCTAssertFalse(p.add(900, failed: false, now: start.addingTimeInterval(3 * day), calendar: calendar))
    }
}
