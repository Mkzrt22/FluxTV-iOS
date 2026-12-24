import SwiftUI

/// Recherche dans les chaînes, les films et les séries, meilleurs résultats d'abord. Champ vide : les dernières recherches.
struct SearchView: View {
    @EnvironmentObject private var app: AppModel
    @State private var path = NavigationPath()
    @State private var query = ""
    @State private var catalog = Catalog()
    @State private var results = Results()
    /// Recherche à laquelle correspondent les résultats affichés.
    @State private var answered = ""
    @State private var loader: Task<Void, Never>?
    /// Films ou séries que le fournisseur n'a pas envoyés.
    @State private var failure: String?

    /// Noms prêts à être cherchés (voir `SearchIndex`). Films et séries : lus à la première recherche.
    private struct Catalog: Sendable {
        var channels = SearchIndex<LiveChannel>()
        var movies: SearchIndex<Movie>?
        var series: SearchIndex<Series>?
    }

    private struct Results: Sendable {
        var channels: [LiveChannel] = []
        var movies: [Movie] = []
        var series: [Series] = []
        var isEmpty: Bool { channels.isEmpty && movies.isEmpty && series.isEmpty }
    }

    /// Ce qui relance une recherche.
    private struct Request: Hashable {
        let query: String
        let lists: AppModel.ListsKey
        let channels: Int
    }

    private static let maxResults = 60

    /// Une seule lettre ne dit rien ; un seul chiffre est déjà un numéro de chaîne.
    private var isTooShort: Bool {
        let text = query.trimmingCharacters(in: .whitespaces)
        return text.count < 2 && Int(text) == nil
    }

    var body: some View {
        NavigationStack(path: $path) {
            ScrollView {
                VStack(alignment: .leading, spacing: Theme.s(24)) {
                    if isTooShort { emptyState } else { resultRows }
                }
                .padding(.vertical, Theme.s(12))
            }
            .fluxScreen()
            .detailDestinations()
            .screenTitle(T("Recherche", "Search"))
            .searchable(text: $query, placement: Self.fieldPlacement, prompt: T("Chaînes, films, séries", "Channels, movies, series"))
            .autocorrectionDisabled()
            .onSubmit(of: .search) { app.settings.rememberSearch(query) }
        }
        .task(id: app.listsKey) { await prepare() }
        .task(id: Request(query: query, lists: app.listsKey, channels: app.live?.channels.count ?? 0)) { await search() }
        // Fiche ouverte : la recherche était la bonne
        .onChange(of: path.count) { old, new in if new > old { app.settings.rememberSearch(query) } }
        .onReceive(NotificationCenter.default.publisher(for: UIApplication.didReceiveMemoryWarningNotification)) { _ in
            catalog.movies = nil
            catalog.series = nil
        }
    }

    /// iPhone et iPad : champ toujours visible (sinon il se cache au premier défilement).
    private static var fieldPlacement: SearchFieldPlacement {
        #if os(iOS)
        .navigationBarDrawer(displayMode: .always)
        #else
        .automatic
        #endif
    }

    // ───────────────────────────── Affichage ─────────────────────────────

    @ViewBuilder private var emptyState: some View {
        let recent = app.settings.recentSearches
        if !recent.isEmpty {
            VStack(alignment: .leading, spacing: Theme.s(12)) {
                SectionTitle(title: T("Dernières recherches", "Recent searches"))
                    .padding(.horizontal, Theme.pagePadding)
                FlowLayout(spacing: Theme.s(10)) {
                    ForEach(recent, id: \.self) { q in
                        PillButton(title: q, systemImage: "clock.arrow.circlepath", primary: false) { query = q }
                            .contextMenu {
                                Button(role: .destructive) { app.settings.forgetSearch(q) } label: {
                                    Label(T("Retirer de la liste", "Remove from list"), systemImage: "xmark.circle")
                                }
                            }
                    }
                }
                .padding(.horizontal, Theme.pagePadding)
            }
            .tvFocusSection()
        }
        StateMessage(systemImage: "magnifyingglass", title: T("Rechercher", "Search"),
                     message: T("Une chaîne (son nom ou son numéro), un film, une série… Les accents et les majuscules n’ont pas d’importance.",
                                "A channel (its name or number), a movie, a series… Accents and capital letters don’t matter."))
            .frame(height: Theme.s(300))
    }

