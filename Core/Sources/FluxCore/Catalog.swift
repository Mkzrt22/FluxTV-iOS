import Foundation

// ───────────────────────────── Pays ─────────────────────────────

/// Pays (ou langue, ou région) annoncé par le préfixe d'un nom : « FR| TF1 » → « FR ».
enum Country {
    /// Contenus sans pays précisé.
    static let none = ""
    /// Région « Afrique » (préfixes « AF| », « AFR| »).
    static let africa = "AFR"

    /// Chaîne : préfixe de son nom, sinon de sa catégorie.
    static func of(channel: LiveChannel, category: String) -> String { TextTools.country(channel.rawName) ?? category }
    /// Catégorie : « UK| MOVIES » → « GB ».
    static func of(_ category: Category) -> String { TextTools.country(category.rawName) ?? none }

    /// « France », « Anglais », « Afrique », « Sans pays précisé », dans la langue de l'app.
    static func name(_ code: String) -> String {
        switch code {
        case none: return T("Sans pays précisé", "No country given")
        case africa: return T("Afrique", "Africa")
        default:
            if code == code.lowercased() { return Languages.name(code) ?? code }
            return Tr.locale.localizedString(forRegionCode: code) ?? code
        }
    }

    /// Pays trouvé dans les listes, et ce qu'il compte.
    struct Count: Identifiable, Hashable, Sendable {
        var id: String { code }
        let code: String
        var channels = 0
        var categories = 0
    }

    /**
     Pays trouvés dans les listes, du plus fourni au moins fourni ; ce qui n'a pas de pays vient à la fin. Les listes sont
     données sans les contenus masqués : on ne propose pas un pays qu'on ne verrait pas.
     */
    static func detect(live: LiveCatalog, movies: [Category], series: [Category]) -> [Count] {
        var found: [String: Count] = [:]
        let ofCategory = Dictionary(live.categories.map { ($0.id, of($0)) }, uniquingKeysWith: { a, _ in a })
        for ch in live.channels {
            let code = of(channel: ch, category: ofCategory[ch.categoryId] ?? none)
            found[code, default: Count(code: code)].channels += 1
        }
        for c in movies + series { found[of(c), default: Count(code: of(c))].categories += 1 }
        return found.values.sorted { a, b in
            if a.code.isEmpty != b.code.isEmpty { return b.code.isEmpty }
            if a.channels != b.channels { return a.channels > b.channels }
            if a.categories != b.categories { return a.categories > b.categories }
            return a.code < b.code
        }
    }
}

// ───────────────────────────── Choix de l'utilisateur ─────────────────────────────

/**
 « Mes pays et catégories », et catégories masquées par le contrôle parental, pour UNE source. Les catégories sont désignées
 par une clé où le genre précède l'identifiant (« live:10 », « vod:7 », « series:Drame ») : les chaînes et les films d'une
 playlist ont souvent une catégorie du même nom.
 */
struct CatalogChoices: Codable, Hashable, Sendable {
    /// Catégories masquées : clé → nom donné par le fournisseur, pour les retrouver s'il les numérote autrement.
    var hidden: [String: String] = [:]
    /// Pays gardés (`Country.none` : ce qui n'en précise pas) ; vide : tous.
    var countries: Set<String> = []
    /// Ordre choisi par genre (« live », « vod », « series ») : identifiants des catégories, de la première à la dernière.
    var order: [String: [String]] = [:]

    init() {}

