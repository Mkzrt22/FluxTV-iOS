import Foundation

/**
 Replay (« catchup », « timeshift ») : revoir un programme passé, ou reprendre depuis le début celui qui est en cours.

 Playlist M3U : l'adresse est fabriquée d'après ce qu'annonce la playlist (attributs « catchup », « catchup-source »,
 « catchup-days », « tvg-rec », ou ceux de l'en-tête). Types gérés : « default » (gabarit complet), « append » (gabarit collé à
 l'adresse du direct), « shift » (?utc=…&lutc=…), « flussonic ». Compte Xtream : adresse « /timeshift/ » du serveur.
 */
enum Catchup {
    /// Jours de replay quand la playlist annonce un type sans durée.
    static let defaultDays = 5
    static let maxDays = 7
    /// Certains serveurs refusent un replay plus long (« programme » de 30 h dans le guide).
    static let maxMinutes = 6 * 60

    /// Gabarit d'une chaîne de playlist.
    struct Template: Hashable, Sendable {
        let type: String
        var source: String?
    }

    // ───────────────────────────── Ce qu'annonce la source ─────────────────────────────

    /**
     Type et gabarit retenus, ou nil si le replay ne peut pas se construire : « catchup="none" », « append » ou « default » sans
     gabarit, type inconnu sans gabarit. Un type inconnu avec un gabarit se lit comme « default ».
     */
    static func template(type rawType: String?, source rawSource: String?) -> Template? {
        let raw = (rawType ?? "").trimmingCharacters(in: .whitespaces).lowercased()
        if ["none", "off", "disabled", "0", "false", "vod"].contains(raw) { return nil }
        let source = rawSource.map { $0.trimmingCharacters(in: .whitespaces) }.flatMap { $0.isEmpty ? nil : $0 }
        switch raw {
        case "append": return source.map { Template(type: "append", source: $0) }
        case "shift", "timeshift": return Template(type: "shift")
        case "flussonic", "fs", "flussonic-archive": return Template(type: "flussonic")
        case "flussonic-hls", "flussonic-ts": return Template(type: raw)
        default: return source.map { Template(type: "default", source: $0) }
        }
    }

    /// « 3 » → 3, « 30 » → 7 ; nil si le texte n'est pas un nombre de jours.
    static func days(_ raw: String?) -> Int? {
        guard let n = raw.flatMap({ Int($0.trimmingCharacters(in: .whitespaces)) }), n >= 0 else { return nil }
        return min(n, maxDays)
    }

    /**
     Ce programme peut-il être revu ? Fini : dans les jours gardés par la chaîne, sauf si le serveur dit ne pas l'avoir. En cours :
     « depuis le début » (le serveur ne marque « gardé » que ce qui est fini).
     */
    static func canReplay(_ channel: LiveChannel, _ p: Programme, now: Date = Date()) -> Bool {
        guard channel.hasReplay, p.start < now, p.stop > p.start,
              p.start >= now.addingTimeInterval(-Double(min(channel.archiveDays, maxDays)) * 86_400) else { return false }
        return !(p.isPast(now) && p.hasArchive == false)
    }

    // ───────────────────────────── Adresses ─────────────────────────────

    /// Minutes à demander, de la minute du début (l'adresse ne porte pas les secondes) à la fin, minute entamée comprise.
    static func minutes(from start: Date, to stop: Date) -> Int {
        let first = (start.timeIntervalSince1970 / 60).rounded(.down), last = (stop.timeIntervalSince1970 / 60).rounded(.up)
        return min(max(Int(last - first), 1), maxMinutes)
    }

    /// Adresse du replay d'une chaîne de playlist, à partir de celle du direct ; nil si le gabarit ne le permet pas.
    static func url(live: String, _ template: Template, start: Date, stop: Date, now: Date = Date()) -> String? {
        let s = seconds(start), e = seconds(stop), n = seconds(now)
        switch template.type {
        case "shift": return join(live, "utc=\(s)&lutc=\(n)")
        case "append": return template.source.map { join(live, expand($0, start: start, stop: stop, now: now)) }
        case "default":
            return template.source.map {
                let built = expand($0, start: start, stop: stop, now: now)
                return hasScheme(built) ? built : join(live, built)          // sans adresse complète : collé au direct
            }
        default: return flussonic(live, template.type, start: s, duration: max(1, e - s))
        }
    }

    private static func seconds(_ d: Date) -> Int { Int(d.timeIntervalSince1970.rounded(.down)) }

    private static func hasScheme<S: StringProtocol>(_ s: S) -> Bool {
        guard let r = s.range(of: "://"), let first = s.first, first.isLetter else { return false }
        return s[..<r.lowerBound].allSatisfy { $0.isLetter || $0.isNumber || "+.-".contains($0) }
    }

    /// Colle un complément à une adresse : « ?… » ou « &… » selon qu'elle a déjà des paramètres.
    static func join(_ base: String, _ extra: String) -> String {
        if extra.isEmpty { return base }
        guard extra.hasPrefix("?") || extra.hasPrefix("&") || (!extra.contains("/") && extra.contains("=")) else { return base + extra }
        let link = base.contains("?") ? (base.hasSuffix("?") || base.hasSuffix("&") ? "" : "&") : "?"
        return base + link + String(extra.drop { $0 == "?" || $0 == "&" })
    }

