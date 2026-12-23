import SwiftUI

/// Tri des listes de films et de séries.
enum CatalogSort: String, CaseIterable {
    case provider, recent, title, rating

    var label: String {
        switch self {
        case .provider: return T("Ordre du fournisseur", "Provider order")
        case .recent: return T("Ajouts récents", "Recently added")
        case .title: return T("Titre (A → Z)", "Title (A → Z)")
        case .rating: return T("Mieux notés", "Top rated")
        }
    }
}

/// Affiche d'un catalogue : film ou série.
enum Poster: Identifiable, Hashable, Sendable {
    case movie(Movie), series(Series)

    var id: String {
        switch self { case .movie(let m): return m.id; case .series(let s): return s.id }
    }
    var name: String {
        switch self { case .movie(let m): return m.name; case .series(let s): return s.name }
    }
    /// Date d'ajout chez le fournisseur.
    var added: Date {
        switch self { case .movie(let m): return m.added ?? .distantPast; case .series(let s): return s.lastModified ?? .distantPast }
    }
    var rating: Double {
        switch self { case .movie(let m): return m.rating ?? 0; case .series(let s): return s.rating ?? 0 }
    }

    static func sorted(_ list: [Poster], by sort: CatalogSort) -> [Poster] {
        switch sort {
        case .provider: return list
        case .recent: return list.sorted { $0.added > $1.added }
        case .title: return list.sorted { TextTools.frenchLess($0.name, $1.name) }
        case .rating: return list.sorted { $0.rating > $1.rating }
        }
    }
}

/// Carte d'un film ou d'une série, qui ouvre sa fiche.
struct PosterLink: View {
    @EnvironmentObject private var app: AppModel
    let poster: Poster
    var width: CGFloat = 116

    var body: some View {
        switch poster {
        case .movie(let m):
            NavigationLink(value: m) {
                PosterCard(title: m.name, image: m.poster, subtitle: m.yearText, rating: m.rating,
                           badges: m.badges, progress: app.library.resume(m.id)?.fraction,
                           watched: app.library.isWatched(m.id), width: width)
            }
            .buttonStyle(FluxButtonStyle())
        case .series(let s):
            NavigationLink(value: s) {
                PosterCard(title: s.name, image: s.cover, subtitle: s.yearText, rating: s.rating, width: width)
            }
            .buttonStyle(FluxButtonStyle())
        }
    }
}

struct MoviesView: View {
    var body: some View { CatalogView(kind: .movie) }
}

struct SeriesListView: View {
    var body: some View { CatalogView(kind: .series) }
}

/// Films ou séries : catégories en pastilles, grille d'affiches.
struct CatalogView: View {
    let kind: ContentKind

    @EnvironmentObject private var app: AppModel
    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var categories: [Category] = []
    @State private var selection: String?
    /// Contenu de la catégorie, tel que le fournisseur le donne.
    @State private var items: [Poster] = []
    /// Le même, masqué et trié : calculé une fois, pas à chaque redessin (des milliers d'affiches).
    @State private var shown: [Poster] = []
    @State private var loading = false
    @State private var error: String?
    @State private var sort: CatalogSort = .provider

    private static let favoritesId = "__fav"

    private var isMovies: Bool { kind == .movie }
    private var title: String { isMovies ? T("Films", "Movies") : T("Séries", "Series") }
    private var favorites: [Poster] {
        app.favorites(kind).map { isMovies ? .movie(Movie(ref: $0)) : .series(Series(ref: $0)) }
    }

    private var chips: [CategoryChips.Chip] {
        var out: [CategoryChips.Chip] = []
        if !app.favorites(kind).isEmpty { out.append(CategoryChips.Chip(id: Self.favoritesId, title: T("Favoris", "Favorites"), icon: "star.fill")) }
        out += categories.map { CategoryChips.Chip(id: $0.id, title: $0.name) }
        return out
    }