    init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        hidden = ((try? c.decodeIfPresent([String: String].self, forKey: .hidden)) ?? nil) ?? [:]
        countries = Set(((try? c.decodeIfPresent([String].self, forKey: .countries)) ?? nil) ?? [])
        order = ((try? c.decodeIfPresent([String: [String]].self, forKey: .order)) ?? nil) ?? [:]
    }

    func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode(hidden, forKey: .hidden)
        try c.encode(countries.sorted(), forKey: .countries)
        try c.encode(order, forKey: .order)
    }

    private enum CodingKeys: String, CodingKey { case hidden, countries, order }

    var isEmpty: Bool { self == CatalogChoices() }

    static func family(_ kind: ContentKind) -> String {
        switch kind {
        case .live: return "live"
        case .movie: return "vod"
        case .series, .episode: return "series"
        case .other: return "other"
        }
    }
    static func key(_ kind: ContentKind, _ categoryId: String) -> String { family(kind) + ":" + categoryId }

    // Catégories masquées

    func hides(_ kind: ContentKind, _ categoryId: String) -> Bool { hidden[CatalogChoices.key(kind, categoryId)] != nil }

    mutating func setHidden(_ hide: Bool, _ category: Category, _ kind: ContentKind) {
        hidden[CatalogChoices.key(kind, category.id)] = hide ? category.rawName : nil
    }

    /**
     Listes du fournisseur changées : une catégorie masquée dont l'identifiant a disparu, ou désigne maintenant autre chose, est
     remplacée par celles qui portent son nom. Introuvable, elle est gardée telle quelle (panne, liste incomplète).
     */
    mutating func follow(_ categories: [Category], _ kind: ContentKind) {
        guard !hidden.isEmpty, !categories.isEmpty else { return }
        let prefix = CatalogChoices.key(kind, "")
        let mine = hidden.filter { $0.key.hasPrefix(prefix) }
        guard !mine.isEmpty else { return }
        let byId = Dictionary(categories.map { ($0.id, $0) }, uniquingKeysWith: { a, _ in a })
        for (key, name) in mine where !name.isEmpty && byId[String(key.dropFirst(prefix.count))]?.rawName != name {
            var same = categories.filter { $0.rawName == name }
            if same.isEmpty {
                let clean = TextTools.cleanCategory(name)
                // Renommée sans être renumérotée (« SPORT » → « FR | SPORT ») : c'est toujours elle
                if byId[String(key.dropFirst(prefix.count))]?.name == clean { continue }
                same = categories.filter { $0.name == clean }
            }
            guard !same.isEmpty else { continue }
            hidden[key] = nil
            for c in same { setHidden(true, c, kind) }
        }
    }

    // Pays

    /**
     Appui sur un pays. Depuis « Tous les pays », le premier pays choisi garde aussi ce qui ne précise pas de pays (case visible,
     décochable) ; tout cocher revient à « Tous les pays ».
     */
    mutating func toggle(country code: String, known: Set<String>) {
        if countries.isEmpty {
            countries = [code]
            if !code.isEmpty, known.contains(Country.none) { countries.insert(Country.none) }
        } else if countries.remove(code) == nil {
            countries.insert(code)
        }
        if !known.isEmpty, countries.isSuperset(of: known) { countries = [] }
    }

    // Ordre

    /// Dans l'ordre choisi ; une catégorie apparue depuis garde l'ordre du fournisseur, après les autres.
    func sorted(_ categories: [Category], _ kind: ContentKind) -> [Category] {
        guard let chosen = order[CatalogChoices.family(kind)], !chosen.isEmpty, categories.count > 1 else { return categories }
        let rank = Dictionary(chosen.enumerated().map { ($1, $0) }, uniquingKeysWith: { a, _ in a })
        return categories.enumerated().sorted { a, b in
            (rank[a.element.id] ?? chosen.count, a.offset) < (rank[b.element.id] ?? chosen.count, b.offset)
        }.map(\.element)
    }

    /// Nouvel ordre des catégories affichées ; celles qui ne le sont pas en ce moment (autre pays) gardent leur place après elles.
    mutating func setOrder(_ shown: [String], _ kind: ContentKind) {
        let family = CatalogChoices.family(kind), visible = Set(shown)
        order[family] = shown + (order[family] ?? []).filter { !visible.contains($0) }
    }

    mutating func resetOrder(_ kind: ContentKind) { order[CatalogChoices.family(kind)] = nil }
    func hasOrder(_ kind: ContentKind) -> Bool { !(order[CatalogChoices.family(kind)] ?? []).isEmpty }

    /// Réunit les choix de deux adresses du même abonnement : rien de ce qui était masqué ne réapparaît.
    mutating func merge(_ other: CatalogChoices) {
        hidden.merge(other.hidden) { mine, _ in mine }
        if countries.isEmpty { countries = other.countries }
        order.merge(other.order) { mine, _ in mine }
    }
}

// ───────────────────────────── Filtre ─────────────────────────────

/**
 Ce qui est montré. Contenus pour adultes et catégories masquées : invisibles partout, favoris et reprises compris. Pays : seuls
 les listes, le guide et la recherche suivent ; un favori d'un autre pays reste là.
 */
