import Foundation

/**
 Langue de l'app : français, anglais ou portugais du Brésil. Demandée au premier lancement (`LanguageView`), modifiable
 dans les réglages. Tant qu'aucun choix n'est fait : celle de l'appareil (la première de ses langues qui est le français,
 l'anglais ou le portugais, du Brésil ou d'ailleurs ; l'anglais pour toutes les autres).
 */
enum Lang {
    private static let key = "appLanguage"

    /// Langue choisie, ou nil tant que l'écran de choix n'a pas été validé. Les essais sur simulateur
    /// l'imposent avec « -FluxTVLang en » (argument de lancement : rien n'est enregistré).
    static var chosen: Tr.Language? {
        let d = UserDefaults.standard
        return (d.string(forKey: "FluxTVLang") ?? d.string(forKey: key)).flatMap(Tr.Language.init)
    }

    /// Langue proposée d'office, d'après les langues réglées sur l'appareil.
    static var device: Tr.Language {
        Locale.preferredLanguages.lazy.compactMap { Tr.Language(rawValue: $0.prefix(2).lowercased()) }.first ?? .en
    }

    /// Nom de la langue, toujours écrit dans cette langue (comme dans tous les sélecteurs).
    static func name(_ language: Tr.Language) -> String {
        switch language {
        case .fr: return "Français"
        case .en: return "English"
        case .pt: return "Português (Brasil)"
        }
    }

    /// Au démarrage : la langue choisie (ou celle de l'appareil) s'applique aux textes et aux dates.
    static func apply() { use(chosen ?? device) }

    /// Mémorise le choix. Les éléments fournis par le système (clavier, boutons standard) suivent au
    /// prochain lancement.
    static func save(_ language: Tr.Language) {
        let d = UserDefaults.standard
        d.set(language.rawValue, forKey: key)
        d.set([language == .pt ? "pt-BR" : language.rawValue], forKey: "AppleLanguages")
        use(language)
    }

    private static func use(_ language: Tr.Language) {
        Tr.language = language
        // En anglais, l'heure suit l'horloge réglée sur l'appareil (« 8:05 PM » ou « 20:05 »)
        let pattern = DateFormatter.dateFormat(fromTemplate: "j", options: 0, locale: .current) ?? ""
        Tr.clock24 = !pattern.contains("a")
    }
}
