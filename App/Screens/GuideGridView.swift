import SwiftUI

/// Place de la télécommande dans la grille.
enum GuideSpot: Hashable {
    case cell(String, Date)
    /// Bord d'une ligne : l'atteindre avance ou recule d'une heure.
    case edge(String, forward: Bool)

    var channel: String {
        switch self {
        case .cell(let id, _), .edge(let id, _): return id
        }
    }
}

/// Guide TV en grille : les chaînes d'une catégorie et leurs programmes, par tranches de quelques heures.
struct GuideGridView: View {
    @EnvironmentObject private var app: AppModel
    @State private var category: String
    @State private var start = GuideWindow.now(0).start
    @State private var now = Date()
    @State private var opened: Opened?
    /// À faire une fois le détail refermé (ouvrir le lecteur par-dessus une fiche encore à l'écran échoue).
    @State private var afterDetail: (() -> Void)?
    @State private var lastSpot: GuideSpot?
    @FocusState private var focus: GuideSpot?

    private struct Opened: Identifiable {
        let channel: LiveChannel
        let programme: Programme
        var id: String { Reminder.id(channel.id, programme.start) }
    }

    init(selection: String?) { _category = State(initialValue: selection ?? LiveView.allId) }

    #if DEBUG
    /// Essais automatiques : le guide s'est bien ouvert.
    static var appeared = false
    #endif

    var body: some View {
        let channels = LiveView.channels(app, category)
        let days = Self.days(channels)
        GeometryReader { g in
            let compact = g.size.width < 560
            let side = compact ? 88 : Theme.s(170)
            let width = max(g.size.width - side - 2 * Self.margin, 100)
            let window = GuideWindow(start: start, length: compact ? 2 * 3600 : 3 * 3600)
            VStack(alignment: .leading, spacing: Theme.s(8)) {
                header(compact, days, window)
                ruler(window, side: side, width: width)
                if channels.isEmpty {
                    StateMessage(systemImage: "tv", title: T("Aucune chaîne dans cette catégorie.", "No channels in this category."))
                } else {
                    grid(channels, days, window, side: side, width: width)
                }
            }
            .padding(.horizontal, Self.margin)
            // Colonnes étroites : au-delà, les titres ne se liraient plus. Le détail d'un programme, lui, suit le réglage de l'iPhone
            .dynamicTypeSize(...DynamicTypeSize.xxLarge)
        }
        .disabled(isCovered)
        .overlay { detailPanel }
        .fluxScreen()
        .screenTitle(T("Guide TV", "TV guide"))
        .tvFullPage(fillsTop: true)
        #if DEBUG
        .onAppear { Self.appeared = true }
        #endif
        #if os(iOS)
        .sheet(item: $opened, onDismiss: runAfterDetail) { o in
            ScrollView { card(o).padding(20) }
                .background(AppBackground())
                .presentationDetents([.medium, .large])
                .preferredColorScheme(.dark)
        }
        #else
        .onExitCommand(perform: opened == nil ? nil : closeDetail)
        #endif
        .onReceive(Timer.publish(every: 30, on: .main, in: .common).autoconnect()) { now = $0 }
        .onChange(of: focus) { _, spot in if case .cell? = spot { lastSpot = spot } }
    }

    private static let margin: CGFloat = Theme.pagePadding > 0 ? 12 : 0

    // ───────────────────────────── Jours et heures ─────────────────────────────

    /// Du plus ancien replay à dans une semaine.
    private static func days(_ channels: [LiveChannel]) -> [Date] {
        let cal = Calendar.current, today = cal.startOfDay(for: Date())
        let past = min(channels.reduce(0) { max($0, $1.hasReplay ? $1.archiveDays : 0) }, Catchup.maxDays)
        return (-past...7).compactMap { cal.date(byAdding: .day, value: $0, to: today) }
    }

    /// Reste entre le premier et le dernier jour. Nil : déjà au bout.
    @discardableResult
    private func show(_ target: Date, _ days: [Date], length: TimeInterval) -> GuideWindow? {
        guard let first = days.first, let last = days.last else { return nil }
        let end = last.addingTimeInterval(86_400 - length)
        let next = GuideWindow(start: min(max(target, first), end), length: length)
        guard next.start != start else { return nil }
        start = next.start
        return next
    }

    /// Le même moment, un autre jour ; aujourd'hui : maintenant.
    private func show(day: Date, _ days: [Date], length: TimeInterval) {
        let cal = Calendar.current
        if cal.isDateInToday(day) { show(Date(), days, length: length); return }
        let time = cal.dateComponents([.hour, .minute], from: start)
        show(cal.date(bySettingHour: time.hour ?? 0, minute: time.minute ?? 0, second: 0, of: day) ?? day, days, length: length)
    }

