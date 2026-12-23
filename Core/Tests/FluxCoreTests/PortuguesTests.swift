import XCTest
@testable import FluxCore

/// Chaque phrase de l'app a sa traduction portugaise, et chaque traduction sert : ces tests relisent tout le code.
final class PortuguesTests: XCTestCase {
    private struct Call { let place: String; let args: [String] }

    private static let root = (0..<4).reduce(URL(fileURLWithPath: #filePath)) { url, _ in url.deletingLastPathComponent() }

    private static func swiftFiles() -> [URL] {
        ["App", "Core/Sources"].flatMap { folder -> [URL] in
            let all = FileManager.default.enumerator(at: root.appendingPathComponent(folder), includingPropertiesForKeys: nil)
            return (all?.allObjects as? [URL] ?? []).filter { $0.pathExtension == "swift" }
        }
    }

    /// Tous les appels de `T(…)`, avec chaque argument tel qu'il est écrit.
    private static func calls() throws -> [Call] {
        try swiftFiles().flatMap { url -> [Call] in
            let code = Code(try Data(contentsOf: url))
            return code.calls().map { Call(place: "\(url.lastPathComponent):\($0.line)", args: $0.args) }
        }
    }

    func testEveryTextIsTranslated() throws {
        let calls = try Self.calls()
        try XCTSkipIf(calls.count < 100, "code de l'app absent")
        var used = Set<String>()
        for call in calls {
            guard call.args.count == 2 else {
                XCTAssertEqual(call.args.count, 3, "\(call.place) : \(call.args)")
                continue
            }
            guard let fr = Code.plainText(call.args[0]) else {
                XCTFail("\(call.place) : texte construit ou sur plusieurs lignes, donne aussi le portugais : \(call.args[0].prefix(60))")
                continue
            }
            used.insert(fr)
            XCTAssertNotNil(Portugues.table[fr], "\(call.place) : pas de portugais pour « \(fr) »")
        }
        for fr in Portugues.table.keys where !used.contains(fr) { XCTFail("traduction qui ne sert plus : « \(fr) »") }
    }

    func testTypography() throws {
        for call in try Self.calls() {
            for (n, arg) in call.args.enumerated() {
                let text = Code.words(arg)
                XCTAssertNil(text.range(of: "\\p{L}'\\p{L}", options: .regularExpression), "\(call.place) : apostrophe droite dans \(arg.prefix(80))")
                if n == 0 {
                    XCTAssertNil(text.range(of: "\\S [:;!?»](\\s|$)|« ", options: .regularExpression), "\(call.place) : espace insécable oubliée dans \(arg.prefix(80))")
                } else {
                    XCTAssertNil(text.range(of: "[ \u{A0}][:;!?](\\s|$)|[«»]", options: .regularExpression), "\(call.place) : ponctuation à la française dans \(arg.prefix(80))")
                }
            }
        }
        for (fr, pt) in Portugues.table {
            XCTAssertNil(pt.range(of: "\\p{L}'\\p{L}|[ \u{A0}][:;!?](\\s|$)|[«»]|\\b[Tt]eus?\\b|\\b[Tt]uas?\\b", options: .regularExpression), pt)
            XCTAssertEqual(fr.hasSuffix(" "), pt.hasSuffix(" "), "espace de fin : « \(fr) »")
            XCTAssertEqual(fr.components(separatedBy: "%").count, pt.components(separatedBy: "%").count, fr)
        }
    }

    /// Aucun texte écrit directement dans un écran, sans passer par `T(…)`.
    func testNoTextOutsideTranslation() throws {
        let allowed: Set<String> = ["FluxTV"]
        let pattern = try NSRegularExpression(pattern: #"\b(Text|Label|Button|TextField|SecureField|Toggle|Eyebrow\(text:|navigationTitle)\(?"((?:[^"\\]|\\.)*)""#)
        for url in Self.swiftFiles() {
            let s = try String(contentsOf: url, encoding: .utf8)
            for m in pattern.matches(in: s, range: NSRange(s.startIndex..., in: s)) {
                let text = String(s[Range(m.range(at: 2), in: s)!])
                let words = Code.words("\"\(text)\"")
                if words.range(of: "\\p{L}{3}", options: .regularExpression) != nil && !allowed.contains(text) {
                    XCTFail("\(url.lastPathComponent) : texte sans traduction « \(text) »")
                }
            }
        }
    }

    func testFormats() {
        defer { Tr.language = .fr }
        let noon = Calendar.current.date(from: DateComponents(year: 2027, month: 3, day: 4, hour: 20, minute: 5))!
        Tr.language = .pt
        XCTAssertEqual(T("Réglages", "Settings"), "Configurações")
        XCTAssertEqual(T("phrase absente", "missing sentence"), "missing sentence")
        XCTAssertEqual(Format.duration(7080), "1h58")
        XCTAssertEqual(Format.resume(2520), "Continuar de 42 min")
        XCTAssertEqual(Format.resume(20), "Continuar")
        XCTAssertEqual(Format.remaining(60), "Falta 1 min")
        XCTAssertEqual(Format.remaining(120), "Faltam 2 min")
        XCTAssertEqual(Format.count(0, "chaîne", "chaînes", "channel", "channels", "canal", "canais"), "0 canais")
        XCTAssertEqual(Format.count(1, "chaîne", "chaînes", "channel", "channels", "canal", "canais"), "1 canal")
        XCTAssertEqual(Format.hour.string(from: noon), "20:05")
        XCTAssertEqual(Format.day.string(from: noon), "quinta-feira, 4 de março")
        XCTAssertEqual(Tr.date(noon), "4 de março de 2027")
        XCTAssertEqual(Demo.channels[2].logo, "asset:DemoLive3Pt")
        XCTAssertEqual(Demo.movies[1].poster, "asset:DemoPosterBbbPt")
        XCTAssertEqual(Demo.channels.map(\.name), ["Tela de teste ao vivo", "Cinema livre", "Animação livre"])
        Tr.language = .en
        XCTAssertEqual(Format.duration(7080), "1h 58")
        XCTAssertEqual(Format.count(1, "chaîne", "chaînes", "channel", "channels", "canal", "canais"), "1 channel")
        Tr.clock24 = false
        XCTAssertEqual(Format.hour.string(from: noon).replacingOccurrences(of: "\u{202F}", with: " "), "8:05 PM")
        Tr.clock24 = true
        Tr.language = .fr
        XCTAssertEqual(Format.duration(7080), "1 h 58")
        XCTAssertEqual(Format.count(0, "chaîne", "chaînes", "channel", "channels", "canal", "canais"), "0 chaîne")
        XCTAssertEqual(Format.day.string(from: noon), "jeudi 4 mars")
    }
}

/// Lecture du code Swift, juste assez pour retrouver les appels de `T(…)` et leurs textes.
private struct Code {
    private let s: [UInt8]
    init(_ data: Data) { s = Array(data) }

    private static func byte(_ c: Character) -> UInt8 { c.asciiValue! }
    private func has(_ text: String, at i: Int) -> Bool {
        let t = Array(text.utf8)
        return i >= 0 && i + t.count <= s.count && Array(s[i..<i + t.count]) == t
    }

    /// Fin (exclue) du texte entre guillemets qui commence en `i`, interpolations comprises.
    private func endOfText(_ i: Int) -> Int {
        let triple = has("\"\"\"", at: i)
        var j = i + (triple ? 3 : 1)
        while j < s.count {
            if s[j] == Self.byte("\\") {
                j += 2
                guard s[j - 1] == Self.byte("(") else { continue }
                var depth = 1
                while depth > 0 && j < s.count {
                    if s[j] == Self.byte("\"") { j = endOfText(j); continue }
                    if s[j] == Self.byte("(") { depth += 1 } else if s[j] == Self.byte(")") { depth -= 1 }
                    j += 1
                }
            } else if triple ? has("\"\"\"", at: j) : s[j] == Self.byte("\"") {
                return j + (triple ? 3 : 1)
            } else { j += 1 }
        }
        return j
    }

    func calls() -> [(line: Int, args: [String])] {
        var out: [(Int, [String])] = []
        var line = 1, lineStart = 0, i = 0
        while i < s.count {
            if s[i] == Self.byte("\n") { line += 1; i += 1; lineStart = i; continue }
            guard has("T(", at: i), i == 0 || !Self.isWord(s[i - 1]) else { i += 1; continue }
            let before = String(decoding: s[lineStart..<i], as: UTF8.self)
            guard !before.contains("//"), !before.hasSuffix("func "), !before.trimmingCharacters(in: .whitespaces).hasPrefix("*"),
                  !before.contains("`") else { i += 2; continue }
            var args: [String] = [], j = i + 2, start = j, depth = 0
            while j < s.count {
                let c = s[j]
                if c == Self.byte("\"") { j = endOfText(j); continue }
                if c == Self.byte("(") || c == Self.byte("[") || c == Self.byte("{") { depth += 1 }
                if (c == Self.byte(",") || c == Self.byte(")")) && depth == 0 {
                    args.append(String(decoding: s[start..<j], as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines))
                    start = j + 1
                    if c == Self.byte(")") { break }
                } else if c == Self.byte(")") || c == Self.byte("]") || c == Self.byte("}") { depth -= 1 }
                j += 1
            }
            // « T(from: decoder) » : un type, pas un texte
            if args.count > 1 { out.append((line, args)) }
            i += 2
        }
        return out
    }

    private static func isWord(_ c: UInt8) -> Bool {
        (c >= 48 && c <= 57) || (c >= 65 && c <= 90) || (c >= 97 && c <= 122) || c == 95 || c == 46 || c >= 128
    }

    /// Texte réel d'un argument écrit d'un seul tenant (« "Réglages" »), ou nil s'il est construit ou sur plusieurs lignes.
    static func plainText(_ arg: String) -> String? {
        guard arg.hasPrefix("\""), !arg.hasPrefix("\"\"\""), !arg.contains("\\("),
              Code(Data(arg.utf8)).endOfText(0) == arg.utf8.count else { return nil }
        return unescaped(String(arg.dropFirst().dropLast()))
    }

    /// Mots d'un argument, sans les morceaux de code qu'il contient.
    static func words(_ arg: String) -> String {
        let code = Code(Data(arg.utf8))
        var out: [UInt8] = [], i = 0
        while i < code.s.count {
            guard code.s[i] == byte("\"") else { i += 1; continue }
            let end = code.endOfText(i)
            var j = i
            while j < end {
                if code.has("\\(", at: j) {
                    out.append(byte("0"))
                    var depth = 1
                    j += 2
                    while depth > 0 && j < end {
                        if code.s[j] == byte("\"") { j = code.endOfText(j); continue }
                        if code.s[j] == byte("(") { depth += 1 } else if code.s[j] == byte(")") { depth -= 1 }
                        j += 1
                    }
                } else { if code.s[j] != byte("\"") { out.append(code.s[j]) }; j += 1 }
            }
            out.append(byte("\n"))
            i = end
        }
        return unescaped(String(decoding: out, as: UTF8.self))
    }

    private static func unescaped(_ raw: String) -> String {
        var out = raw
        while let r = out.range(of: #"\\u\{[0-9A-Fa-f]+\}"#, options: .regularExpression) {
            let code = UInt32(out[r].dropFirst(3).dropLast(), radix: 16).flatMap(Unicode.Scalar.init) ?? " "
            out.replaceSubrange(r, with: String(Character(code)))
        }
        return out.replacingOccurrences(of: "\\n", with: "\n").replacingOccurrences(of: "\\\"", with: "\"").replacingOccurrences(of: "\\\\", with: "\\")
    }
}
