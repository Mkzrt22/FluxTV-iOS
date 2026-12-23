import Foundation

/**
 Langue des textes affichés : français, anglais ou portugais du Brésil. Réglée au démarrage par l'app (choix du premier
 lancement, modifiable dans les réglages) et par les tests. Le français et l'anglais sont côte à côte dans le code,
 `T("Réglages", "Settings")` ; le portugais est rangé à part, sous le texte français (voir `Portugues`), sauf pour un texte
 construit avec un nom ou un nombre : `T("Saison \\(n)", "Season \\(n)", "Temporada \\(n)")`.
 */
public enum Tr {
    public enum Language: String, CaseIterable, Sendable { case fr, en, pt }

    public static var language = Language.fr
    /// Horloge sur 24 heures (en anglais, l'appareil peut préférer « 8:05 PM »).
    public static var clock24 = true
    /// Dates et nombres : français de France, anglais des États-Unis ou portugais du Brésil.
    public static var locale: Locale {
        switch language {
        case .fr: return Locale(identifier: "fr_FR")
        case .en: return Locale(identifier: "en_US")
        case .pt: return Locale(identifier: "pt_BR")
        }
    }

    /// « 3 mars 2027 », « March 3, 2027 », « 3 de março de 2027 ».
    public static func date(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = locale
        f.dateStyle = .long
        f.timeStyle = .none
        return f.string(from: date)
    }
}

/// Texte dans la langue de l'app.
public func T(_ fr: String, _ en: String) -> String {
    switch Tr.language {
    case .fr: return fr
    case .en: return en
    case .pt: return Portugues.table[fr] ?? en
    }
}

/// Texte construit (nom, nombre, date…) ou très long : les trois versions côte à côte.
public func T(_ fr: String, _ en: String, _ pt: String) -> String {
    switch Tr.language {
    case .fr: return fr
    case .en: return en
    case .pt: return pt
    }
}
