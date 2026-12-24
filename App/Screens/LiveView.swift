import SwiftUI

/// TV en direct : catégories et chaînes, programme en cours.
struct LiveView: View {
    @EnvironmentObject private var app: AppModel
    @Environment(\.horizontalSizeClass) private var sizeClass
    @State private var selection: String? = LiveView.favoritesId
    @State private var showsGuide = false
    @State private var schedule: LiveChannel?

    static let favoritesId = "__fav"
    static let recentId = "__recent"
    static let allId = "__all"

    /// Favoris, récentes, toutes, puis les catégories de la source.
    static func chips(_ app: AppModel) -> [CategoryChips.Chip] {
        var out: [CategoryChips.Chip] = []
        if !app.favoriteChannels.isEmpty { out.append(CategoryChips.Chip(id: favoritesId, title: T("Favoris", "Favorites"), icon: "star.fill")) }
        if !app.recentChannels.isEmpty { out.append(CategoryChips.Chip(id: recentId, title: T("Récentes", "Recent"), icon: "clock.arrow.circlepath")) }
        out.append(CategoryChips.Chip(id: allId, title: T("Toutes", "All"), icon: "square.grid.2x2"))
        return out + (app.live?.categories ?? []).map { CategoryChips.Chip(id: $0.id, title: $0.name) }
    }

    /// Chaînes d'un de ces choix.
    static func channels(_ app: AppModel, _ selection: String?) -> [LiveChannel] {
        switch selection {
        case favoritesId: return app.favoriteChannels
        case recentId: return app.recentChannels
        case allId, nil: return app.channels()
        case let id?: return app.channels(in: id)
        }
    }

    private var useSidebar: Bool {
        #if os(tvOS)
        return true
        #else
        return sizeClass == .regular
        #endif
    }

    var body: some View {
        let chips = Self.chips(app)
        Group {
            if app.live == nil && app.liveLoading {
                LoadingView(text: T("Chargement des chaînes…", "Loading channels…"))
            } else if app.live == nil, let err = app.liveError {
                StateMessage(systemImage: "wifi.exclamationmark", title: T("Impossible de charger les chaînes", "Couldn’t load channels"), message: err,
                             actionTitle: T("Réessayer", "Retry")) { Task { await app.loadLive(force: true) } }
            } else if app.live?.channels.isEmpty ?? true {
                StateMessage(systemImage: "tv", title: T("Aucune chaîne", "No channels"),
                             message: app.countriesHint ?? T("Ta source ne contient pas de chaînes en direct.", "Your source has no live channels."))
            } else if useSidebar {
                HStack(alignment: .top, spacing: Theme.s(18)) {
                    sidebar(chips)
                    channelList(chips)
                }
                .padding(.leading, Theme.pagePadding)
            } else {
                VStack(spacing: 0) {
                    CategoryChips(chips: chips, kind: .live, selection: $selection)
                    channelList(chips)
                }
            }
        }
        .fluxScreen()
        .detailDestinations()
        .navigationDestination(isPresented: $showsGuide) { GuideGridView(selection: selection) }
        .navigationDestination(item: $schedule) { ScheduleView(channel: $0) }
        .screenTitle(T("TV en direct", "Live TV"))
        #if os(iOS)
        .toolbar {
            ToolbarItem(placement: .topBarTrailing) {
                Button { showsGuide = true } label: { Label(T("Guide TV", "TV guide"), systemImage: "calendar").labelStyle(.titleAndIcon).font(Theme.label(15)) }
                    .disabled(app.live?.channels.isEmpty ?? true)
            }
        }
        #endif
        .onAppear(perform: fixSelection)
        .onChange(of: app.live?.channels.count ?? 0) { _, _ in fixSelection() }
        #if DEBUG
        .task {
            // Essais sur simulateur : « -FluxTVGuide YES » ouvre le guide. Un simulateur très lent ignore parfois une ouverture
            // faite pendant un changement d'écran : on recommence tant que le guide n'est pas là
            guard UserDefaults.standard.bool(forKey: "FluxTVGuide") else { return }
            for _ in 0..<5 {
                showsGuide = false
                try? await Task.sleep(nanoseconds: 1_500_000_000)
                guard !Task.isCancelled, !GuideGridView.appeared else { return }
                showsGuide = true
                try? await Task.sleep(nanoseconds: 1_500_000_000)
                guard !Task.isCancelled, !GuideGridView.appeared else { return }
            }
        }
        #endif
    }

