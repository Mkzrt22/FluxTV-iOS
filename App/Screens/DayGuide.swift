import SwiftUI

/// Programme d'une chaîne, jour par jour : ce qui est passé se revoit, ce qui vient peut être rappelé.
struct DayGuide: View {
    @EnvironmentObject private var app: AppModel
    let channel: LiveChannel
    /// Programme qu'on est en train de revoir.
    var playing: Programme?
    let onWatch: () -> Void
    let onReplay: (Programme) -> Void

    @State private var programmes: [Programme]?
    @State private var gap = GuideGap.notListed
    @State private var day = Calendar.current.startOfDay(for: Date())
    @State private var opened: Programme?
    /// Dernier programme ouvert : la liste revient dessus.
    @State private var last: Programme?
    @FocusState private var focused: Date?

    var body: some View {
        Group {
            if let opened {
                ScrollView {
                    VStack(alignment: .leading, spacing: Theme.s(16)) {
                        ActionRow(title: T("Programme du jour", "Today’s schedule"), icon: "chevron.left") { self.opened = nil }
                        ProgrammeCard(channel: channel, programme: opened, onWatch: onWatch, onReplay: onReplay)
                    }
                    .padding(Theme.s(6))
                }
            } else if let all = programmes {
                if all.isEmpty {
                    if gap == .unavailable {
                        StateMessage(systemImage: "calendar", title: gap.title, message: gap.advice, actionTitle: T("Réessayer", "Retry")) { Task { await load() } }
                    } else {
                        StateMessage(systemImage: "calendar", title: gap.title, message: gap.advice).tvReadable()
                    }
                } else {
                    list(all)
                }
            } else {
                LoadingView(text: T("Chargement du programme…", "Loading schedule…")).tvAnchor()
            }
        }
        .task(id: channel.id) { await load() }
        #if os(tvOS)
        // Menu referme d'abord le détail
        .onExitCommand(perform: opened == nil ? nil : { opened = nil })
        #endif
    }

    /// Jours pour lesquels le guide dit quelque chose.
    private func days(_ all: [Programme]) -> [Date] {
        let cal = Calendar.current
        return Set(all.map { cal.startOfDay(for: $0.start) }).union([cal.startOfDay(for: Date())]).sorted()
    }

    private func list(_ all: [Programme]) -> some View {
        let days = days(all), end = Calendar.current.date(byAdding: .day, value: 1, to: day) ?? day
        let shown = all.filter { $0.stop > day && $0.start < end }
        return VStack(alignment: .leading, spacing: Theme.s(8)) {
            if days.count > 1 {
                ScrollViewReader { proxy in
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: Theme.s(8)) {
                            ForEach(days, id: \.self) { d in dayChip(d).id(d) }
                        }
                        .padding(.vertical, Theme.s(6)).padding(.horizontal, Theme.s(6))
                    }
                    .onAppear { proxy.scrollTo(day, anchor: .center) }
                }
                .tvFocusSection()
            }
            ScrollViewReader { proxy in
                ScrollView {
                    LazyVStack(spacing: Theme.s(6)) {
                        if shown.isEmpty {
                            Text(GuideGap.notListed.title).font(Theme.body(14)).foregroundStyle(Theme.textDim).padding(.vertical, Theme.s(24))
                        }
                        ForEach(shown, id: \.start) { p in
                            Button { opened = p; last = p } label: { ProgrammeRow(channel: channel, programme: p, playing: p == playing) }
                                .buttonStyle(FluxButtonStyle(focusScale: 1.02, cornerRadius: 14))
                                .focused($focused, equals: p.start)
                                .id(p.start)
                        }
                    }
                    .padding(Theme.s(6))
                }
                .onAppear { center(shown, proxy) }
                .onChange(of: day) { _, _ in center(shown, proxy) }
            }
            .id(day)
            .tvFocusSection()
        }
    }

    /// Le programme en cours d'abord sous les yeux ; au retour d'un détail, celui qu'on vient de lire.
    private func center(_ shown: [Programme], _ proxy: ScrollViewProxy) {
        guard let p = shown.first(where: { $0 == last }) ?? shown.first(where: { $0 == playing || (playing == nil && $0.isNow()) })
                ?? shown.first(where: { $0.isNow() }) ?? shown.first else { return }
        proxy.scrollTo(p.start, anchor: .center)
        focused = p.start
    }

    private func dayChip(_ d: Date) -> some View {
        let selected = d == day
        return Button { day = d } label: {
            Text(Format.dayTitle(d)).font(Theme.label(14)).lineLimit(1)
                .foregroundStyle(selected ? Color.white : Theme.textDim)
                .padding(.horizontal, Theme.s(14)).padding(.vertical, Theme.s(9))
                .background(Capsule().fill(selected ? AnyShapeStyle(Theme.accentGradient) : AnyShapeStyle(Color.white.opacity(0.08))))
                .contentShape(Capsule())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.06, cornerRadius: 40))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    private func load() async {
        guard let repo = app.repo else { return }
        programmes = nil
        opened = nil
        last = nil
        let today = Calendar.current.startOfDay(for: Date())
        let past = channel.hasReplay ? min(channel.archiveDays, Catchup.maxDays) : 0
        let list = await repo.programmes(for: channel, from: today.addingTimeInterval(-Double(past) * 86_400), to: today.addingTimeInterval(8 * 86_400))
        if list.isEmpty { gap = await repo.guideGap(for: channel) }
        if Task.isCancelled { return }
        day = playing.map { Calendar.current.startOfDay(for: $0.start) } ?? today
        programmes = list
    }
}

