import Foundation

// ───────────────────────────── HTTP, le strict nécessaire ─────────────────────────────

/// En-tête d'une requête reçue par la page du téléphone.
struct HTTPHead: Equatable {
    var method: String
    var path: String
    var host: String?
    var bodyLength = 0
    /// Taille de l'en-tête, ligne vide comprise.
    var length: Int
}

enum MiniHTTP {
    struct Invalid: Error {}
    static let maxHead = 8 * 1024
    static let maxForm = 16 * 1024

    /// En-tête complet dans les octets reçus ; nil : il en manque. Une erreur si ce n'est pas une requête lisible.
    static func head(_ data: Data, maxBody: Int = maxForm) throws -> HTTPHead? {
        // Pas du HTTP (un navigateur essaie d'abord en HTTPS) : refusé tout de suite, il repasse aussitôt en HTTP
        if let first = data.first, !(65...90).contains(first) { throw Invalid() }
        guard let end = data.prefix(maxHead).range(of: Data("\r\n\r\n".utf8)) else {
            if data.count >= maxHead { throw Invalid() }
            return nil
        }
        let lines = String(decoding: data[data.startIndex..<end.lowerBound], as: UTF8.self).components(separatedBy: "\r\n")
        let first = lines[0].split(separator: " ", omittingEmptySubsequences: false)
        guard first.count == 3, first[1].hasPrefix("/"), first[2].hasPrefix("HTTP/1.") else { throw Invalid() }
        var head = HTTPHead(method: first[0].uppercased(), path: String(first[1].prefix { $0 != "?" && $0 != "#" }),
                            length: data.distance(from: data.startIndex, to: end.upperBound))
        for line in lines.dropFirst() {
            guard let colon = line.firstIndex(of: ":") else { continue }
            let value = line[line.index(after: colon)...].trimmingCharacters(in: .whitespaces)
            switch line[..<colon].lowercased() {
            case "host": head.host = value
            case "content-length":
                guard let n = Int(value), (0...maxBody).contains(n) else { throw Invalid() }
                head.bodyLength = n
            default: break
            }
        }
        return head
    }

    /// Champs d'un formulaire (application/x-www-form-urlencoded).
    static func form(_ body: Data) -> [String: String] {
        func decode(_ s: Substring) -> String {
            let spaced = s.replacingOccurrences(of: "+", with: " ")
            return spaced.removingPercentEncoding ?? spaced
        }
        return Dictionary(String(decoding: body, as: UTF8.self).split(separator: "&").map { field in
            let pair = field.split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
            return (decode(pair[0]), pair.count > 1 ? decode(pair[1]) : "")
        }, uniquingKeysWith: { a, _ in a })
    }

    /// Réponse complète : rien n'est gardé en cache, rien ne s'ouvre dans un cadre, rien n'est chargé ailleurs.
    static func response(_ status: Int, _ type: String, _ body: Data, headers: [String] = []) -> Data {
        let reasons = [200: "OK", 400: "Bad Request", 404: "Not Found", 405: "Method Not Allowed"]
        let lines = ["HTTP/1.1 \(status) \(reasons[status] ?? "OK")", "Content-Type: \(type)", "Content-Length: \(body.count)",
                     "Cache-Control: no-store", "X-Content-Type-Options: nosniff", "X-Frame-Options: DENY", "Referrer-Policy: no-referrer",
                     "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; form-action 'self'",
                     "Connection: close"] + headers
        return Data((lines.joined(separator: "\r\n") + "\r\n\r\n").utf8) + body
    }
}

// ───────────────────────────── Source tapée ─────────────────────────────

extension Source {
    /// Compte tapé, à l'écran ou sur un téléphone ; un lien de playlist Xtream collé dans « Serveur » suffit. Nil s'il en manque.
    static func typed(server: String, username: String, password: String) -> Source? {
        let account = XtreamAccount.fromPlaylistURL(server) ?? XtreamAccount(server: server, username: username, password: password)
        return account.isComplete ? .xtream(account) : nil
    }

    /// Playlist tapée ; celle d'un serveur Xtream passe par son compte (affiches, résumés et guide en plus). Nil si l'adresse manque.
    static func typed(playlist: String, epg: String) -> Source? {
        func address(_ s: String) -> String? {
            let a = s.trimmingCharacters(in: .whitespacesAndNewlines), low = a.lowercased()
            return a.isEmpty ? nil : low.hasPrefix("http://") || low.hasPrefix("https://") ? a : "http://" + a
        }
        guard let url = address(playlist), let host = URLComponents(string: url)?.host, !host.isEmpty else { return nil }
        return XtreamAccount.fromPlaylistURL(url).map(Source.xtream) ?? .playlist(url: url, epg: address(epg))
    }
}