    private func header(_ compact: Bool, _ days: [Date], _ window: GuideWindow) -> some View {
        let day = Binding(get: { Calendar.current.startOfDay(for: start) }, set: { show(day: $0, days, length: window.length) })
        let layout = compact ? AnyLayout(VStackLayout(alignment: .leading, spacing: 8)) : AnyLayout(HStackLayout(spacing: Theme.s(16)))
        return layout {
            HStack(spacing: Theme.s(8)) {
                #if os(tvOS)
                Text(T("Guide TV", "TV guide")).font(Theme.title(20)).foregroundStyle(Theme.text).padding(.trailing, Theme.s(8))
                #endif
                ChoiceMenu(label: T("Catégorie", "Category"), icon: "square.grid.2x2", values: LiveView.chips(app).map { ($0.id, $0.title) }, selection: $category)
                ChoiceMenu(label: T("Jour", "Day"), icon: "calendar", values: days.map { ($0, Format.dayTitle($0)) }, selection: day)
                if !compact { Spacer(minLength: 0) }
            }
            HStack(spacing: Theme.s(8)) {
                timeButton(T("Maintenant", "Now")) { show(Date(), days, length: window.length) }
                timeButton(T("Ce soir", "Tonight")) {
                    show(Calendar.current.date(bySettingHour: 20, minute: 30, second: 0, of: start) ?? start, days, length: window.length)
                }
                if compact { Spacer(minLength: 0) }
                arrow("chevron.left", T("Une heure plus tôt", "One hour earlier")) { show(start.addingTimeInterval(-3600), days, length: window.length) }
                arrow("chevron.right", T("Une heure plus tard", "One hour later")) { show(start.addingTimeInterval(3600), days, length: window.length) }
            }
        }
        .padding(.top, Theme.s(8))
        .tvFocusSection()
    }

    private func timeButton(_ title: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title).font(Theme.label(14)).foregroundStyle(Theme.text).lineLimit(1)
                .padding(.horizontal, Theme.s(14)).frame(minHeight: Theme.s(40))
                .background(Capsule().fill(Theme.glass))
                .contentShape(Capsule())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.06, cornerRadius: 40))
    }

    private func arrow(_ icon: String, _ label: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: icon).font(.system(size: Theme.s(15), weight: .bold)).foregroundStyle(Theme.text)
                .frame(width: Theme.s(44), height: Theme.s(40))
                .background(Capsule().fill(Theme.glass))
                .contentShape(Capsule())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.06, cornerRadius: 40))
        .accessibilityLabel(label)
    }

    private func ruler(_ window: GuideWindow, side: CGFloat, width: CGFloat) -> some View {
        HStack(spacing: 0) {
            Text(Format.dayTitle(window.start)).font(Theme.label(13)).foregroundStyle(Theme.textDim)
                .lineLimit(1).minimumScaleFactor(0.7)
                .frame(width: side, alignment: .leading)
            ForEach(window.marks, id: \.self) { mark in
                Text(Format.hour(mark)).font(Theme.mono(13)).foregroundStyle(Theme.textDim)
                    .frame(width: width / CGFloat(window.marks.count), alignment: .leading)
            }
        }
        .accessibilityHidden(true)
    }

    // ───────────────────────────── Grille ─────────────────────────────

    /// Trait de l'heure qu'il est.
    private func nowLine(_ x: CGFloat) -> some View {
        Rectangle().fill(Theme.onAir).frame(width: 2).frame(maxHeight: .infinity)
            .offset(x: x)
            .allowsHitTesting(false)
            .accessibilityHidden(true)
    }

    private func grid(_ channels: [LiveChannel], _ days: [Date], _ window: GuideWindow, side: CGFloat, width: CGFloat) -> some View {
        // Peu de chaînes : le trait s'arrête avec la dernière. Longue liste : il couvre l'écran, sans défiler avec elle.
        let line = window.place(now).map { side + width * $0 }
        let short = channels.count <= 30
        return ScrollView {
            LazyVStack(alignment: .leading, spacing: Theme.s(5)) {
                ForEach(channels) { ch in
                    GuideRow(channel: ch, days: days, window: window, side: side, width: width, now: now, focus: $focus,
                             onWatch: { app.play(channel: ch, in: channels) },
                             onOpen: { opened = Opened(channel: ch, programme: $0) },
                             onMove: { show(start.addingTimeInterval($0 ? 3600 : -3600), days, length: window.length) })
                }
            }
            .padding(.vertical, Theme.s(6))
            .overlay(alignment: .topLeading) { if short, let line { nowLine(line) } }
        }
        .id(category)
        .tvFocusSection()
        .overlay(alignment: .topLeading) { if !short, let line { nowLine(line) } }
        #if os(iOS)
        // Glisser de côté : une heure de plus ou de moins
        .simultaneousGesture(DragGesture(minimumDistance: 30).onEnded { v in
            guard abs(v.translation.width) > 60, abs(v.translation.width) > abs(v.translation.height) * 1.5 else { return }
            withAnimation(.easeOut(duration: 0.2)) { _ = show(start.addingTimeInterval(v.translation.width < 0 ? 3600 : -3600), days, length: window.length) }
        })
        #endif
    }

    // ───────────────────────────── Détail d'un programme ─────────────────────────────

    private func card(_ o: Opened) -> some View {
        ProgrammeCard(channel: o.channel, programme: o.programme) {
            leave { app.play(channel: o.channel, in: LiveView.channels(app, category)) }
        } onReplay: { p in
            leave { app.replay(p, of: o.channel) }
        }
    }

    #if os(tvOS)
    private var isCovered: Bool { opened != nil }

    @ViewBuilder private var detailPanel: some View {
        if let o = opened {
            SidePanel(edge: .trailing, title: T("Programme", "Program"), width: 420, onClose: closeDetail) {
                ScrollView { card(o).padding(Theme.s(8)) }
            }
        }
    }

    private func leave(_ action: @escaping () -> Void) {
        closeDetail()
        action()
    }

    private func closeDetail() {
        opened = nil
        let spot = lastSpot
        Task {
            try? await Task.sleep(nanoseconds: 50_000_000)
            focus = spot
        }
    }
    #else
    private var isCovered: Bool { false }
    private var detailPanel: some View { EmptyView() }

    private func leave(_ action: @escaping () -> Void) {
        afterDetail = action
        opened = nil
    }

    private func runAfterDetail() {
        afterDetail?()
        afterDetail = nil
    }
    #endif
}

