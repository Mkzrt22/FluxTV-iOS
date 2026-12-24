import Foundation

/// Durées, heures et dates lisibles, dans la langue de l'app (voir `Tr`).
enum Format {
    /// « 1 h 58 », « 42 min » ; en anglais « 1h 58 », en portugais « 1h58 ».
    static func duration(_ seconds: Double) -> String {
        let s = Int(max(0, seconds.isFinite ? seconds : 0))
        let h = s / 3600, m = (s % 3600) / 60
        return h > 0 ? String(format: T("%d h %02d", "%dh %02d"), h, m) : "\(m) min"
    }

    /// Bouton de reprise : « Reprendre à 42 min », ou « Reprendre » avant la première minute.
    static func resume(_ seconds: Double) -> String {
        let d = duration(seconds)
        return seconds < 60 ? T("Reprendre", "Resume") : T("Reprendre à \(d)", "Resume at \(d)", "Continuar de \(d)")
    }

    /// Temps restant : « Reste 42 min » ; en anglais « 42 min left » ; en portugais « Faltam 42 min ».
    static func remaining(_ seconds: Double) -> String {
        let d = duration(seconds)
        return T("Reste \(d)", "\(d) left", (d == "1 min" ? "Falta " : "Faltam ") + d)
    }

    /// Nombre et nom accordé : « 1 chaîne », « 2 chaînes » ; en anglais « 1 channel », « 0 channels » ; en portugais
    /// « 1 canal », « 0 canais » (le français garde le singulier pour 0 et 1, l'anglais et le portugais seulement pour 1).
    static func count(_ n: Int, _ frOne: String, _ frMany: String, _ enOne: String, _ enMany: String,
                      _ ptOne: String, _ ptMany: String) -> String {
        "\(n) " + T(n > 1 ? frMany : frOne, n == 1 ? enOne : enMany, n == 1 ? ptOne : ptMany)
    }

    /// Horloge « 1:02:03 » / « 12:34 ».
    static func clock(_ seconds: Double) -> String {
        let s = Int(max(0, seconds.isFinite ? seconds : 0))
        let h = s / 3600, m = (s % 3600) / 60, sec = s % 60
        return h > 0 ? String(format: "%d:%02d:%02d", h, m, sec) : String(format: "%d:%02d", m, sec)
    }

    /// « 20:05 » ; en anglais selon l'horloge de l'appareil : « 8:05 PM » ou « 20:05 ».
    static func hour(_ date: Date) -> String { (Tr.language == .en && !Tr.clock24 ? hour12 : hour24).string(from: date) }

    /// « 20:05 – 21:00 ».
    static func hours(_ p: Programme) -> String { hour(p.start) + " – " + hour(p.stop) }

    /// « jeudi 2 octobre » ; en anglais « Thursday, October 2 » ; en portugais « quinta-feira, 2 de outubro ».
    static func day(_ date: Date) -> String {
        switch Tr.language {
        case .fr: return dayFr.string(from: date)
        case .en: return dayEn.string(from: date)
        case .pt: return dayPt.string(from: date)
        }
    }

    /// « Aujourd’hui », « Demain », « Hier », sinon « Jeudi 2 octobre ».
    static func dayTitle(_ date: Date, now: Date = Date()) -> String {
        let cal = Calendar.current
        switch cal.dateComponents([.day], from: cal.startOfDay(for: now), to: cal.startOfDay(for: date)).day {
        case 0: return T("Aujourd’hui", "Today")
        case 1: return T("Demain", "Tomorrow")
        case -1: return T("Hier", "Yesterday")
        default: return day(date).prefix(1).uppercased() + day(date).dropFirst()
        }
    }

    private static let hour24 = formatter("en_US_POSIX", "HH:mm")
    private static let hour12 = formatter("en_US", "h:mm a")
    private static let dayFr = formatter("fr_FR", "EEEE d MMMM")
    private static let dayEn = formatter("en_US", "EEEE, MMMM d")
    private static let dayPt = formatter("pt_BR", "EEEE, d 'de' MMMM")

    private static func formatter(_ locale: String, _ format: String) -> DateFormatter {
        let f = DateFormatter()
        f.locale = Locale(identifier: locale)
        f.dateFormat = format
        return f
    }
}