// ───────────────────────────── La page du téléphone ─────────────────────────────

/**
 Page que l'Apple TV sert elle-même sur le réseau de la maison. Le téléphone l'ouvre en scannant un QR code : il y colle son
 abonnement, ou y garde sa sauvegarde. Rien ne passe par Internet. L'adresse contient un code tiré au hasard à chaque
 ouverture ; un appareil qui se trompe trop souvent n'est plus servi, puis la page se ferme. Même fonctionnement que sur Xbox
 et Android. À n'utiliser que depuis un seul fil.
 */
final class PhoneLink {
    enum Purpose { case source, backup }
    enum State: Equatable { case waiting, connecting, connected, failed(String) }

    /// Mauvais codes acceptés d'un même appareil, puis de tous.
    static let maxBad = 30, maxBadTotal = 120
    private static let alphabet = Array("ABCDEFGHJKLMNPQRSTUVWXYZ23456789")      // sans 0/O ni 1/I

    let code: String
    let purpose: Purpose
    /// Avancement montré au téléphone.
    var state = State.waiting
    /// Sauvegarde à télécharger ; contenus restaurés depuis celle qu'envoie le téléphone (nil : illisible).
    var export: () -> Data? = { nil }
    var restore: (Data) -> Int? = { _ in nil }
    /// Le téléphone a ouvert la page.
    private(set) var visited = false
    private var bad: [String: Int] = [:]
    private var host: String?
    /// Dernier envoi, sans le mot de passe : « Corriger » le redonne au téléphone.
    private var last: [String: String] = [:]

    init(_ purpose: Purpose, code: String? = nil) {
        self.purpose = purpose
        self.code = code ?? String((0..<6).map { _ in PhoneLink.alphabet.randomElement() ?? "A" })
    }

    /// Trop de mauvais codes : la page ne répond plus.
    var closed: Bool { bad.values.reduce(0, +) >= PhoneLink.maxBadTotal }
    var maxBody: Int { purpose == .backup ? Backup.maxBytes : MiniHTTP.maxForm }

    /// Adresse du QR code ; les requêtes qui visent un autre nom seront refusées (un site piégé ne peut pas parler à la télé).
    func open(host: String, port: Int) -> String {
        self.host = "\(host):\(port)"
        return "http://\(host):\(port)/\(code)"
    }

    /// Réseau de la maison : 10.x, 172.16 à 172.31, 192.168.x.
    static func isHome(_ ip: String) -> Bool {
        let n = ip.split(separator: ".", omittingEmptySubsequences: false).compactMap { UInt8($0) }
        return n.count == 4 && (n[0] == 10 || n[0] == 172 && (16...31).contains(n[1]) || n[0] == 192 && n[1] == 168)
    }

    static var unreadable: Data { MiniHTTP.response(400, "text/plain; charset=utf-8", Data("Bad Request".utf8)) }

    /// Réponse à une requête, et la source envoyée s'il y en a une. `from` : l'appareil qui la fait.
    func answer(_ head: HTTPHead, _ body: Data = Data(), from: String = "") -> (response: Data, source: Source?) {
        if let host, head.host?.lowercased() != host { return (PhoneLink.unreadable, nil) }
        let parts = head.path.split(separator: "/").map(String.init)
        guard let given = parts.first else { return page(200, Pages.welcome) }
        if ["favicon.ico", "apple-touch-icon.png", "apple-touch-icon-precomposed.png"].contains(given) {
            return (MiniHTTP.response(404, "text/plain; charset=utf-8", Data()), nil)
        }
        guard bad[from, default: 0] < PhoneLink.maxBad else { return page(404, Pages.wrongCode) }
        guard given.uppercased() == code, parts.count <= 2, !closed else {
            if bad.count < 4096 || bad[from] != nil { bad[from, default: 0] += 1 }
            return page(404, Pages.wrongCode)
        }
        visited = true
        let part = parts.count > 1 ? parts[1] : nil
        return purpose == .backup ? backup(head, part, body) : source(head, part, body)
    }

    private func page(_ status: Int, _ html: String) -> (response: Data, source: Source?) {
        (MiniHTTP.response(status, "text/html; charset=utf-8", Data(html.utf8)), nil)
    }