/// Une chaîne et ses programmes, demandés quand la ligne paraît.
private struct GuideRow: View {
    @EnvironmentObject private var app: AppModel
    let channel: LiveChannel
    let days: [Date]
    let window: GuideWindow
    let side: CGFloat
    let width: CGFloat
    let now: Date
    let focus: FocusState<GuideSpot?>.Binding
    let onWatch: () -> Void
    let onOpen: (Programme) -> Void
    /// Une heure plus tard (true) ou plus tôt ; renvoie la nouvelle fenêtre, nil au bout.
    let onMove: (Bool) -> GuideWindow?
    @State private var programmes: [Programme]?

    private static let height = Theme.s(50)

    private func cells(_ w: GuideWindow) -> [GuideCell] {
        GuideCell.row((programmes ?? []).filter { $0.stop > w.start && $0.start < w.end }, from: w.start, to: w.end)
    }

    var body: some View {
        HStack(spacing: 0) {
            head.frame(width: side, alignment: .leading)
            #if os(tvOS)
            edge(forward: false)
            #endif
            ForEach(cells(window)) { cell($0) }
            #if os(tvOS)
            edge(forward: true)
            #endif
        }
        .frame(height: Self.height)
        .task(id: channel.id) {
            guard let repo = app.repo, let first = days.first, let last = days.last else { return }
            let list = await repo.programmes(for: channel, from: first, to: last.addingTimeInterval(86_400))
            if !Task.isCancelled { programmes = list }
        }
        #if os(tvOS)
        .onChange(of: focus.wrappedValue) { _, spot in
            guard case .edge(channel.id, let forward)? = spot else { return }
            step(forward)
        }
        #endif
    }

    // ───────────────────────────── Chaîne ─────────────────────────────

    @ViewBuilder private var head: some View {
        #if os(tvOS)
        headLabel
        #else
        Button(action: onWatch) { headLabel }.buttonStyle(.plain).channelMenu(channel)
            .accessibilityLabel(T("Regarder ", "Watch ") + channel.name)
        #endif
    }

    private var headLabel: some View {
        let wide = side > Theme.s(120)
        let logo = RemoteImage(url: channel.logo, contentMode: .fit, maxSize: 60, placeholderTitle: channel.name, placeholderIcon: "tv")
            .padding(Theme.s(3))
            .frame(width: Theme.s(wide ? 58 : 50), height: Theme.s(wide ? 40 : 30))
            .background(RoundedRectangle(cornerRadius: Theme.s(8), style: .continuous).fill(Color.white.opacity(0.07)))
            .clipShape(RoundedRectangle(cornerRadius: Theme.s(8), style: .continuous))
        let layout = wide ? AnyLayout(HStackLayout(spacing: Theme.s(10))) : AnyLayout(VStackLayout(alignment: .leading, spacing: 2))
        return layout {
            logo
            Text(channel.name).font(wide ? Theme.label(14) : Theme.label(11)).foregroundStyle(Theme.text)
                .lineLimit(wide ? 2 : 1).multilineTextAlignment(.leading)
        }
        .padding(.trailing, Theme.s(8))
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        .contentShape(Rectangle())
    }

