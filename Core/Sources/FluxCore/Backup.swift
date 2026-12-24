import Foundation

/**
 Sauvegarde des favoris, reprises, historique et « vus », dans le fichier que lisent toutes les apps FluxTV (« format 2 »).
 Elle ne contient ni l'adresse du fournisseur, ni les identifiants, ni le code parental : seulement l'empreinte de la source.
 */
enum Backup {
    static let fileName = "fluxtv-sauvegarde.json"
    static let maxBytes = 4 * 1024 * 1024

    /// Langues retenues dans le lecteur (`TrackMemory.off` : sans sous-titres).
    struct Tracks: Equatable, Sendable {
        var audio: String?
        var subtitles: String?
    }

    struct Content: Sendable {
        /// Données de la source en place, puis celles des autres sources (empreinte → données).
        var library = LibraryData()
        var others: [String: LibraryData] = [:]
        var tracks = Tracks()
        /// Favoris, reprises et contenus de l'historique lus.
        var count = 0
    }

    // ───────────────────────────── Écriture ─────────────────────────────

    /// `live` : catégories du direct (leur ordre est noté par nom, comme sur Android).
    static func make(_ lib: LibraryData, source: Source, live: [Category], tracks: Tracks, now: Date = Date()) throws -> Data {
        let mark = source.fingerprint, account = source.xtream != nil
        func ms(_ d: Date) -> Int { Int(d.timeIntervalSince1970 * 1000) }

        func entry(_ r: ContentRef, at: Date? = nil) -> JSONObject {
            var o: JSONObject = ["id": r.kind == .series ? "series:" + (r.seriesId ?? r.id) : r.id, "kind": r.kind.rawValue, "name": r.name, "src": mark]
            o["url"] = address(r, account: account)
            o["logo"] = r.image.flatMap { $0.hasPrefix("http") && !carriesAccount($0) ? $0 : nil }
            o["group"] = r.group
            o["tvg"] = r.tvgId
            o["ua"] = r.userAgent
            o["num"] = r.num
            o["series"] = r.seriesId
            o["show"] = r.seriesName
            o["season"] = r.season
            o["episode"] = r.episode
            o["cat"] = r.category
            if r.adult == true { o["adult"] = true }
            o["at"] = at.map(ms)
            return o
        }

        var settings: JSONObject = ["subs_off": tracks.subtitles == TrackMemory.off]
        settings["audio_lang"] = tracks.audio
        settings["sub_lang"] = tracks.subtitles == TrackMemory.off ? nil : tracks.subtitles
        var choices: JSONObject = [:]
        if !lib.choices.countries.isEmpty { choices["countries"] = lib.choices.countries.sorted() }
        if let order = lib.choices.order["live"] {
            let names = Dictionary(live.map { ($0.id, $0.rawName) }, uniquingKeysWith: { a, _ in a })
            choices["order_live"] = order.compactMap { names[$0] }
        }
        choices["order_vod"] = lib.choices.order["vod"].map { $0.map { "vod:" + $0 } }
        choices["order_ser"] = lib.choices.order["series"].map { $0.map { "ser:" + $0 } }
        settings["channel_choices"] = choices

        // L'historique n'a pas d'heures : celle de la reprise, toujours au moins une seconde avant le contenu précédent (l'ordre est gardé)
        var at = now.addingTimeInterval(1)
        let past = lib.history.map { r -> JSONObject in
            at = min(at.addingTimeInterval(-1), lib.positions[r.id]?.updated ?? now)
            return entry(r, at: at)
        }
        var series: JSONObject = [:]
        for r in lib.history.reversed() where r.kind == .episode { if let sid = r.seriesId { series[sid] = r.id } }
        let root: JSONObject = [
            "app": "FluxTV", "format": 2, "exported": Int(now.timeIntervalSince1970), "source": mark,
            "favorites": lib.favorites.map { entry($0) },
            "history": past,
            "positions": lib.positions.mapValues { [Int($0.position * 1000), Int($0.duration * 1000), ms($0.updated), mark] as [Any] },
            "watched": lib.watched.ids, "series": series, "settings": settings,
        ]
        return try JSONSerialization.data(withJSONObject: root, options: [.sortedKeys, .withoutEscapingSlashes])
    }

    /// Adresse à noter : gabarit sans le compte ({H}, {U}, {P}), ou adresse de playlist si elle ne porte ni compte ni jeton.
    private static func address(_ r: ContentRef, account: Bool) -> String? {
        if r.kind == .series { return "fluxtv://series/" + (r.seriesId ?? "") }
        if account, let id = r.numericId {
            switch r.kind {
            case .live: return "{H}/live/{U}/{P}/\(id).ts"
            case .movie: return "{H}/movie/{U}/{P}/\(id).\(r.ext ?? "mp4")"
            case .episode: return "{H}/series/{U}/{P}/\(id).\(r.ext ?? "mkv")"
            case .series, .other: return nil
            }
        }
        return r.url.flatMap { isShareable($0) ? $0 : nil }
    }