    @ViewBuilder private var resultRows: some View {
        if results.isEmpty {
            if loader != nil || answered != query {
                LoadingView(text: T("Recherche dans tout le catalogue…", "Searching the whole catalog…")).frame(height: Theme.s(260))
            } else if let failure {
                StateMessage(systemImage: "wifi.exclamationmark", title: T("Recherche incomplète", "Search incomplete"),
                             message: T("Les films et les séries n’ont pas pu être chargés. ", "Movies and series couldn’t be loaded. ") + failure,
                             actionTitle: T("Réessayer", "Retry")) { Task { await search() } }
            } else {
                StateMessage(systemImage: "questionmark.circle", title: T("Aucun résultat", "No results"),
                             message: T("Essaie avec un autre mot.", "Try another word."))
                    .frame(height: Theme.s(300))
            }
        } else {
            if !results.channels.isEmpty {
                CardRow(title: T("Chaînes", "Channels"), items: results.channels) { ch in
                    Button {
                        app.settings.rememberSearch(query)
                        app.play(channel: ch, in: results.channels)
                    } label: {
                        WideCard(title: ch.name, image: ch.logo, subtitle: app.categoryName(ch.categoryId),
                                 number: ch.num, fitImage: true, width: 190)
                    }
                    .buttonStyle(FluxButtonStyle.card)
                }
            }
            if !results.movies.isEmpty {
                CardRow(title: T("Films", "Movies"), items: results.movies.map(Poster.movie)) { PosterLink(poster: $0) }
            }
            if !results.series.isEmpty {
                CardRow(title: T("Séries", "Series"), items: results.series.map(Poster.series)) { PosterLink(poster: $0) }
            }
            if loader != nil {
                HStack(spacing: Theme.s(8)) {
                    ProgressView().tint(Theme.accentBright)
                    Text(T("Recherche dans les films et les séries…", "Searching movies and series…")).font(Theme.label(13)).foregroundStyle(Theme.textDim)
                }
                .padding(.horizontal, Theme.pagePadding)
            }
        }
    }

    // ───────────────────────────── Recherche ─────────────────────────────

    /// Listes mises à jour, autre source ou contenus masqués : tout est à relire.
    private func prepare() async {
        loader?.cancel()
        loader = nil
        failure = nil
        catalog = Catalog()
        results = Results()
        answered = ""
    }

    private func search() async {
        let text = query, wanted = SearchQuery(text)
        guard !isTooShort, !wanted.isEmpty else {
            results = Results()
            answered = text
            return
        }
        // Une lettre de plus arrive souvent tout de suite
        try? await Task.sleep(nanoseconds: 250_000_000)
        if Task.isCancelled { return }
        let channels = app.channels()
        if catalog.channels.items.count != channels.count {
            catalog.channels = await Task.detached(priority: .userInitiated) { SearchIndex(channels) { $0.name } }.value
        }
        await answer(text, wanted)
        if Task.isCancelled || (catalog.movies != nil && catalog.series != nil) { return }
        if loader == nil { loader = Task { await loadPosters() } }
        await loader?.value
        await answer(text, wanted)
    }

    /// Meilleurs résultats, cherchés hors de l'interface.
    private func answer(_ text: String, _ wanted: SearchQuery) async {
        let all = catalog, limit = Self.maxResults, number = text.trimmingCharacters(in: .whitespaces)
        let found = await Task.detached(priority: .userInitiated) {
            // Un numéro : la chaîne qui le porte d'abord
            let numbered = Int(number).map { n in all.channels.items.filter { $0.num == n } } ?? []
            let known = Set(numbered.map(\.id))
            return Results(channels: numbered + all.channels.top(limit, wanted).filter { !known.contains($0.id) },
                           movies: all.movies?.top(limit, wanted) ?? [],
                           series: all.series?.top(limit, wanted) ?? [])
        }.value
        guard text == query, !Task.isCancelled else { return }
        results = found
        answered = text
    }

    /// Tous les films et toutes les séries, sans ce qui est masqué. Rien n'est retenu si le fournisseur ne répond pas.
    private func loadPosters() async {
        guard let repo = app.repo else { return }
        let lists = app.listsKey
        var problem: Error?
        if catalog.movies == nil {
            do {
                let filter = try await app.fullFilter(), all = try await repo.allMovies()
                let index = await Task.detached(priority: .userInitiated) { SearchIndex(all.filter(filter.shows)) { $0.name } }.value
                if Task.isCancelled || lists != app.listsKey { return }
                catalog.movies = index
            } catch { problem = error }
        }
        if catalog.series == nil {
            do {
                let filter = try await app.fullFilter(), all = try await repo.allSeries()
                let index = await Task.detached(priority: .userInitiated) { SearchIndex(all.filter(filter.shows)) { $0.name } }.value
                if Task.isCancelled || lists != app.listsKey { return }
                catalog.series = index
            } catch { problem = error }
        }
        if Task.isCancelled || lists != app.listsKey { return }
        failure = problem.map(FluxError.message)
        loader = nil
    }
}
