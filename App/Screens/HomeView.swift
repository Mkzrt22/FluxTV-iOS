import SwiftUI

/// Accueil : reprise en grand, puis rangées (reprises, chaînes, nouveautés, séries, favoris).
struct HomeView: View {
    @EnvironmentObject private var app: AppModel
    @Environment(\.dynamicTypeSize) private var textSize
    @State private var latestMovies: [Movie] = []
    @State private var featuredSeries: [Series] = []
    @State private var moviesGroup: String?
    /// Listes pour lesquelles les rangées de films et de séries ont été chargées.
    @State private var loadedFor: AppModel.ListsKey?

    var body: some View {
        // Calculés une fois par affichage
        let resume = app.continueWatching
        let favorites = app.favoriteChannels
        let recent = app.recentChannels
        ScrollView {
            VStack(alignment: .leading, spacing: Theme.s(26)) {
                header
                accountBanner
                hero(resume.first, favorites.first ?? recent.first)
                resumeRow(Array(resume.dropFirst()))
                channelsRow(title: T("Mes chaînes", "My channels"), channels: favorites)
                channelsRow(title: T("Dernières chaînes", "Recent channels"), channels: recentOnly(recent, favorites))
                if favorites.isEmpty && recent.isEmpty {
                    // Premières chaînes de la source, tant qu'il n'y a ni favori ni chaîne récente
                    channelsRow(title: T("Chaînes en direct", "Live channels"), channels: Array(app.channels().prefix(16)))
                }
                postersRow(title: moviesGroup ?? T("Films", "Movies"), latestMovies.map(Poster.movie))
                postersRow(title: T("Séries", "Series"), featuredSeries.map(Poster.series))
                postersRow(title: T("Films favoris", "Favorite movies"), app.favorites(.movie).map { .movie(Movie(ref: $0)) })
                postersRow(title: T("Séries favorites", "Favorite series"), app.favorites(.series).map { .series(Series(ref: $0)) })
                liveState
            }
            .padding(.vertical, Theme.s(16))
        }
        #if os(iOS)
        .overlay { StatusBarShade() }
        #endif
        .fluxScreen()
        .detailDestinations()
        #if os(iOS)
        .navigationDestination(for: AppRoute.self) { _ in SettingsView() }
        // Barre cachée ici, mais le bouton de retour des réglages reprend ce nom
        .screenTitle(T("Accueil", "Home"))
        .toolbar(.hidden, for: .navigationBar)
        #endif
        .task(id: app.listsKey) { await loadRows() }
        #if DEBUG
        .navigationDestination(item: $app.debugMovie) { MovieDetailView(movie: $0) }
        .navigationDestination(item: $app.debugSeries) { SeriesDetailView(series: $0) }
        #endif
    }

    private func recentOnly(_ recent: [LiveChannel], _ favorites: [LiveChannel]) -> [LiveChannel] {
        let known = Set(favorites.map(\.id))
        return recent.filter { !known.contains($0.id) }
    }

    // ───────────────────────────── Rangées ─────────────────────────────

    @ViewBuilder private func resumeRow(_ refs: [ContentRef]) -> some View {
        if !refs.isEmpty {
            CardRow(title: T("Continuer à regarder", "Continue watching"), items: refs) { ref in
                resumeCard(ref)
            }
        }
    }

    private func resumeCard(_ ref: ContentRef) -> some View {
        Button { app.play(ref: ref) } label: {
            WideCard(title: ref.kind == .episode ? (ref.seriesName ?? ref.name) : ref.name,
                     image: ref.image,
                     subtitle: subtitle(for: ref),
                     progress: app.library.resume(ref.id)?.fraction)
        }
        .buttonStyle(FluxButtonStyle.card)
        .contextMenu {
            Button(role: .destructive) { app.library.removeHistory(ref.id) } label: {
                Label(T("Retirer de la liste", "Remove from list"), systemImage: "xmark.circle")
            }
        }
    }