    // ───────────────────────────── Lecture ─────────────────────────────

    /// Nil si le fichier n'est pas une sauvegarde FluxTV.
    static func read(_ data: Data, source: Source, live: [Category] = []) -> Content? {
        guard data.count <= maxBytes, let root = JSON.object(data), (root.int("format") ?? 0) >= 2,
              root["favorites"] is [Any] || root["positions"] is JSONObject || root["history"] is [Any] else { return nil }
        let mark = source.fingerprint
        /// Bibliothèque visée : sans empreinte (sauvegarde ancienne) ou même empreinte, la source en place.
        func owner(_ src: String?) -> String { src.map { $0.isEmpty ? mark : String($0.prefix(12)) } ?? mark }
        var all: [String: LibraryData] = [:], count = 0
        // Contenus de playlist : chaque app calcule son propre identifiant d'après l'adresse
        var ids: [String: String] = [:]

        func ref(_ o: JSONObject) -> ContentRef? {
            guard var id = o.str("id") else { return nil }
            let url = o.str("url").flatMap { $0.contains("{") || $0.hasPrefix("fluxtv:") ? nil : $0 }
            // Série d'un compte (« ser:12 ») ou d'une playlist, dont l'identifiant n'est pas un nombre (« m3us:… »)
            if id.hasPrefix("series:") {
                let series = id.dropFirst("series:".count)
                id = (series.allSatisfy(\.isNumber) ? "ser:" : "m3us:") + series
            }
            if id.hasPrefix("u:"), let url {
                let own = Ids.fromURL(url)
                ids[id] = own
                id = own
            }
            let kind = o.str("kind").flatMap(ContentKind.init(rawValue:)) ?? kindOf(id, url: url, name: o.str("name") ?? "")
            guard kind != .other, !Ids.isReplay(id) else { return nil }
            let marker = kind == .episode ? M3U.episodeMarker(in: o.str("name") ?? "") : nil
            let ext = o.str("url").flatMap { $0.split(separator: "?").first?.split(separator: "/").last?.split(separator: ".").dropFirst().last }.map(String.init)
            return ContentRef(id: id, kind: kind, name: o.str("name") ?? "", image: o.str("logo"), group: o.str("group"),
                              ext: ext.flatMap { $0.count <= 4 && kind != .live ? $0 : nil }, seriesId: o.str("series"),
                              seriesName: o.str("show") ?? (kind == .episode ? marker?.show ?? o.str("group") : nil),
                              season: o.int("season") ?? marker?.season, episode: o.int("episode") ?? marker?.episode,
                              url: url, userAgent: o.str("ua"), tvgId: o.str("tvg"), num: o.int("num"), category: o.str("cat"),
                              adult: o.flag("adult") ? true : nil)
        }

        for case let o as JSONObject in root.arr("favorites") ?? [] {
            guard let r = ref(o) else { continue }
            let to = owner(o.str("src"))
            if !(all[to]?.isFavorite(r.id) ?? false) { all[to, default: LibraryData()].favorites.append(r); count += 1 }
        }
        // Du plus ancien au plus récent : l'ordre du fichier, sauf si les heures disent autre chose
        let past = (root.arr("history") ?? []).enumerated().compactMap { i, v in (v as? JSONObject).map { (o: $0, at: $0.double("at") ?? -Double(i)) } }
        for h in past.sorted(by: { $0.at < $1.at }) {
            guard let r = ref(h.o), r.kind != .series else { continue }
            all[owner(h.o.str("src")), default: LibraryData()].addHistory(r)
            count += 1
        }
        func positions(_ o: JSONObject?, _ fallback: String?) {
            for (id, value) in o ?? [:] {
                guard let v = value as? [Any], let pos = number(v, 0), pos > 0 else { continue }
                let at = Date(timeIntervalSince1970: (number(v, 2) ?? 0) / 1000)
                let to = owner((v.count > 3 ? v[3] as? String : nil).flatMap { $0.isEmpty ? nil : $0 } ?? fallback)
                all[to, default: LibraryData()].positions[ids[id] ?? id] = PlaybackPosition(position: pos / 1000, duration: max(0, number(v, 1) ?? 0) / 1000, updated: at)
                count += 1
            }
        }
        func watched(_ list: [Any]?, _ src: String?) {
            for case let id as String in list ?? [] where !id.isEmpty { all[owner(src), default: LibraryData()].watched.append(ids[id] ?? id) }
        }
        positions(root.obj("positions"), nil)
        watched(root.arr("watched"), root.str("source"))
        for (src, value) in root.obj("others") ?? [:] {
            guard let o = value as? JSONObject else { continue }
            positions(o.obj("positions"), src)
            watched(o.arr("watched"), src)
        }

        var out = Content()
        out.count = count
        out.library = all.removeValue(forKey: mark) ?? LibraryData()
        out.others = all
        let settings = root.obj("settings") ?? [:]
        out.tracks = Tracks(audio: Languages.key(settings.str("audio_lang")),
                            subtitles: settings.flag("subs_off") ? TrackMemory.off : Languages.key(settings.str("sub_lang")))
        if let c = settings.obj("channel_choices"), owner(root.str("source")) == mark {
            func list(_ k: String) -> [String] { (c.arr(k) ?? []).compactMap { $0 as? String } }
            out.library.choices.countries = Set(list("countries"))
            let byName = Dictionary(live.map { ($0.rawName, $0.id) }, uniquingKeysWith: { a, _ in a })
            let orders = ["live": list("order_live").compactMap { byName[$0] },
                          "vod": list("order_vod").map { $0.hasPrefix("vod:") ? String($0.dropFirst(4)) : $0 },
                          "series": list("order_ser").map { $0.hasPrefix("ser:") ? String($0.dropFirst(4)) : $0 }]
            out.library.choices.order = orders.filter { !$0.value.isEmpty }
        }
        return out
    }