struct ContentFilter: Hashable, Sendable {
    var hideAdult = false
    var choices = CatalogChoices()
    /// Catégories de films et de séries hors des pays gardés (clés) ; nil tant qu'elles ne sont pas connues.
    var abroad: Set<String>?

    init(hideAdult: Bool = false, choices: CatalogChoices = CatalogChoices(), abroad: Set<String>? = nil) {
        self.hideAdult = hideAdult
        self.choices = choices
        self.abroad = abroad
    }

    /// Contenu permis : ni pour adultes, ni d'une catégorie masquée.
    func allows(_ kind: ContentKind, category: String?, adult: Bool) -> Bool {
        if hideAdult, adult { return false }
        return choices.hidden.isEmpty || category.map { !choices.hides(kind, $0) } ?? true
    }

    /// Catégorie de films ou de séries (celles du direct dépendent de leurs chaînes : voir `LiveCatalog.filtered`).
    func shows(_ c: Category, _ kind: ContentKind) -> Bool {
        allows(kind, category: c.id, adult: c.isAdult) && (choices.countries.isEmpty || choices.countries.contains(Country.of(c)))
    }

    func shows<Item: Categorized>(_ item: Item) -> Bool {
        guard allows(Item.kind, category: item.categoryId, adult: item.isAdult) else { return false }
        guard !choices.countries.isEmpty, Item.kind != .live else { return true }
        return abroad.map { !$0.contains(CatalogChoices.key(Item.kind, item.categoryId)) } ?? false
    }

    /// Favori, reprise, élément de l'historique.
    func shows(_ ref: ContentRef) -> Bool { allows(ref.kind, category: ref.category, adult: ref.adult == true) }

    /// Catégories affichables, dans l'ordre choisi.
    func shown(_ categories: [Category], _ kind: ContentKind) -> [Category] {
        choices.sorted(categories.filter { shows($0, kind) }, kind)
    }

    /// Le même filtre, une fois connues les catégories de films et de séries.
    func knowing(movies: [Category], series: [Category]) -> ContentFilter {
        var f = self
        guard !choices.countries.isEmpty else { f.abroad = []; return f }
        func away(_ list: [Category], _ kind: ContentKind) -> [String] {
            list.filter { !choices.countries.contains(Country.of($0)) }.map { CatalogChoices.key(kind, $0.id) }
        }
        f.abroad = Set(away(movies, .movie) + away(series, .series))
        return f
    }

    /// Le même filtre sans le choix des pays (pour les proposer tous).
    var allCountries: ContentFilter {
        var f = self
        f.choices.countries = []
        return f
    }
}

extension LiveCatalog {
    /// Sans ce qui est masqué, dans l'ordre choisi des catégories (à faire hors de l'interface).
    func filtered(_ f: ContentFilter) -> LiveCatalog {
        var cats = categories, list = channels
        if f.hideAdult || !f.choices.hidden.isEmpty || !f.choices.countries.isEmpty {
            list = list.filter { f.shows($0) }
            cats = cats.filter { f.allows(.live, category: $0.id, adult: $0.isAdult) }
            if !f.choices.countries.isEmpty {
                let of = Dictionary(categories.map { ($0.id, Country.of($0)) }, uniquingKeysWith: { a, _ in a })
                list = list.filter { f.choices.countries.contains(Country.of(channel: $0, category: of[$0.categoryId] ?? Country.none)) }
                let left = Set(list.map(\.categoryId))
                cats = cats.filter { left.contains($0.id) }
            }
        }
        if f.choices.hasOrder(.live) {
            cats = f.choices.sorted(cats, .live)
            // Les chaînes suivent l'ordre de leurs catégories (« Toutes les chaînes », zapping)
            let rank = Dictionary(cats.enumerated().map { ($1.id, $0) }, uniquingKeysWith: { a, _ in a })
            list = list.enumerated().sorted { a, b in
                (rank[a.element.categoryId] ?? cats.count, a.offset) < (rank[b.element.categoryId] ?? cats.count, b.offset)
            }.map(\.element)
        }
        return cats.count == categories.count && list.count == channels.count && !f.choices.hasOrder(.live)
            ? self : LiveCatalog(categories: cats, channels: list)
    }
}