    @ViewBuilder private func postersRow(title: String, _ posters: [Poster]) -> some View {
        if !posters.isEmpty {
            CardRow(title: title, items: posters) { PosterLink(poster: $0) }
        }
    }

    @ViewBuilder private func channelsRow(title: String, channels: [LiveChannel]) -> some View {
        if !channels.isEmpty {
            CardRow(title: title, items: channels) { ch in
                ChannelCard(channel: ch) { app.play(channel: ch, in: channels) }
            }
        }
    }

    @ViewBuilder private var liveState: some View {
        if app.liveLoading && app.live == nil {
            LoadingView(text: T("Chargement des chaînes…", "Loading channels…")).frame(height: Theme.s(160))
        } else if let err = app.liveError, app.live == nil {
            StateMessage(systemImage: "wifi.exclamationmark", title: T("Impossible de charger tes chaînes", "Couldn’t load your channels"), message: err,
                         actionTitle: T("Réessayer", "Retry")) { Task { await app.loadLive(force: true) } }
        }
    }

    /// Abonnement expiré, compte refusé : les chaînes ne se lisent plus, et voici pourquoi.
    @ViewBuilder private var accountBanner: some View {
        if let problem = app.accountProblem {
            let shape = RoundedRectangle(cornerRadius: Theme.s(18), style: .continuous)
            FlowLayout(spacing: Theme.s(12)) {
                HStack(alignment: .top, spacing: Theme.s(10)) {
                    Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(Theme.gold)
                    Text(problem).font(Theme.label(14)).foregroundStyle(Theme.text)
                        .fixedSize(horizontal: false, vertical: true)
                }
                .frame(maxWidth: Theme.s(520), alignment: .leading)
                PillButton(title: T("Changer de source", "Change source"), primary: false) { app.changeSource() }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(Theme.s(16))
            .background(shape.fill(Theme.gold.opacity(0.12)))
            .overlay(shape.strokeBorder(Theme.gold.opacity(0.4), lineWidth: 1))
            .padding(.horizontal, Theme.pagePadding)
            .tvFocusSection()
        }
    }

    // ───────────────────────────── En-tête, mise en avant ─────────────────────────────

    private var header: some View {
        HStack(alignment: .center, spacing: Theme.s(14)) {
            BrandLogo(size: 32, supporter: app.support.owned)
            // Très gros caractères : la place va au nom de l'app et aux boutons
            if !textSize.isAccessibilitySize {
                Text(greeting).font(Theme.body(14)).foregroundStyle(Theme.textDim)
            }
            Spacer()
            if app.accountProblem == nil, let days = app.account?.daysLeft(), days <= 30 {
                Text(days == 0 ? T("Abonnement expiré", "Subscription expired")
                     : T("Abonnement\u{A0}: \(days) j", "Subscription: \(days) " + (days == 1 ? "day" : "days"),
                         "Assinatura: \(days) " + (days == 1 ? "dia" : "dias")))
                    .font(Theme.label(12))
                    .foregroundStyle(days <= 7 ? Theme.gold : Theme.textDim)
                    .padding(.horizontal, Theme.s(10)).padding(.vertical, Theme.s(5))
                    .background(Capsule().fill(Color.white.opacity(0.07)))
            }
            #if os(tvOS)
            ClockLabel()
            #else
            NavigationLink(value: AppRoute.settings) {
                Image(systemName: "gearshape.fill")
                    .font(.system(size: 18, weight: .semibold))
                    .foregroundStyle(Theme.text)
                    .frame(width: 42, height: 42)
                    .background(Circle().fill(Theme.glassStrong))
            }
            .buttonStyle(FluxButtonStyle(cornerRadius: 40))
            .accessibilityLabel(T("Réglages", "Settings"))
            #endif
        }
        .padding(.horizontal, Theme.pagePadding)
    }

    private var greeting: String {
        let h = Calendar.current.component(.hour, from: Date())
        switch h {
        case 5..<12: return T("Bonjour", "Good morning")
        case 12..<18: return T("Bon après-midi", "Good afternoon")
        default: return T("Bonsoir", "Good evening")
        }
    }

    @ViewBuilder private func hero(_ resume: ContentRef?, _ channel: LiveChannel?) -> some View {
        if let ref = resume {
            HeroCard(eyebrow: ref.kind == .episode ? T("Reprendre la série", "Resume series") : T("Reprendre", "Resume"),
                     title: ref.kind == .episode ? (ref.seriesName ?? ref.name) : ref.name,
                     subtitle: subtitle(for: ref),
                     image: ref.image,
                     progress: app.library.resume(ref.id)?.fraction,
                     buttonTitle: app.library.resume(ref.id) == nil ? T("Lecture", "Play") : T("Reprendre", "Resume")) { app.play(ref: ref) }
        } else if let ch = channel {
            ChannelHero(channel: ch) { app.play(channel: ch, in: app.channels(in: ch.categoryId)) }
        } else if let m = latestMovies.first(where: { $0.poster != nil }) {
            NavigationLink(value: m) {
                HeroCardBody(eyebrow: moviesGroup ?? T("À voir", "Featured"), title: m.name, subtitle: m.yearText,
                             image: m.poster, buttonTitle: T("Voir la fiche", "View details"))
            }
            .buttonStyle(FluxButtonStyle(focusScale: 1.02, cornerRadius: 26))
            .padding(.horizontal, Theme.pagePadding)
        }
    }

    private func subtitle(for ref: ContentRef) -> String? {
        guard let p = app.library.resume(ref.id) else {
            // Épisode suivant, pas encore commencé
            return ref.kind == .episode ? ref.name : ref.group
        }
        let left = max(0, p.duration - p.position)
        let base = ref.kind == .episode ? ref.name : nil
        let remain = p.duration > 0 ? Format.remaining(left) : Format.resume(p.position)
        return [base, remain].compactMap { $0 }.joined(separator: " · ")
    }

    // ───────────────────────────── Rangées de films et séries ─────────────────────────────

    /// Nouveautés et séries. Un échec n'est pas retenu : nouvel essai au prochain passage sur l'accueil.
    private func loadRows() async {
        let key = app.listsKey
        guard let repo = app.repo, loadedFor != key else { return }
        // Même source : les rangées restent affichées pendant la mise à jour
        if loadedFor?.source != key.source { latestMovies = []; featuredSeries = []; moviesGroup = nil }
        // Les catégories lues sont déjà permises : reste ce qui y est pour adultes
        let filter = app.filter.allCountries
        do {
            let visible = try await app.categories(.movie)
            // Catégorie « nouveautés » si le fournisseur en a une, sinon la première
            let pick = visible.first { c in
                let f = TextTools.fold(c.name)
                return f.contains("nouveau") || f.contains("new") || f.contains("recent") || f.contains("dernier")
            } ?? visible.first
            var movies: [Movie] = []
            if let pick { movies = try await repo.movies(category: pick.id).filter { filter.shows($0) } }
            if Task.isCancelled { return }
            moviesGroup = pick?.name
            latestMovies = Self.latest(movies) { $0.added }

            var series: [Series] = []
            if let first = try await app.categories(.series).first {
                series = try await repo.series(category: first.id).filter { filter.shows($0) }
            }
            if Task.isCancelled { return }
            featuredSeries = Self.latest(series) { $0.lastModified }
            loadedFor = key
        } catch {}
    }
}

private extension HomeView {
    /// Les plus récents d'abord.
    static func latest<T>(_ list: [T], _ date: (T) -> Date?) -> [T] {
        Array(list.sorted { (date($0) ?? .distantPast) > (date($1) ?? .distantPast) }.prefix(24))
    }
}

/// Chaîne de l'accueil, avec son programme en cours.
private struct ChannelCard: View {
    @EnvironmentObject private var guide: GuideStore
    let channel: LiveChannel
    let action: () -> Void

