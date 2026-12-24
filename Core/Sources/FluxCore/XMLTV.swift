import Foundation
#if canImport(FoundationXML)
import FoundationXML
#endif
#if canImport(Compression)
import Compression
#endif

/**
 Guide TV au format XMLTV (playlists M3U), lu au fil de l'eau : un guide complet pèse vite des centaines de Mo et ne doit jamais
 passer en entier par la mémoire. On ne garde que les chaînes de la playlist, une fenêtre utile et des résumés courts.
 */
enum XMLTV {
    /// Longueur maximale d'un résumé.
    static let descriptionMax = 400
    /// Guide gardé autour de maintenant ; plus loin dans le passé pour les chaînes qui ont le replay.
    static let before: TimeInterval = 3 * 3600
    static let after: TimeInterval = 36 * 3600

    /// Chaînes cherchées dans le guide.
    struct Wanted: Sendable {
        /// Clé d'identifiant (`key`) → passé à garder, en secondes.
        var ids: [String: TimeInterval] = [:]
        /// Clé de nom (`nameKey`) → passé à garder : chaînes sans identifiant, ou dont le guide n'a pas l'identifiant.
        var names: [String: TimeInterval] = [:]

        init(_ channels: [LiveChannel] = []) {
            for ch in channels {
                let past = max(XMLTV.before, ch.hasReplay ? Double(min(ch.archiveDays, Catchup.maxDays)) * 86_400 : 0)
                if let id = ch.tvgId.map(XMLTV.key), !id.isEmpty { ids[id] = max(ids[id] ?? 0, past) }
                let name = XMLTV.nameKey(ch.rawName)
                if !name.isEmpty { names[name] = max(names[name] ?? 0, past) }
            }
        }

        init(ids: Set<String>) { for id in ids { self.ids[XMLTV.key(id)] = XMLTV.before } }

        var isEmpty: Bool { ids.isEmpty && names.isEmpty }
        /// Change quand les chaînes changent : un guide rangé pour d'autres chaînes est refait.
        var signature: String {
            Hash.short((ids.map { "\($0.key)=\(Int($0.value))" } + names.map { "\($0.key)=\(Int($0.value))" }).sorted().joined(separator: "\n"), length: 16)
        }
    }

    /**
     Identifiant de chaîne tel qu'il est comparé : « TF1.fr » dans la playlist et « tf1.fr » dans
     le guide désignent la même chaîne. Sans cela, le guide restait vide pour ces chaînes.
     */
    static func key(_ id: String) -> String { id.trimmingCharacters(in: .whitespaces).lowercased() }

    /**
     Clé d'une chaîne d'après son nom : « FR| TF1 FHD » dans la playlist et « TF1 HD » dans le guide désignent la même chaîne ;
     « Canal » et « Canal+ » non. Vide si le nom ne dit rien ; ne ressemble jamais à un identifiant.
     */
    static func nameKey(_ name: String) -> String {
        let letters = TextTools.fold(TextTools.cleanChannel(name).name).filter { $0.isLetter || $0.isNumber || $0 == "+" }
        return letters.isEmpty ? "" : "\u{1}" + letters
    }

    static func parse(_ data: Data, wanted: Set<String>, now: Date = Date()) -> [String: [Programme]] {
        parse(data, Wanted(ids: wanted), now: now)
    }

    /// Le résultat est indexé par `key` (identifiant) et par `nameKey` (nom).
    static func parse(_ data: Data, _ wanted: Wanted, now: Date = Date()) -> [String: [Programme]] {
        let body = Gzip.isGzip(data) ? (Gzip.decompress(data) ?? Data()) : data
        return run(XMLParser(data: body), wanted, now)
    }

    /// Fichier lu au fur et à mesure, décompressé d'abord s'il le faut (dans un fichier voisin).
    static func parse(file: URL, _ wanted: Wanted, now: Date = Date()) -> [String: [Programme]] {
        var source = file
        if Gzip.isGzip(file: file) {
            source = file.appendingPathExtension("xml")
            guard Gzip.decompress(file: file, to: source) else {
                try? FileManager.default.removeItem(at: source)
                return [:]
            }
        }
        defer { if source != file { try? FileManager.default.removeItem(at: source) } }
        guard let stream = InputStream(url: source) else { return [:] }
        return run(XMLParser(stream: stream), wanted, now)
    }