    /// Flussonic : …/index.m3u8 → …/archive-début-durée.m3u8 ; …/mpegts → …/archive-début-durée.ts. Les paramètres sont gardés.
    private static func flussonic(_ live: String, _ type: String, start: Int, duration: Int) -> String? {
        let cut = live.firstIndex(of: "?") ?? live.endIndex
        let path = String(live[..<cut])
        guard hasScheme(path), let slash = path.lastIndex(of: "/") else { return nil }
        let file = path[path.index(after: slash)...].lowercased()
        let natural: String
        if file == "mpegts" || file.hasSuffix(".ts") { natural = "ts" } else if file.hasSuffix(".m3u8") { natural = "m3u8" } else { return nil }
        let ext = type == "flussonic-hls" ? "m3u8" : type == "flussonic-ts" ? "ts" : natural
        return "\(path[...slash])archive-\(start)-\(duration).\(ext)\(live[cut...])"
    }

    // ───────────────────────────── Gabarits ─────────────────────────────

    /**
     Remplace les repères d'un gabarit : début ({utc}, {start}, ${start}), fin ({utcend}, {end}), maintenant ({lutc}, {now},
     {timestamp}), {duration} en secondes ({duration:60} : en minutes), {offset} (secondes écoulées depuis le début),
     {Y}{m}{d}{H}{M}{S} (début, heure de l'appareil), {utc:YmdHMS}, ${(b)yyyyMMddHHmmss|UTC}. Un repère inconnu reste tel quel.
     */
    static func expand(_ template: String, start: Date, stop: Date, now: Date, local: TimeZone = .current) -> String {
        let dated = replace(#"\$\{\((b|e|n)\)([^}|]*)(?:\|([^}]*))?\}"#, in: template) { g in
            let f = DateFormatter()
            f.locale = Locale(identifier: "en_US_POSIX")
            f.timeZone = g[3].isEmpty ? utc : TimeZone(identifier: g[3]) ?? utc
            f.dateFormat = g[2]
            return f.string(from: g[1] == "b" ? start : g[1] == "e" ? stop : now)
        }
        let s = seconds(start), e = seconds(stop), n = seconds(now)
        return replace(#"\$?\{([A-Za-z]+)(?::([^}]*))?\}"#, in: dated) { g in
            let arg = g[2]
            func number(_ v: Int) -> String? { arg.isEmpty ? String(v) : Int(arg).flatMap { $0 > 0 ? String(v / $0) : nil } }
            func moment(_ d: Date) -> String { arg.isEmpty ? String(seconds(d)) : kodi(arg, d, utc) }
            switch g[1] {
            case "utc", "start": return moment(start)
            case "utcend", "end": return moment(stop)
            case "lutc", "now", "timestamp": return moment(now)
            case "duration": return number(max(0, e - s))
            case "offset": return number(max(0, n - s))
            case "Y", "y", "m", "d", "H", "M", "S": return arg.isEmpty ? kodi(g[1], start, local) : nil
            default: return nil
            }
        }
    }

    private static let utc = TimeZone(secondsFromGMT: 0)!

    /// Y année, y (2 chiffres), m mois, d jour, H heure, M minute, S seconde ; le reste est gardé.
    private static func kodi(_ format: String, _ date: Date, _ zone: TimeZone) -> String {
        var cal = Calendar(identifier: .gregorian)
        cal.timeZone = zone
        let c = cal.dateComponents([.year, .month, .day, .hour, .minute, .second], from: date)
        func two(_ v: Int?) -> String { let v = v ?? 0; return v < 10 ? "0\(v)" : String(v) }
        return format.map { ch -> String in
            switch ch {
            case "Y": return String(c.year ?? 0)
            case "y": return two((c.year ?? 0) % 100)
            case "m": return two(c.month)
            case "d": return two(c.day)
            case "H": return two(c.hour)
            case "M": return two(c.minute)
            case "S": return two(c.second)
            default: return String(ch)
            }
        }.joined()
    }

    /// Remplace chaque passage trouvé ; `value` reçoit ses groupes (« » si absent) et rend nil pour le laisser tel quel.
    private static func replace(_ pattern: String, in s: String, _ value: ([String]) -> String?) -> String {
        guard let regex = try? NSRegularExpression(pattern: pattern) else { return s }
        let ns = s as NSString
        var out = "", at = 0
        for m in regex.matches(in: s, range: NSRange(location: 0, length: ns.length)) {
            out += ns.substring(with: NSRange(location: at, length: m.range.location - at))
            let groups = (0..<m.numberOfRanges).map { m.range(at: $0).location == NSNotFound ? "" : ns.substring(with: m.range(at: $0)) }
            out += value(groups) ?? groups[0]
            at = m.range.location + m.range.length
        }
        return out + ns.substring(from: at)
    }
}