    private static func number(_ v: [Any], _ i: Int) -> Double? { i < v.count ? (v[i] as? NSNumber)?.doubleValue : nil }

    private static func kindOf(_ id: String, url: String?, name: String) -> ContentKind {
        for (prefix, kind) in [("live:", ContentKind.live), ("vod:", .movie), ("ep:", .episode), ("ser:", .series), ("m3us:", .series)] where id.hasPrefix(prefix) {
            return kind
        }
        guard let url else { return .other }
        switch M3U.kind(of: M3UEntry(name: name, url: url, logo: nil, group: "", tvgId: nil, num: 0, userAgent: nil)) {
        case .live: return .live
        case .movie: return .movie
        case .episode: return .episode
        }
    }

    // ───────────────────────────── Ce qui peut sortir de l'appareil ─────────────────────────────

    private static let secrets: Set<String> = [
        "token", "auth", "auth_key", "authkey", "auth_token", "authtoken", "access_token", "play_token", "sign", "signature", "wmsauthsign",
        "hdnts", "hdnea", "expires", "expiry", "username", "password", "user", "pass", "key", "apikey", "api_key", "mac", "sid", "session",
        "sessionid", "hash", "secret", "login", "email", "st", "policy",
    ]

    /// L'adresse porte un compte ou un jeton connu (« moi:code@hôte », « ?token=… », « /live/moi/code/123 »).
    static func carriesAccount(_ url: String) -> Bool {
        let parts = url.split(separator: "?", maxSplits: 1).first.map { $0.split(separator: "/", omittingEmptySubsequences: false).map(String.init) } ?? []
        // …/moi/code/123.ts, …/live/moi/code/123.ts, …/timeshift/moi/code/60/2026-…/123.ts
        if let last = parts.last, let head = last.split(separator: ".").first, !head.isEmpty, head.allSatisfy(\.isASCIIDigit),
           parts.count == 6 || parts.contains(where: { ["live", "movie", "series", "timeshift"].contains($0) }) { return true }
        if let r = url.range(of: "://") {
            let host = url[r.upperBound...].prefix { $0 != "/" && $0 != "?" }
            if let at = host.lastIndex(of: "@"), host[..<at].contains(where: { $0 != ":" }) { return true }
        }
        guard let q = url.firstIndex(of: "?") else { return false }
        return url[url.index(after: q)...].prefix { $0 != "#" }.split(separator: "&").contains { p in
            let pair = p.split(separator: "=", maxSplits: 1)
            guard pair.count == 2, !pair[1].isEmpty else { return false }
            let name = String(pair[0])
            return secrets.contains((name.removingPercentEncoding ?? name).trimmingCharacters(in: .whitespaces).lowercased())
        }
    }

    /// Ni compte ni jeton, même sous un nom inconnu (« ?k=… ») ou dans le chemin (« /play/8f3a…/tf1 »). Dans le doute, non.
    static func isShareable(_ url: String) -> Bool {
        guard !carriesAccount(url), !url.contains("?"), let r = url.range(of: "://") else { return false }
        return !url[r.upperBound...].split(separator: "/").dropFirst().contains { part in
            part.count >= 16 && !part.contains(".") && part.contains(where: \.isNumber) && part.contains(where: \.isLetter)
        }
    }
}