    private static func run(_ parser: XMLParser, _ wanted: Wanted, _ now: Date) -> [String: [Programme]] {
        let collector = Collector(wanted, now)
        parser.delegate = collector
        parser.shouldProcessNamespaces = false
        parser.shouldResolveExternalEntities = false
        _ = parser.parse()                                      // guide tronqué ou mal formé : on garde ce qui a été lu
        return collector.finish()
    }

    /// Texte coupé à un espace si possible, suivi de « … ».
    static func clip(_ s: String, _ max: Int) -> String {
        guard s.count > max else { return s }
        let head = s.prefix(max - 1)
        let cut = head.lastIndex(of: " ").map { head[..<$0] } ?? head
        let kept = cut.count < max / 2 ? head : cut
        return kept.trimmingCharacters(in: CharacterSet(charactersIn: " ,;:-–")) + "…"
    }

    /// « 20261002203000 +0200 » (ou sans décalage : heure UTC). Calcul direct : un guide en contient des centaines de milliers.
    static func date(_ raw: String?) -> Date? {
        guard let raw else { return nil }
        let u = Array(raw.utf8)
        var i = 0
        while i < u.count, u[i] == 0x20 || u[i] == 0x09 { i += 1 }
        var digits: [Int] = []
        while i < u.count, u[i] >= 0x30, u[i] <= 0x39, digits.count < 14 { digits.append(Int(u[i] - 0x30)); i += 1 }
        guard digits.count >= 12 else { return nil }
        func num(_ at: Int, _ length: Int) -> Int { digits[at..<(at + length)].reduce(0) { $0 * 10 + $1 } }
        let year = num(0, 4), month = num(4, 2), day = num(6, 2), hour = num(8, 2), minute = num(10, 2)
        let second = digits.count >= 14 ? num(12, 2) : 0
        guard (1...12).contains(month), (1...31).contains(day), hour < 25, minute < 60, second < 61 else { return nil }
        while i < u.count, u[i] == 0x20 || (u[i] >= 0x30 && u[i] <= 0x39) { i += 1 }
        var offset = 0
        if i + 4 < u.count, u[i] == 0x2B || u[i] == 0x2D {
            let sign = u[i] == 0x2D ? -1 : 1
            var o: [Int] = []
            for c in u[(i + 1)...] where c >= 0x30 && c <= 0x39 && o.count < 4 { o.append(Int(c - 0x30)) }
            if o.count == 4 { offset = sign * ((o[0] * 10 + o[1]) * 3600 + (o[2] * 10 + o[3]) * 60) }
        }
        // Jours depuis 1970 (calendrier grégorien)
        let y = month <= 2 ? year - 1 : year, era = y / 400, yoe = y - era * 400
        let doy = (153 * (month + (month > 2 ? -3 : 9)) + 2) / 5 + day - 1
        let days = era * 146_097 + yoe * 365 + yoe / 4 - yoe / 100 + doy - 719_468
        return Date(timeIntervalSince1970: TimeInterval(days * 86_400 + hour * 3600 + minute * 60 + second - offset))
    }

    private final class Collector: NSObject, XMLParserDelegate {
        private struct Pending { let start: Date; let stop: Date?; let title: String; let desc: String? }

        private let wanted: Wanted
        private let now: Date
        private let to: Date
        private var pending: [String: [Pending]] = [:]
        /// Chaînes du guide choisies par leur nom : identifiant → clés de nom. La première déclarée sous un nom le garde.
        private var named: [String: [String]] = [:]
        private var taken = Set<String>()
        private var declared: String?
        private var titles: [String: String] = [:]

        private var channel = ""
        private var start: Date?
        private var stop: Date?
        private var keep = false
        private var title: String?
        private var desc: String?
        /// Texte de l'élément en cours, s'il nous intéresse.
        private var text: String?

        init(_ wanted: Wanted, _ now: Date) {
            self.wanted = wanted
            self.now = now
            to = now.addingTimeInterval(XMLTV.after)
        }

        private func past(_ id: String) -> TimeInterval? {
            let named = (self.named[id] ?? []).compactMap { wanted.names[$0] }.max()
            guard let own = wanted.ids[id] else { return named }
            return max(own, named ?? 0)
        }