    /// Pas de favoris : on ouvre directement « Toutes ».
    private func fixSelection() {
        guard app.live != nil else { return }
        let chips = Self.chips(app)
        if !chips.contains(where: { $0.id == selection }) { selection = chips.first?.id }
    }

    private func sidebar(_ chips: [CategoryChips.Chip]) -> some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: Theme.s(4)) {
                #if os(tvOS)
                sidebarRow(CategoryChips.Chip(id: "", title: T("Guide TV", "TV guide"), icon: "calendar"), selected: false) { showsGuide = true }
                #endif
                ForEach(chips) { chip in
                    sidebarRow(chip, selected: chip.id == selection) { selection = chip.id }
                }
            }
            .padding(Theme.s(8))
        }
        .frame(width: Theme.s(240))
        .background(RoundedRectangle(cornerRadius: Theme.s(20), style: .continuous).fill(Color.white.opacity(0.04)))
        .overlay(RoundedRectangle(cornerRadius: Theme.s(20), style: .continuous).strokeBorder(Theme.stroke, lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: Theme.s(20), style: .continuous))
        .padding(.vertical, Theme.s(8))
        .tvFocusSection()
    }

    private func sidebarRow(_ chip: CategoryChips.Chip, selected: Bool, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: Theme.s(10)) {
                Image(systemName: chip.icon ?? "circle.fill")
                    .font(.system(size: Theme.s(chip.icon == nil ? 6 : 13), weight: .bold))
                    .frame(width: Theme.s(18))
                    .foregroundStyle(chip.id == Self.favoritesId ? Theme.gold : (selected ? Theme.accentBright : Theme.textFaint))
                Text(chip.title).font(selected ? Theme.strong(14) : Theme.body(14)).lineLimit(1)
                Spacer(minLength: 0)
            }
            .foregroundStyle(selected ? Theme.text : Theme.textDim)
            .padding(.horizontal, Theme.s(12))
            .padding(.vertical, Theme.s(10))
            .background(RoundedRectangle(cornerRadius: Theme.s(12), style: .continuous)
                .fill(selected ? Color.white.opacity(0.1) : Color.clear))
            .contentShape(Rectangle())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.03, cornerRadius: 12))
        .categoryMenu(chip, .live)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    private func channelList(_ chips: [CategoryChips.Chip]) -> some View {
        let list = Self.channels(app, selection), favorites = selection == Self.favoritesId
        let title = chips.first { $0.id == selection }?.title ?? T("Chaînes", "Channels")
        #if os(tvOS)
        // Le titre reste en place : une liste qui commence en haut de l'écran défile sous les onglets
        return VStack(alignment: .leading, spacing: 0) {
            listHeader(title, list, favorites).padding(.top, Theme.s(10)).padding(.horizontal, Theme.s(8))
            channelRows(list, favorites)
        }
        .tvFocusSection()
        #else
        return channelRows(list, favorites, title: title)
        #endif
    }

    private func listHeader(_ title: String, _ list: [LiveChannel], _ favorites: Bool) -> some View {
        VStack(alignment: .leading, spacing: Theme.s(8)) {
            HStack(alignment: .firstTextBaseline) {
                Text(title).font(Theme.title(20)).foregroundStyle(Theme.text)
                Spacer()
                Text(Format.count(list.count, "chaîne", "chaînes", "channel", "channels", "canal", "canais"))
                    .font(Theme.label(13)).foregroundStyle(Theme.textFaint)
            }
            if list.isEmpty {
                Text(T("Aucune chaîne dans cette catégorie.", "No channels in this category."))
                    .font(Theme.body(14)).foregroundStyle(Theme.textDim)
                    .padding(.vertical, Theme.s(30))
            } else {
                Text(favorites ? T("Appui long sur une chaîne\u{A0}: programme, ordre des favoris.", "Press and hold a channel: schedule, order of favorites.")
                     : T("Appui long sur une chaîne\u{A0}: favori, programme.", "Press and hold a channel: favorite, schedule."))
                    .font(Theme.body(13)).foregroundStyle(Theme.textFaint)
                    .padding(.bottom, Theme.s(4))
            }
        }
    }

    /// `title` : le titre défile avec la liste.
    private func channelRows(_ list: [LiveChannel], _ favorites: Bool, title: String? = nil) -> some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: Theme.s(8)) {
                if let title { listHeader(title, list, favorites) }
                ForEach(list) { ch in
                    HStack(spacing: 4) {
                        Button { app.play(channel: ch, in: list) } label: { ChannelRow(channel: ch) }
                            .buttonStyle(FluxButtonStyle(focusScale: 1.02, cornerRadius: 14))
                            .channelMenu(ch, order: favorites) { schedule = ch }
                        #if os(iOS)
                        FavoriteStar(channel: ch)
                        #endif
                    }
                }
            }
            // La chaîne choisie à la télécommande grandit un peu : son contour a la place de rester entier
            .padding(.horizontal, useSidebar ? Theme.s(8) : Theme.pagePadding)
            .padding(.trailing, useSidebar ? Theme.pagePadding : 0)
            .padding(.vertical, Theme.s(10))
        }
        .id(selection)
    }
}