    var body: some View {
        let now = guide.nowNext(channel).now
        Button(action: action) {
            WideCard(title: channel.name, image: channel.logo, subtitle: now?.title, progress: now?.progress(),
                     progressColor: Theme.onAir, live: false, number: channel.num, fitImage: true, width: 200)
        }
        .buttonStyle(FluxButtonStyle.card)
        .onAppear { guide.request(for: channel) }
    }
}

/// Dernière chaîne (ou première favorite) en grand.
private struct ChannelHero: View {
    @EnvironmentObject private var guide: GuideStore
    let channel: LiveChannel
    let action: () -> Void

    var body: some View {
        let now = guide.nowNext(channel).now
        HeroCard(eyebrow: T("En direct", "Live"), title: now?.title ?? channel.name, subtitle: now == nil ? nil : channel.name,
                 image: channel.logo, fitImage: true, progress: now?.progress(), progressColor: Theme.onAir,
                 buttonTitle: T("Regarder", "Watch"), action: action)
            .onAppear { guide.request(for: channel) }
    }
}

/// Grande carte de l'accueil (bouton intégré).
private struct HeroCard: View {
    let eyebrow: String
    let title: String
    var subtitle: String?
    var image: String?
    var fitImage = false
    var progress: Double?
    var progressColor: Color = Theme.accent
    let buttonTitle: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HeroCardBody(eyebrow: eyebrow, title: title, subtitle: subtitle, image: image, fitImage: fitImage,
                         progress: progress, progressColor: progressColor, buttonTitle: buttonTitle)
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.02, cornerRadius: 26))
        .padding(.horizontal, Theme.pagePadding)
    }
}