    // ───────────────────────────── Programmes ─────────────────────────────

    private func cell(_ c: GuideCell) -> some View {
        let p = c.programme, live = c.start <= now && now < c.stop, past = c.stop <= now
        let replay = p.map { past && Catchup.canReplay(channel, $0, now: now) } ?? false
        let w = width * c.length / window.length
        // Une case trop étroite pour quelques lettres reste vide, au lieu d'afficher seulement « … ».
        let readable = w > Theme.s(52)
        let title = p?.title ?? (programmes == nil ? T("Chargement…", "Loading…") : T("Pas d’info", "No info"))
        return Button { press(c) } label: {
            VStack(alignment: .leading, spacing: Theme.s(2)) {
                if readable {
                    HStack(spacing: Theme.s(5)) {
                        if replay { Image(systemName: "arrow.counterclockwise").foregroundStyle(Theme.accentBright) }
                        if let p, !past, !live, app.hasReminder(p, channel) { Image(systemName: "bell.fill").foregroundStyle(Theme.gold) }
                        Text(title).foregroundStyle(p == nil ? Theme.textFaint : past && !replay ? Theme.textDim : Theme.text).lineLimit(1)
                    }
                    .font(Theme.label(14))
                }
                if let p, w > Theme.s(100) {
                    Text(Format.hours(p)).font(Theme.body(13)).foregroundStyle(live ? Theme.text.opacity(0.85) : Theme.textDim).lineLimit(1)
                }
            }
            .padding(.horizontal, Theme.s(8))
            .frame(width: max(w - Theme.s(4), 2), height: Self.height, alignment: .leading)
            .background(live ? Theme.accent.opacity(0.32) : Color.white.opacity(past ? 0.035 : 0.075))
            .clipShape(RoundedRectangle(cornerRadius: Theme.s(10), style: .continuous))
            .contentShape(Rectangle())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.02, cornerRadius: 10))
        .focused(focus, equals: .cell(channel.id, c.start))
        .frame(width: w, alignment: .leading)
        .accessibilityLabel(p.map { "\(channel.name), \($0.title), \(Format.hours($0))" } ?? "\(channel.name), \(title)")
        #if os(tvOS)
        .contextMenu { menu(p) }
        #endif
    }

    /// Apple TV : OK met la chaîne tout de suite sur le programme en cours. Sinon, le détail et ce qu'on peut en faire.
    private func press(_ c: GuideCell) {
        let live = c.start <= Date() && Date() < c.stop
        #if os(tvOS)
        if live { return onWatch() }
        #endif
        if let p = c.programme { onOpen(p) } else if live { onWatch() } else { app.showToast(T("Pas d’info à cette heure", "No info at this time")) }
    }

    #if os(tvOS)
    @ViewBuilder private func menu(_ p: Programme?) -> some View {
        if let p { Button { onOpen(p) } label: { Label(T("Voir le programme", "See the program"), systemImage: "info.circle") } }
        Button(action: onWatch) { Label(T("Regarder la chaîne", "Watch the channel"), systemImage: "play.fill") }
        let on = app.library.isFavorite(channel.id)
        Button { app.toggleFavorite(channel.ref(group: app.categoryName(channel.categoryId))) } label: {
            Label(on ? T("Retirer des favoris", "Remove from favorites") : T("Ajouter aux favoris", "Add to favorites"), systemImage: on ? "star.slash" : "star")
        }
    }

    // ───────────────────────────── Bords : une heure de plus ou de moins ─────────────────────────────

    /// Bande étroite au bout de la ligne, seulement là où se trouve la télécommande.
    private func edge(forward: Bool) -> some View {
        Color.white.opacity(0.01).frame(width: 2)
            .focusable(focus.wrappedValue?.channel == channel.id)
            .focused(focus, equals: .edge(channel.id, forward: forward))
            .accessibilityHidden(true)
    }

    /// La télécommande continue sur le programme qui vient d'apparaître.
    private func step(_ forward: Bool) {
        let seam = forward ? window.end : window.start.addingTimeInterval(-1)
        let next = onMove(forward)
        let shown = cells(next ?? window)
        let target = shown.first { $0.start <= seam && seam < $0.stop } ?? (forward ? shown.last : shown.first)
        Task {
            try? await Task.sleep(nanoseconds: 50_000_000)
            focus.wrappedValue = .cell(channel.id, target?.start ?? window.start)
        }
    }
    #endif
}