    private func json(_ text: String) -> (response: Data, source: Source?) {
        (MiniHTTP.response(200, "application/json; charset=utf-8", Data(text.utf8)), nil)
    }

    // Ajout de la source

    private func source(_ head: HTTPHead, _ part: String?, _ body: Data) -> (response: Data, source: Source?) {
        if part == "etat" {
            switch state {
            case .waiting: return json(#"{"etat":"attente"}"#)
            case .connecting: return json(#"{"etat":"connexion"}"#)
            case .connected: return json(#"{"etat":"ok"}"#)
            case .failed(let why): return json(#"{"etat":"erreur","message":"# + Pages.js(why) + "}")
            }
        }
        guard part == nil else { return page(404, Pages.wrongCode) }
        if state == .connected { return page(200, Pages.done) }
        guard head.method == "POST" else {
            if head.method != "GET" { return page(405, Pages.form(code)) }
            switch state {
            case .connecting: return page(200, Pages.sent(code))
            case .failed(let why): return page(200, Pages.form(code, error: why, last))
            default: return page(200, Pages.form(code))
            }
        }
        let form = MiniHTTP.form(body)
        if state == .connecting {
            return page(200, Pages.form(code, error: T("La télé se connecte déjà, réessaie dans un instant.", "The TV is already connecting, try again in a moment."), form))
        }
        let playlist = form["type"] == "m3u"
        guard let source = playlist ? Source.typed(playlist: form["url"] ?? "", epg: form["epg"] ?? "")
            : Source.typed(server: form["server"] ?? "", username: form["user"] ?? "", password: form["pass"] ?? "") else {
            return page(200, Pages.form(code, error: playlist ? T("Indique l’adresse de la playlist.", "Enter the playlist URL.")
                : T("Remplis le serveur, le nom d’utilisateur et le mot de passe.", "Fill in the server, username and password."), form))
        }
        state = .connecting
        last = form
        last["pass"] = nil
        return (page(200, Pages.sent(code)).response, source)
    }

    // Sauvegarde

    private func backup(_ head: HTTPHead, _ part: String?, _ body: Data) -> (response: Data, source: Source?) {
        switch (head.method, part) {
        case ("GET", nil):
            return page(200, Pages.backup(code))
        case ("GET", Backup.fileName?):
            guard let data = export() else {
                return page(200, Pages.backup(code, error: T("La sauvegarde n’a pas pu être préparée. Réessaie.", "The backup couldn’t be prepared. Try again.")))
            }
            return (MiniHTTP.response(200, "application/json; charset=utf-8", data, headers: ["Content-Disposition: attachment; filename=\"\(Backup.fileName)\""]), nil)
        case ("POST", "restaurer"?):
            let count = restore(body)
            return json("{\"ok\":\((count ?? 0) > 0),\"message\":\(Pages.js(Backup.result(count)))}")
        case (_, nil):
            return page(405, Pages.backup(code))
        default:
            return page(404, Pages.wrongCode)
        }
    }
}

extension Backup {
    /// Résultat d'une restauration, pour l'utilisateur ; nil : fichier illisible.
    static func result(_ count: Int?) -> String {
        switch count {
        case nil: return T("Ce fichier n’est pas une sauvegarde FluxTV lisible.", "This file isn’t a readable FluxTV backup.")
        case 0?: return T("Aucun favori ni reprise dans ce fichier.", "No favorites or watch progress in this file.")
        case 1?: return T("1 élément restauré", "1 item restored")
        case let n?: return T("\(n) éléments restaurés", "\(n) items restored", "\(n) itens restaurados")
        }
    }
}

/// Pages du téléphone : rien n'est chargé ailleurs, et elles sont dans la langue de l'app.
private enum Pages {
    static func esc(_ s: String) -> String {
        s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;")
            .replacingOccurrences(of: "\"", with: "&quot;").replacingOccurrences(of: "'", with: "&#39;")
    }

    /// Texte entre guillemets, sûr dans un script comme en JSON.
    static func js(_ s: String) -> String {
        "\"" + s.unicodeScalars.map { c -> String in
            switch c {
            case "\"", "\\": return "\\" + String(c)
            case "<", ">", "&", "\u{2028}", "\u{2029}": return "\\u" + hex(c)
            default: return c.value < 0x20 ? "\\u" + hex(c) : String(c)
            }
        }.joined() + "\""
    }
    private static func hex(_ c: Unicode.Scalar) -> String { let h = String(c.value, radix: 16); return String(repeating: "0", count: max(0, 4 - h.count)) + h }

    private static func frame(_ title: String, _ content: String, script: String = "") -> String {
        """
        <!doctype html><html lang="\(Tr.language == .pt ? "pt-BR" : Tr.language.rawValue)"><head><meta charset="utf-8">\
        <meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover"><meta name="color-scheme" content="dark">\
        <meta name="robots" content="noindex"><title>\(esc(title))</title><style>\(css)</style></head><body><main>\
        <div class="brand"><span class="logo" aria-hidden="true">▶</span><b>FluxTV</b></div>\(content)</main>\
        \(script.isEmpty ? "" : "<script>\(script)</script>")</body></html>
        """
    }

    private static let css = """
        :root{--bg:#0b0a1e;--card:#17153a;--line:#2e2a5c;--text:#f3f1ff;--dim:#b9b4e0;--accent:#7c6cff;--accent2:#b24dff;--ok:#34d399}\
        *{box-sizing:border-box}html{-webkit-text-size-adjust:100%}\
        body{margin:0;min-height:100vh;background:radial-gradient(120% 80% at 10% 0%,#25206b 0%,transparent 55%),radial-gradient(120% 80% at 100% 100%,#3d1559 0%,transparent 55%),var(--bg);\
        color:var(--text);font:16px/1.45 -apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif}\
        main{max-width:460px;margin:0 auto;padding:28px 18px 40px}\
        .brand{display:flex;align-items:center;gap:10px;font-size:20px;margin-bottom:22px}\
        .logo{display:inline-grid;place-items:center;width:34px;height:34px;border-radius:10px;font-size:14px;background:linear-gradient(135deg,var(--accent),var(--accent2))}\
        h1{font-size:25px;line-height:1.2;margin:0 0 8px}h2{font-size:18px;margin:0 0 10px}p{color:var(--dim);margin:0 0 14px}\
        .tabs{display:grid;grid-template-columns:1fr 1fr;gap:6px;background:var(--card);border:1px solid var(--line);border-radius:14px;padding:5px;margin:18px 0}\
        .tabs label{text-align:center;padding:10px 6px;border-radius:10px;font-weight:600;color:var(--dim);cursor:pointer}\
        input[type=radio]{position:absolute;opacity:0;pointer-events:none}\
        #t-x:checked~.tabs label[for=t-x],#t-m:checked~.tabs label[for=t-m]{background:linear-gradient(135deg,var(--accent),var(--accent2));color:#fff}\
        .pane{display:none}#t-x:checked~.px,#t-m:checked~.pm{display:block}label.f{display:block;font-size:14px;color:var(--dim);margin:14px 0 6px}\
        input[type=text],input[type=password]{width:100%;font-size:17px;padding:13px 14px;border-radius:12px;border:1px solid var(--line);background:#0f0d29;color:var(--text);outline:none}\
        input:focus{border-color:var(--accent)}.hint{font-size:13px;color:#a8a2d8;margin-top:8px}\
        button,.btn{display:block;width:100%;margin-top:22px;padding:15px;border:0;border-radius:14px;font-size:17px;font-weight:700;color:#fff;text-align:center;text-decoration:none;cursor:pointer;background:linear-gradient(135deg,var(--accent),var(--accent2))}\
        .err,.ok{border-radius:12px;padding:12px 14px;margin:14px 0}.err{background:rgba(255,107,138,.12);border:1px solid rgba(255,107,138,.45);color:#ffd3dc}\
        .ok{background:rgba(52,211,153,.12);border:1px solid rgba(52,211,153,.45);color:#c9f7e4}\
        .card{background:var(--card);border:1px solid var(--line);border-radius:16px;padding:18px;margin-top:16px}\
        .spin{width:34px;height:34px;border-radius:50%;border:4px solid var(--line);border-top-color:var(--accent);animation:r 1s linear infinite;margin:6px 0 14px}@keyframes r{to{transform:rotate(360deg)}}\
        .done{display:grid;place-items:center;width:52px;height:52px;border-radius:50%;background:var(--ok);color:#0b0a1e;font-size:28px;font-weight:800;margin:2px 0 14px}.small{font-size:13px;color:#a8a2d8;margin-top:18px}
        """

    static var welcome: String {
        frame("FluxTV", "<h1>\(esc(T("Scanne le QR code de ta télé", "Scan the QR code on your TV")))</h1><p>"
            + esc(T("Il s’affiche dans FluxTV, sur ton Apple TV. Scanne-le avec l’appareil photo de ce téléphone.",
                    "FluxTV shows it on your Apple TV. Scan it with this phone’s camera.")) + "</p>")
    }

    static var wrongCode: String {
        frame("FluxTV", "<h1>\(esc(T("Ce lien n’est plus valable", "This link is no longer valid")))</h1><p>"
            + esc(T("Scanne à nouveau le QR code affiché sur ta télé\u{A0}: il change à chaque fois.",
                    "Scan the QR code shown on your TV again: it changes every time.")) + "</p>")
    }

    static var done: String {
        frame("FluxTV", "<div class=\"card\"><div class=\"done\">✓</div><h1>\(esc(T("C’est fait\u{A0}!", "All done!")))</h1><p>"
            + esc(T("Ta télé affiche tes chaînes. Tu peux fermer cette page.", "Your TV is showing your channels. You can close this page.")) + "</p></div>")
    }

    static func form(_ code: String, error: String? = nil, _ values: [String: String] = [:]) -> String {
        let m3u = values["type"] == "m3u"
        func field(_ id: String, _ label: String, _ hint: String = "", more: String = "") -> String {
            "<label class=\"f\" for=\"\(id)\">\(esc(label))</label><input type=\"text\" id=\"\(id)\" name=\"\(id)\" \(more) autocapitalize=\"off\" "
                + "autocorrect=\"off\" spellcheck=\"false\" placeholder=\"\(esc(hint))\" value=\"\(esc(values[id] ?? ""))\">"
        }
        // « novalidate » et champs « text » : le navigateur ne refuse pas une adresse sans « http:// », que l'app accepte
        return frame(T("FluxTV\u{A0}: ajoute ta source", "FluxTV: add your source"), """
            <h1>\(esc(T("Ajoute ta source", "Add your source")))</h1>\
            <p>\(esc(T("Colle ici les infos de ton abonnement\u{A0}: elles partent directement vers ta télé, sur ton réseau.",
                       "Paste your subscription details here: they go straight to your TV, on your home network.")))</p>\
            \(error.map { "<div class=\"err\">\(esc($0))</div>" } ?? "")\
            <form method="post" action="/\(code)" autocomplete="on" novalidate>\
            <input type="radio" name="type" value="xtream" id="t-x"\(m3u ? "" : " checked")><input type="radio" name="type" value="m3u" id="t-m"\(m3u ? " checked" : "")>\
            <div class="tabs"><label for="t-x">\(esc(T("Compte Xtream", "Xtream account")))</label><label for="t-m">\(esc(T("Playlist M3U", "M3U playlist")))</label></div>\
            <div class="pane px">\(field("server", T("Serveur", "Server"), T("http://mon-serveur.com:8080", "http://my-server.com:8080"), more: "inputmode=\"url\""))\
            \(field("user", T("Nom d’utilisateur", "Username"), more: "autocomplete=\"username\""))\
            <label class="f" for="pass">\(esc(T("Mot de passe", "Password")))</label><input type="password" id="pass" name="pass" autocomplete="current-password">\
            <div class="hint">\(esc(T("Tu peux aussi coller le lien complet de ta playlist Xtream dans «\u{A0}Serveur\u{A0}».",
                                      "You can also paste your full Xtream playlist link into “Server”.")))</div></div>\
            <div class="pane pm">\(field("url", T("Adresse de la playlist", "Playlist URL"), "http://…/playlist.m3u", more: "inputmode=\"url\""))\
            \(field("epg", T("Guide TV (facultatif)", "TV guide (optional)"), "http://…/guide.xml", more: "inputmode=\"url\""))</div>\
            <button type="submit">\(esc(T("Envoyer à la télé", "Send to the TV")))</button></form>\
            <p class="small">\(esc(T("FluxTV est un lecteur\u{A0}: il ne fournit aucune chaîne. Tes identifiants restent sur ta télé.",
                                     "FluxTV is a player: it doesn’t provide any channels. Your login details stay on your TV.")))</p>
            """)
    }

    static func sent(_ code: String) -> String {
        let content = """
            <div class="card"><div class="spin" id="spin"></div><h1 id="t">\(esc(T("Envoyé à la télé", "Sent to the TV")))</h1>\
            <p id="m">\(esc(T("Connexion à ton abonnement…", "Connecting to your subscription…")))</p>\
            <a class="btn" id="fix" href="/\(code)" style="display:none">\(esc(T("Corriger", "Fix it")))</a></div>\
            <noscript><p>\(esc(T("Regarde ta télé pour la suite.", "Check your TV for what happens next.")))</p></noscript>
            """
        let script = """
            var n=0;function q(i){return document.getElementById(i)}function end(t,m){q('spin').style.display='none';if(t)q('t').textContent=t;q('m').textContent=m}\
            function f(){fetch('/\(code)/etat',{cache:'no-store'}).then(function(r){return r.json()}).then(function(s){n=0;\
            if(s.etat==='ok'){end(\(js(T("C’est fait\u{A0}!", "All done!"))),\(js(T("Ta télé affiche tes chaînes. Tu peux fermer cette page.", "Your TV is showing your channels. You can close this page."))));\
            q('t').insertAdjacentHTML('beforebegin','<div class=done>✓</div>');return}\
            if(s.etat==='erreur'){end(\(js(T("La connexion n’a pas marché", "The connection didn’t work"))),s.message||'');q('fix').style.display='block';return}\
            setTimeout(f,1500)}).catch(function(){if(++n>3)end('',\(js(T("La télé ne répond plus\u{A0}: regarde-la, la connexion a peut-être réussi.", "The TV stopped answering: check it, the connection may have worked."))));\
            else setTimeout(f,2000)})}setTimeout(f,1200);
            """
        return frame(T("FluxTV\u{A0}: envoyé", "FluxTV: sent"), content, script: script)
    }

    static func backup(_ code: String, error: String? = nil) -> String {
        let file = Backup.fileName
        let content = """
            <h1>\(esc(T("Sauvegarde FluxTV", "FluxTV backup")))</h1>\
            <p>\(esc(T("Tes favoris, ton historique, tes reprises et les épisodes vus, sans aucun identifiant de compte. Le fichier reste sur ce téléphone\u{A0}: il sert même après avoir supprimé FluxTV, ou sur un autre appareil.",
                       "Your favorites, history, watch progress and watched episodes, without any login details. The file stays on this phone: it still works after deleting FluxTV, or on another device.")))</p>\
            \(error.map { "<div class=\"err\">\(esc($0))</div>" } ?? "")\
            <div class="card"><h2>\(esc(T("Garder une sauvegarde", "Keep a backup")))</h2>\
            <a class="btn" href="/\(code)/\(file)" download="\(file)">\(esc(T("Télécharger la sauvegarde", "Download the backup")))</a>\
            <p class="small">\(esc(T("Le fichier «\u{A0}\(file)\u{A0}» va dans les téléchargements de ton téléphone.", "The “\(file)” file goes to your phone’s downloads.",
                                     "O arquivo “\(file)” vai para os downloads do seu celular.")))</p></div>\
            <div class="card"><h2>\(esc(T("Restaurer une sauvegarde", "Restore a backup")))</h2>\
            <p>\(esc(T("Ses favoris et ses reprises s’ajoutent à ceux de la télé.", "Its favorites and watch progress are added to the TV’s.")))</p>\
            <label class="btn" for="f">\(esc(T("Choisir le fichier de sauvegarde", "Choose the backup file")))</label>\
            <input type="file" id="f" accept=".json,application/json,text/plain" style="display:none"><div id="r"></div></div>\
            <noscript><p>\(esc(T("Active JavaScript dans le navigateur pour restaurer.", "Turn on JavaScript in the browser to restore.")))</p></noscript>
            """
        let script = """
            var f=document.getElementById('f'),r=document.getElementById('r');function say(c,t){r.className=c;r.textContent=t}\
            f.onchange=function(){var x=f.files&&f.files[0];if(!x)return;say('small',\(js(T("Envoi à la télé…", "Sending to the TV…"))));\
            var d=new FileReader();d.onload=function(){fetch('/\(code)/restaurer',{method:'POST',cache:'no-store',headers:{'Content-Type':'application/json'},body:d.result})\
            .then(function(p){return p.json()}).then(function(s){say(s.ok?'ok':'err',s.message||'')})\
            .catch(function(){say('err',\(js(T("La télé ne répond plus\u{A0}: vérifie qu’elle affiche toujours le QR code.", "The TV stopped answering: check it still shows the QR code."))))});f.value=''};d.readAsText(x)}
            """
        return frame(T("FluxTV\u{A0}: sauvegarde", "FluxTV: backup"), content, script: script)
    }
}