private struct HeroCardBody: View {
    let eyebrow: String
    let title: String
    var subtitle: String?
    var image: String?
    var fitImage = false
    var progress: Double?
    var progressColor: Color = Theme.accent
    let buttonTitle: String

    var body: some View {
        VStack(alignment: .leading, spacing: Theme.s(8)) {
            Eyebrow(text: eyebrow)
            Text(title).font(Theme.display(26)).foregroundStyle(.white).lineLimit(2)
            if let subtitle { Text(subtitle).font(Theme.body(14)).foregroundStyle(Theme.textDim).lineLimit(1) }
            if let progress {
                ProgressLine(value: progress, color: progressColor, height: 4).frame(maxWidth: Theme.s(260))
            }
            HStack(spacing: Theme.s(8)) {
                Image(systemName: "play.fill").font(.system(size: Theme.s(13), weight: .bold))
                Text(buttonTitle).font(Theme.strong(14))
            }
            .foregroundStyle(.white)
            .padding(.horizontal, Theme.s(18)).padding(.vertical, Theme.s(10))
            .background(Capsule().fill(Theme.accentGradient))
            .padding(.top, Theme.s(4))
        }
        .padding(Theme.s(22))
        // Textes agrandis dans les réglages de l'iPhone : la carte grandit avec eux
        .frame(maxWidth: .infinity, minHeight: Theme.s(230), alignment: .bottomLeading)
        .background { backdrop }
        .clipShape(RoundedRectangle(cornerRadius: Theme.s(26), style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: Theme.s(26), style: .continuous).strokeBorder(Theme.stroke, lineWidth: 1))
        .contentShape(Rectangle())
    }

    /// Image posée sur le dégradé : une image panoramique n'élargit pas la carte.
    private var backdrop: some View {
        LinearGradient(colors: [Theme.surface3, Theme.abyss], startPoint: .topLeading, endPoint: .bottomTrailing)
            .overlay {
                if fitImage {
                    RemoteImage(url: image, contentMode: .fit, maxSize: 260, placeholderTitle: title, placeholderIcon: "tv")
                        .frame(maxWidth: Theme.s(240), maxHeight: Theme.s(130))
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .trailing)
                        .padding(.trailing, Theme.s(36))
                        .opacity(0.9)
                } else {
                    RemoteImage(url: image, contentMode: .fill, maxSize: 900, placeholderTitle: title)
                }
            }
            .clipped()
            .overlay(LinearGradient(colors: [.clear, Theme.abyss.opacity(0.92)], startPoint: .top, endPoint: .bottom))
    }
}