/// Programme dans une liste : heure, titre, et ce qu'on peut en faire.
struct ProgrammeRow: View {
    @EnvironmentObject private var app: AppModel
    let channel: LiveChannel
    let programme: Programme
    var playing = false

    var body: some View {
        let live = programme.isNow(), past = programme.isPast(), replay = Catchup.canReplay(channel, programme)
        HStack(alignment: .center, spacing: Theme.s(12)) {
            Text(Format.hour(programme.start)).font(Theme.mono(14)).foregroundStyle(live ? Theme.text : Theme.textDim)
                .frame(minWidth: Theme.s(48), alignment: .leading)
            VStack(alignment: .leading, spacing: Theme.s(4)) {
                Text(programme.title).font(Theme.label(15)).foregroundStyle(past && !replay ? Theme.textFaint : Theme.text).lineLimit(2)
                    .multilineTextAlignment(.leading)
                if live { ProgressLine(value: programme.progress(), color: Theme.onAir, height: 3) }
            }
            Spacer(minLength: 0)
            if playing {
                Badge(text: T("En cours", "Now playing"), style: .accent)
            } else if live {
                Badge(text: T("Direct", "Live"), style: .live)
            } else if app.hasReminder(programme, channel) {
                Image(systemName: "bell.fill").foregroundStyle(Theme.gold).accessibilityLabel(T("Rappel", "Reminder"))
            } else if past && replay {
                Image(systemName: "arrow.counterclockwise").foregroundStyle(Theme.accentBright).accessibilityLabel(T("Replay disponible", "Replay available"))
            }
        }
        .font(.system(size: Theme.s(14), weight: .semibold))
        .padding(.horizontal, Theme.s(12)).padding(.vertical, Theme.s(11))
        .background(RoundedRectangle(cornerRadius: Theme.s(14), style: .continuous).fill(live || playing ? Theme.accent.opacity(0.2) : Color.white.opacity(0.05)))
        .contentShape(Rectangle())
    }
}

/// Un programme : son résumé, et ce qu'on peut en faire (regarder, revoir, être prévenu).
struct ProgrammeCard: View {
    @EnvironmentObject private var app: AppModel
    let channel: LiveChannel
    let programme: Programme
    let onWatch: () -> Void
    let onReplay: (Programme) -> Void

    var body: some View {
        let live = programme.isNow(), past = programme.isPast(), replay = Catchup.canReplay(channel, programme)
        VStack(alignment: .leading, spacing: Theme.s(12)) {
            Eyebrow(text: "\(channel.name) · \(Format.dayTitle(programme.start))")
            Text(programme.title).font(Theme.title(22)).foregroundStyle(.white).fixedSize(horizontal: false, vertical: true)
            HStack(spacing: Theme.s(8)) {
                Text("\(Format.hours(programme)) · \(Format.duration(programme.stop.timeIntervalSince(programme.start)))")
                    .font(Theme.label(14)).foregroundStyle(Theme.textDim)
                if live { Badge(text: T("Direct", "Live"), style: .live) }
            }
            if live { ProgressLine(value: programme.progress(), color: Theme.onAir, height: 4).frame(maxWidth: Theme.s(360)) }
            Text(programme.desc ?? T("Pas de résumé pour ce programme", "No summary for this program"))
                .font(Theme.bodyRegular(15)).foregroundStyle(programme.desc == nil ? Theme.textFaint : Theme.text.opacity(0.9))
                .lineSpacing(Theme.s(3)).fixedSize(horizontal: false, vertical: true)
            if past && !replay {
                Text(T("Pas de replay pour ce programme", "No replay for this program")).font(Theme.body(14)).foregroundStyle(Theme.textDim)
            }
            FlowLayout(spacing: Theme.s(10)) {
                if live { PillButton(title: T("Regarder", "Watch"), systemImage: "play.fill", action: onWatch).takesFocus() }
                if replay {
                    PillButton(title: live ? T("Depuis le début", "From the beginning") : T("Revoir", "Watch again"), systemImage: "arrow.counterclockwise", primary: !live) {
                        onReplay(programme)
                    }
                    .takesFocus(!live)
                }
                if !live && !past {
                    let set = app.hasReminder(programme, channel)
                    PillButton(title: set ? T("Annuler le rappel", "Cancel the reminder") : T("Me prévenir", "Remind me"), systemImage: set ? "bell.slash" : "bell", primary: !set) {
                        app.toggleReminder(programme, channel)
                    }
                    .takesFocus()
                }
                if !live {
                    PillButton(title: T("Regarder la chaîne", "Watch the channel"), systemImage: "tv", primary: false, action: onWatch)
                        .takesFocus(past && !replay)
                }
                let favorite = app.library.isFavorite(channel.id)
                RoundIconButton(systemImage: favorite ? "star.fill" : "star", tint: favorite ? Theme.gold : Theme.text,
                                label: favorite ? T("Retirer des favoris", "Remove from favorites") : T("Ajouter aux favoris", "Add to favorites")) {
                    app.toggleFavorite(channel.ref(group: app.categoryName(channel.categoryId)))
                }
            }
            .padding(.top, Theme.s(4))
            .tvFocusSection()
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}