    var body: some View {
        let chips = self.chips
        // Les favoris suivent la bibliothèque en direct
        let list = selection == Self.favoritesId ? Poster.sorted(favorites, by: sort) : shown
        ScrollView {
            VStack(alignment: .leading, spacing: Theme.s(12)) {
                if !chips.isEmpty { CategoryChips(chips: chips, selection: $selection) }
                HStack {
                    Text(chips.first { $0.id == selection }?.title ?? title).font(Theme.title(20)).foregroundStyle(Theme.text)
                    Spacer()
                    SortMenu(sort: $sort)
                }
                .padding(.horizontal, Theme.pagePadding)

                if loading && list.isEmpty {
                    LoadingView(text: isMovies ? T("Chargement des films…", "Loading movies…") : T("Chargement des séries…", "Loading series…"))
                        .frame(height: Theme.s(260))
                } else if let error, list.isEmpty {
                    StateMessage(systemImage: "wifi.exclamationmark",
                                 title: isMovies ? T("Impossible de charger les films", "Couldn’t load movies") : T("Impossible de charger les séries", "Couldn’t load series"),
                                 message: error, actionTitle: T("Réessayer", "Retry")) { Task { await retry() } }
                } else if list.isEmpty {
                    emptyMessage.frame(height: Theme.s(300))
                } else {
                    PosterGrid(items: list, minWidth: PosterLayout.minWidth(sizeClass)) { p in
                        PosterLink(poster: p, width: PosterLayout.cardWidth(sizeClass))
                    }
                }
            }
            .padding(.vertical, Theme.s(10))
        }
        .fluxScreen()
        .detailDestinations()
        .navigationTitle(title)
        #if os(iOS)
        .navigationBarTitleDisplayMode(.inline)
        #endif
        .task(id: app.listsKey) { await loadCategories() }
        .onChange(of: selection) { _, _ in Task { await load() } }
        .onChange(of: sort) { _, _ in Task { await arrange() } }
    }

    private var emptyMessage: some View {
        let icon = isMovies ? "film" : "rectangle.stack"
        return categories.isEmpty
            ? StateMessage(systemImage: icon, title: isMovies ? T("Aucun film", "No movies") : T("Aucune série", "No series"),
                           message: isMovies ? T("Ta source ne propose pas de films.", "Your source has no movies.")
                                             : T("Ta source ne propose pas de séries.", "Your source has no series."))
            : StateMessage(systemImage: icon, title: T("Catégorie vide", "Empty category"))
    }

    /// Catégories, puis contenu de celle qui est choisie. Refait en silence quand les listes ont été mises à jour.
    private func loadCategories(force: Bool = false) async {
        guard let repo = app.repo else { return }
        loading = true
        do {
            let all = try await isMovies ? repo.vodCategories(force: force) : repo.seriesCategories(force: force)
            if Task.isCancelled { return }
            categories = all.filter(app.filter.shows)
            error = nil
        } catch {
            loading = false
            self.error = FluxError.message(error)
            return
        }
        let ids = Set(chips.map(\.id))
        if let s = selection, ids.contains(s) {
            await load(force: force)
        } else {
            // Le changement de sélection charge la catégorie
            selection = categories.first?.id ?? chips.first?.id
            if selection == nil { items = []; shown = []; loading = false }
        }
    }

    private func load(force: Bool = false) async {
        guard let repo = app.repo, let cat = selection, cat != Self.favoritesId else { loading = false; return }
        loading = true
        do {
            let list: [Poster]
            if isMovies {
                list = try await repo.movies(category: cat, force: force).filter(app.filter.shows).map(Poster.movie)
            } else {
                list = try await repo.series(category: cat, force: force).filter(app.filter.shows).map(Poster.series)
            }
            guard selection == cat, repo === app.repo else { return }
            items = list
            error = nil
            await arrange()
        } catch {
            guard selection == cat, repo === app.repo else { return }
            items = []
            shown = []
            self.error = FluxError.message(error)
        }
        loading = false
    }

    /// Tri, hors de l'interface.
    private func arrange() async {
        let (list, by) = (items, sort)
        let sorted = by == .provider ? list : await Task.detached(priority: .userInitiated) { Poster.sorted(list, by: by) }.value
        if by == sort { shown = sorted }
    }

    /// « Réessayer » : les catégories aussi, si elles manquent.
    private func retry() async {
        if categories.isEmpty { await loadCategories(force: true) } else { await load(force: true) }
    }
}

/// Tri : menu sur iPhone et iPad ; sur Apple TV, chaque appui passe au tri suivant (le menu du
/// système y rend le bouton illisible quand il est sélectionné).
struct SortMenu: View {
    @Binding var sort: CatalogSort

    var body: some View {
        #if os(tvOS)
        Button {
            let all = CatalogSort.allCases
            sort = all[((all.firstIndex(of: sort) ?? 0) + 1) % all.count]
        } label: {
            label(sort.label)
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.08, cornerRadius: 40))
        #else
        Menu {
            Picker(T("Trier", "Sort"), selection: $sort) {
                ForEach(CatalogSort.allCases, id: \.self) { Text($0.label).tag($0) }
            }
        } label: {
            label(sort == .provider ? T("Trier", "Sort") : sort.label)
        }
        #endif
    }

    private func label(_ text: String) -> some View {
        HStack(spacing: Theme.s(6)) {
            Image(systemName: "arrow.up.arrow.down")
            Text(text).lineLimit(1)
        }
        .font(Theme.label(12))
        .foregroundStyle(Theme.textDim)
        .padding(.horizontal, Theme.s(12)).padding(.vertical, Theme.s(7))
        .background(Capsule().fill(Color.white.opacity(0.07)))
    }
}