/// Programme d'une chaîne, en page entière.
struct ScheduleView: View {
    @EnvironmentObject private var app: AppModel
    let channel: LiveChannel

    var body: some View {
        DayGuide(channel: channel, onWatch: { app.watch(channel) }, onReplay: { app.replay($0, of: channel) })
            .padding(.horizontal, max(Theme.pagePadding - Theme.s(6), 0))
            .frame(maxWidth: Theme.s(760))
            .frame(maxWidth: .infinity)
            .fluxScreen()
            .screenTitle(channel.name)
            .tvFullPage(fillsTop: true)
    }
}

#if os(iOS)
/// Étoile au bout d'une ligne de chaîne.
struct FavoriteStar: View {
    @EnvironmentObject private var app: AppModel
    let channel: LiveChannel

    var body: some View {
        let on = app.library.isFavorite(channel.id)
        Button { app.toggleFavorite(channel.ref(group: app.categoryName(channel.categoryId))) } label: {
            Image(systemName: on ? "star.fill" : "star")
                .font(.system(size: 17, weight: .semibold))
                .foregroundStyle(on ? Theme.gold : Theme.textFaint)
                .frame(width: 44, height: 44)
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(on ? T("Retirer des favoris", "Remove from favorites") : T("Ajouter aux favoris", "Add to favorites"))
    }
}
#endif

// ───────────────────────────── Appui long sur une chaîne ─────────────────────────────

extension View {
    /// Favori, programme (`onSchedule`), et place parmi les favoris (`order`).
    func channelMenu(_ channel: LiveChannel, order: Bool = false, onSchedule: (() -> Void)? = nil) -> some View {
        modifier(ChannelMenu(channel: channel, order: order, onSchedule: onSchedule))
    }
}

private struct ChannelMenu: ViewModifier {
    @EnvironmentObject private var app: AppModel
    let channel: LiveChannel
    let order: Bool
    let onSchedule: (() -> Void)?

    func body(content: Content) -> some View {
        content.contextMenu {
            let on = app.library.isFavorite(channel.id)
            Button { app.toggleFavorite(channel.ref(group: app.categoryName(channel.categoryId))) } label: {
                Label(on ? T("Retirer des favoris", "Remove from favorites") : T("Ajouter aux favoris", "Add to favorites"), systemImage: on ? "star.slash" : "star")
            }
            if let onSchedule {
                Button(action: onSchedule) { Label(T("Programme du jour", "Today’s schedule"), systemImage: "calendar") }
            }
            if order && on {
                Button { move(-1) } label: { Label(T("Monter dans les favoris", "Move up in favorites"), systemImage: "arrow.up") }
                Button { move(1) } label: { Label(T("Descendre dans les favoris", "Move down in favorites"), systemImage: "arrow.down") }
                Button { move(-app.library.data.favorites.count) } label: { Label(T("Mettre en premier", "Move to the top"), systemImage: "arrow.up.to.line") }
            }
        }
    }

    /// Parmi les chaînes affichées (celles qui sont masquées ou absentes ne comptent pas).
    private func move(_ delta: Int) {
        app.library.moveFavorite(channel.id, by: delta) { ref in ref.kind == .live && app.channel(withId: ref.id) != nil }
    }
}