        func parser(_ parser: XMLParser, didStartElement name: String, namespaceURI: String?, qualifiedName: String?,
                    attributes a: [String: String] = [:]) {
            text = nil
            switch name {
            case "programme":
                keep = false
                title = nil; desc = nil
                guard let id = a["channel"].map(XMLTV.key), let past = past(id), let s = XMLTV.date(a["start"]) else { return }
                let e = XMLTV.date(a["stop"])
                let from = now.addingTimeInterval(-past)
                // Sans « stop » (facultatif), la fin est le début du suivant : on lit un peu plus large pour la connaître
                keep = e.map { $0 > s && $0 >= from && s <= to }
                    ?? (s >= from.addingTimeInterval(-6 * 3600) && s <= to.addingTimeInterval(6 * 3600))
                channel = id; start = s; stop = e
            case "title": if keep, title == nil { text = "" }         // plusieurs <title lang="…"> : on garde le premier
            case "desc": if keep, desc == nil { text = "" }
            case "channel": declared = a["id"].map(XMLTV.key)
            case "display-name": if declared != nil, !wanted.names.isEmpty { text = "" }
            default: break
            }
        }

        func parser(_ parser: XMLParser, foundCharacters string: String) { text?.append(string) }
        func parser(_ parser: XMLParser, foundCDATA block: Data) { text?.append(String(decoding: block, as: UTF8.self)) }

        func parser(_ parser: XMLParser, didEndElement name: String, namespaceURI: String?, qualifiedName: String?) {
            defer { text = nil }
            let found = text?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            switch name {
            case "title": if text != nil { title = found }
            case "desc": if text != nil { desc = found }
            case "display-name":
                guard text != nil, let id = declared, !id.isEmpty else { return }
                let key = XMLTV.nameKey(found)
                if !key.isEmpty, wanted.names[key] != nil, taken.insert(key).inserted { named[id, default: []].append(key) }
            case "channel": declared = nil
            case "programme":
                guard keep, let s = start, var t = title, !t.isEmpty else { return }
                keep = false
                // Une seule copie des titres répétés (« Journal », « Météo »…)
                if let known = titles[t] { t = known } else if titles.count < 50_000 { titles[t] = t }
                pending[channel, default: []].append(Pending(start: s, stop: stop, title: t, desc: desc.flatMap { $0.isEmpty ? nil : XMLTV.clip($0, XMLTV.descriptionMax) }))
            default: break
            }
        }

        func finish() -> [String: [Programme]] {
            var out: [String: [Programme]] = [:]
            for (id, raw) in pending {
                let list = raw.sorted { $0.start < $1.start }, from = now.addingTimeInterval(-(past(id) ?? XMLTV.before))
                var programmes: [Programme] = []
                programmes.reserveCapacity(list.count)
                for (i, p) in list.enumerated() {
                    var end = p.stop ?? list[(i + 1)...].first { $0.start > p.start }?.start ?? p.start.addingTimeInterval(3600)
                    // Dernier programme connu, ou suivant trop lointain : une heure
                    if p.stop == nil, end.timeIntervalSince(p.start) > 86_400 { end = p.start.addingTimeInterval(3600) }
                    guard end > p.start, end >= from, p.start <= to, programmes.last?.start != p.start else { continue }
                    programmes.append(Programme(start: p.start, stop: end, title: p.title, desc: p.desc))
                }
                guard !programmes.isEmpty else { continue }
                if wanted.ids[id] != nil { out[id] = programmes }
                for name in named[id] ?? [] { out[name] = programmes }
            }
            pending = [:]
            return out
        }
    }
}

extension Gzip {
    static func isGzip(file: URL) -> Bool {
        guard let handle = try? FileHandle(forReadingFrom: file) else { return false }
        defer { try? handle.close() }
        return isGzip((try? handle.read(upToCount: 18)) ?? Data())
    }

    /// Décompresse un fichier dans un autre, par morceaux. False si le format n'est pas pris en charge ou si le fichier est abîmé.
    static func decompress(file: URL, to target: URL) -> Bool {
        #if canImport(Compression)
        guard let input = try? FileHandle(forReadingFrom: file), let size = try? input.seekToEnd(), size > 18 else { return false }
        defer { try? input.close() }
        FileManager.default.createFile(atPath: target.path, contents: nil)
        guard let output = try? FileHandle(forWritingTo: target) else { return false }
        defer { try? output.close() }
        do {
            try input.seek(toOffset: 0)
            guard let head = try input.read(upToCount: 64 * 1024), let start = bodyOffset(head) else { return false }
            try input.seek(toOffset: UInt64(start))
            let filter = try OutputFilter(.decompress, using: .zlib, bufferCapacity: 256 * 1024) { data in
                if let data { try output.write(contentsOf: data) }
            }
            // Sans les 8 derniers octets (somme de contrôle et taille)
            var left = Int(size) - 8 - start
            while left > 0, let chunk = try input.read(upToCount: min(left, 256 * 1024)), !chunk.isEmpty {
                left -= chunk.count
                try filter.write(chunk)
            }
            try filter.finalize()
            return true
        } catch {
            // Fichier coupé en route : ce qui a été décompressé sert
            return ((try? output.offset()) ?? 0) > 0
        }
        #else
        return false
        #endif
    }

    /// Fin de l'en-tête gzip : début des données compressées.
    static func bodyOffset(_ data: Data) -> Int? {
        guard isGzip(data), data.count > 18 else { return nil }
        let bytes = [UInt8](data.prefix(64 * 1024)), flags = bytes[3]
        var i = 10
        if flags & 0x04 != 0, i + 2 <= bytes.count { i += 2 + (Int(bytes[i]) | (Int(bytes[i + 1]) << 8)) }  // FEXTRA
        if flags & 0x08 != 0 { while i < bytes.count, bytes[i] != 0 { i += 1 }; i += 1 }                     // FNAME
        if flags & 0x10 != 0 { while i < bytes.count, bytes[i] != 0 { i += 1 }; i += 1 }                     // FCOMMENT
        if flags & 0x02 != 0 { i += 2 }                                                                       // FHCRC
        return i < bytes.count ? i : nil
    }
}

/**
 Guide déjà lu, rangé sur l'appareil : seul l'index reste en mémoire, les programmes d'une chaîne sont relus à la demande.
 Une première ligne décrit le contenu (JSON), puis une ligne par programme : début, fin, titre, résumé.
 */
struct GuideFile: Sendable {
    private struct Header: Codable { var version = 1; var signature: String; var index: [String: [Int]] }

    private let data: Data
    private let body: Int
    private let index: [String: [Int]]

    var isEmpty: Bool { index.isEmpty }
    var channels: Int { index.count }

    static func write(_ guide: [String: [Programme]], signature: String, to url: URL) throws {
        func plain(_ s: String) -> String { s.contains(where: { $0 == "\t" || $0.isNewline }) ? s.split { $0 == "\t" || $0.isNewline }.joined(separator: " ") : s }
        var body = Data(), index: [String: [Int]] = [:]
        for (key, list) in guide {
            let start = body.count
            for p in list {
                body.append(contentsOf: "\(Int(p.start.timeIntervalSince1970))\t\(Int(p.stop.timeIntervalSince1970))\t\(plain(p.title))\t\(plain(p.desc ?? ""))\n".utf8)
            }
            index[key] = [start, body.count - start]
        }
        var file = try JSONEncoder().encode(Header(signature: signature, index: index))
        file.append(0x0A)
        file.append(body)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try file.write(to: url, options: [.atomic])
    }

    /// Nil si le fichier manque, est illisible, ou a été fait pour d'autres chaînes (`signature` nil : peu importe lesquelles).
    init?(_ url: URL, signature: String?) {
        guard let data = try? Data(contentsOf: url, options: .mappedIfSafe), let end = data.firstIndex(of: 0x0A),
              let header = try? JSONDecoder().decode(Header.self, from: data[data.startIndex..<end]),
              header.version == 1, signature == nil || header.signature == signature else { return nil }
        self.data = data
        body = end + 1
        index = header.index
    }

    func programmes(_ key: String) -> [Programme] {
        guard let place = index[key], place.count == 2, place[0] >= 0, place[1] >= 0, body + place[0] + place[1] <= data.endIndex else { return [] }
        let text = String(decoding: data[(body + place[0])..<(body + place[0] + place[1])], as: UTF8.self)
        return text.split(separator: "\n").compactMap { line in
            let f = line.split(separator: "\t", omittingEmptySubsequences: false)
            guard f.count >= 4, let s = Double(f[0]), let e = Double(f[1]) else { return nil }
            return Programme(start: Date(timeIntervalSince1970: s), stop: Date(timeIntervalSince1970: e), title: String(f[2]),
                             desc: f[3].isEmpty ? nil : String(f[3]))
        }
    }
}
