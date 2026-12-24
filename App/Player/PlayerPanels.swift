import SwiftUI
import UIKit

/// Panneau sur un côté de l'écran ; toucher à côté le ferme.
struct SidePanel<Content: View>: View {
    let edge: HorizontalEdge
    let title: String
    var width: CGFloat = 380
    let onClose: () -> Void
    @ViewBuilder let content: () -> Content

    var body: some View {
        GeometryReader { g in
            HStack(spacing: 0) {
                if edge == .trailing { outside }
                VStack(alignment: .leading, spacing: Theme.s(10)) {
                    HStack(spacing: Theme.s(10)) {
                        Text(title).font(Theme.title(20)).foregroundStyle(.white).lineLimit(1)
                        Spacer(minLength: 0)
                        #if os(iOS)
                        RoundIconButton(systemImage: "xmark", label: T("Fermer", "Close"), action: onClose)
                        #endif
                    }
                    content()
                }
                .padding(Theme.s(16))
                .frame(width: min(Theme.s(width), g.size.width * 0.94))
                .frame(maxHeight: .infinity, alignment: .top)
                .background(Theme.abyss.opacity(0.95).ignoresSafeArea())
                .tvFocusSection()
                if edge == .leading { outside }
            }
        }
        .accessibilityAddTraits(.isModal)
    }

    private var outside: some View {
        Color.black.opacity(0.001)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .contentShape(Rectangle())
            #if os(iOS)
            .onTapGesture(perform: onClose)
            #endif
            .accessibilityHidden(true)
    }
}

// ───────────────────────────── Chaînes ─────────────────────────────

/// Liste des chaînes pendant la lecture, avec le choix de la catégorie.
struct ChannelsPanel: View {
    @EnvironmentObject private var app: AppModel
    @EnvironmentObject private var guide: GuideStore
    @ObservedObject var session: PlayerSession
    /// Chaîne choisie, et la liste où zapper ensuite.
    let onPick: (LiveChannel, [LiveChannel]) -> Void
    let onClose: () -> Void
    /// Catégorie montrée ; vide : la liste où l'on zappe.
    @State private var category = ""
    @FocusState private var focused: String?

    private var currentId: String { session.channel?.id ?? "" }

    private var list: [LiveChannel] {
        if !category.isEmpty { return LiveView.channels(app, category) }
        return session.channels.count > 1 ? session.channels : app.channels()
    }

    private var categories: [CategoryChips.Chip] {
        [CategoryChips.Chip(id: "", title: T("Liste en cours", "Current list"), icon: "play.fill")] + LiveView.chips(app)
    }

    var body: some View {
        #if os(tvOS)
        SidePanel(edge: .leading, title: T("Chaînes", "Channels"), width: 620, onClose: onClose) {
            HStack(alignment: .top, spacing: Theme.s(14)) {
                categoryList.frame(width: Theme.s(210)).tvFocusSection()
                channelList.tvFocusSection()
            }
        }
        #else
        SidePanel(edge: .leading, title: T("Chaînes", "Channels"), onClose: onClose) {
            ChoiceMenu(label: T("Catégorie", "Category"), icon: "square.grid.2x2", values: categories.map { ($0.id, $0.title) }, selection: $category)
            channelList
        }
        #endif
    }

    #if os(tvOS)
    private var categoryList: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: Theme.s(4)) {
                ForEach(categories) { c in
                    Button {
                        category = c.id
                    } label: {
                        Text(c.title).font(c.id == category ? Theme.strong(14) : Theme.body(14)).lineLimit(1)
                            .foregroundStyle(c.id == category ? Theme.text : Theme.textDim)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.horizontal, Theme.s(12)).padding(.vertical, Theme.s(9))
                            .background(RoundedRectangle(cornerRadius: Theme.s(12), style: .continuous).fill(c.id == category ? Theme.glassStrong : .clear))
                    }
                    .buttonStyle(FluxButtonStyle(focusScale: 1.03, cornerRadius: 12))
                }
            }
            .padding(Theme.s(6))
        }
    }
    #endif

    private var channelList: some View {
        let shown = list
        return ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(spacing: Theme.s(6)) {
                    if shown.isEmpty {
                        Text(T("Aucune chaîne dans cette catégorie.", "No channels in this category."))
                            .font(Theme.body(14)).foregroundStyle(Theme.textDim).padding(.vertical, Theme.s(24))
                    }
                    ForEach(shown) { ch in
                        Button { onPick(ch, shown) } label: { row(ch) }
                            .buttonStyle(FluxButtonStyle(focusScale: 1.03, cornerRadius: 14))
                            .focused($focused, equals: ch.id)
                            .id(ch.id)
                            .channelMenu(ch)
                            .onAppear { guide.request(for: ch) }
                    }
                }
                .padding(.vertical, Theme.s(8))
                .padding(.horizontal, Theme.s(6))
            }
            .onAppear {
                proxy.scrollTo(currentId, anchor: .center)
                focused = currentId
            }
            .onChange(of: category) { _, _ in proxy.scrollTo(shown.first { $0.id == currentId }?.id ?? list.first?.id ?? "", anchor: .center) }
        }
    }

    private func row(_ ch: LiveChannel) -> some View {
        let now = guide.nowNext(ch).now
        let playing = ch.id == currentId
        return HStack(spacing: Theme.s(12)) {
            Text(ch.num > 0 ? String(ch.num) : "").font(Theme.mono(13)).foregroundStyle(Theme.textFaint)
                .lineLimit(1).minimumScaleFactor(0.6).frame(width: Theme.s(34), alignment: .trailing)
            RemoteImage(url: ch.logo, contentMode: .fit, maxSize: 60, placeholderTitle: ch.name, placeholderIcon: "tv")
                .padding(Theme.s(4))
                .frame(width: Theme.s(56), height: Theme.s(38))
                .background(RoundedRectangle(cornerRadius: Theme.s(8)).fill(Color.white.opacity(0.08)))
                .clipShape(RoundedRectangle(cornerRadius: Theme.s(8)))
            VStack(alignment: .leading, spacing: Theme.s(2)) {
                HStack(spacing: Theme.s(6)) {
                    Text(ch.name).font(Theme.label(14)).foregroundStyle(playing ? Theme.accentBright : Theme.text).lineLimit(1)
                    if app.library.isFavorite(ch.id) {
                        Image(systemName: "star.fill").font(.system(size: Theme.s(11))).foregroundStyle(Theme.gold).accessibilityLabel(T("Favori", "Favorite"))
                    }
                }
                if let now {
                    Text(now.title).font(Theme.body(13)).foregroundStyle(Theme.textDim).lineLimit(1)
                }
            }
            Spacer(minLength: 0)
            if playing { Badge(text: T("En cours", "Now playing"), style: .live) }
        }
        .padding(.horizontal, Theme.s(10))
        .padding(.vertical, Theme.s(8))
        .background(RoundedRectangle(cornerRadius: Theme.s(14), style: .continuous).fill(playing ? Theme.accent.opacity(0.22) : Color.white.opacity(0.05)))
        .contentShape(Rectangle())
    }
}

// ───────────────────────────── Options ─────────────────────────────

/// Son, sous-titres, image, vitesse, mise en veille… Le même panneau sur iPhone, iPad et Apple TV.
struct OptionsPanel: View {
    @EnvironmentObject private var app: AppModel
    @ObservedObject var session: PlayerSession
    @ObservedObject var engine: VideoEngine
    /// Apple TV : les boutons que l'iPhone montre sous l'image.
    let actions: [PlayerAction]
    @Binding var showsInfo: Bool
    let onClose: () -> Void

    private var item: PlayItem { session.item }

    var body: some View {
        SidePanel(edge: .trailing, title: T("Options", "Options"), width: 400, onClose: onClose) {
            ScrollView {
                VStack(alignment: .leading, spacing: Theme.s(10)) {
                    #if os(tvOS)
                    ForEach(actions) { a in ActionRow(title: a.title, icon: a.icon, action: a.run).takesFocus(a.id == actions.first?.id) }
                    #endif
                    audio
                    subtitles
                    section(T("Image", "Picture"))
                    ChoiceChips(values: AspectMode.allCases, selected: engine.aspect, label: \.label, takesFocus: actions.isEmpty) { engine.setAspect($0) }
                    if !item.isLive {
                        section(T("Vitesse", "Speed"))
                        ChoiceChips(values: PlaybackSpeed.all, selected: session.speed, label: PlaybackSpeed.label) { session.setSpeed($0) }
                    }
                    sleep
                    section(T("Plus", "More"))
                    ActionRow(title: showsInfo ? T("Cacher les infos techniques", "Hide technical info") : T("Infos techniques", "Technical info"), icon: "info.circle") {
                        showsInfo.toggle()
                        onClose()
                    }
                    #if os(iOS)
                    if !item.url.isFileURL {
                        ForEach(OtherPlayer.allCases, id: \.self) { p in
                            ActionRow(title: T("Ouvrir dans \(p.name)", "Open in \(p.name)", "Abrir no \(p.name)"), icon: "arrow.up.forward.app") { openElsewhere(p) }
                        }
                    }
                    #endif
                }
                .padding(.horizontal, Theme.s(6))
                .padding(.vertical, Theme.s(8))
            }
        }
    }

    private func section(_ title: String) -> some View { Eyebrow(text: title, color: Theme.textDim).padding(.top, Theme.s(12)) }

    @ViewBuilder private var audio: some View {
        let tracks = session.audioChoices
        if !tracks.isEmpty {
            section("Audio")
            ForEach(tracks) { t in
                ChoiceRow(title: t.title, selected: t.id == engine.currentAudio) { session.selectAudio(t.id) }
            }
        }
    }

    @ViewBuilder private var subtitles: some View {
        let tracks = session.subtitleChoices
        if !tracks.isEmpty {
            section(T("Sous-titres", "Subtitles"))
            ForEach(tracks) { t in
                ChoiceRow(title: t.title, selected: t.id == engine.currentSubtitle || (t.id < 0 && engine.currentSubtitle < 0)) { session.selectSubtitle(t.id) }
            }
            let style = app.settings.subtitleStyle
            section(T("Taille des sous-titres", "Subtitle size"))
            ChoiceChips(values: SubtitleSize.allCases, selected: style.size, label: \.label) {
                session.setSubtitleStyle(SubtitleStyle(size: $0, background: style.background))
            }
            section(T("Fond des sous-titres", "Subtitle background"))
            ChoiceChips(values: [false, true], selected: style.background, label: { $0 ? T("Sombre", "Dark") : T("Aucun", "None") }) {
                session.setSubtitleStyle(SubtitleStyle(size: style.size, background: $0))
            }
        }
    }

    @ViewBuilder private var sleep: some View {
        let end: [SleepTimer.Choice?] = item.isLive && session.programme != nil ? [.endOfProgramme] : []
        section(T("Mise en veille", "Sleep timer"))
        ChoiceChips(values: [nil] + SleepTimer.minutes.map { .minutes($0) } + end, selected: app.sleepTimer?.choice, label: Self.sleepLabel) {
            app.setSleepTimer($0, programme: session.programme)
        }
        if let end = app.sleepTimer?.end {
            Text(T("Arrêt du lecteur à \(Format.hour(end))", "Player stops at \(Format.hour(end))", "O player para às \(Format.hour(end))"))
                .font(Theme.body(13)).foregroundStyle(Theme.textDim)
        }
    }

    private static func sleepLabel(_ choice: SleepTimer.Choice?) -> String {
        switch choice {
        case nil: return T("Désactivée", "Off")
        case .minutes(let m)?: return "\(m) min"
        case .endOfProgramme?: return T("Fin du programme", "End of program")
        }
    }

    #if os(iOS)
    /// La vidéo passe à l'autre app : celle-ci s'arrête (beaucoup d'abonnements n'acceptent qu'un écran à la fois).
    private func openElsewhere(_ player: OtherPlayer) {
        guard let link = player.link(item.url) else { return }
        UIApplication.shared.open(link) { opened in
            if opened { session.close() } else { app.showToast(T("\(player.name) n’est pas installé sur cet appareil", "\(player.name) isn’t installed on this device", "O \(player.name) não está instalado neste dispositivo"), isError: true) }
        }
    }
    #endif
}

#if os(iOS)
/// Autres lecteurs, ouverts par leur adresse. (Pas la feuille de partage : l'adresse de la vidéo contient le compte.)
private enum OtherPlayer: CaseIterable {
    case vlc, infuse

    var name: String { self == .vlc ? "VLC" : "Infuse" }

    func link(_ url: URL) -> URL? {
        guard let address = url.absoluteString.addingPercentEncoding(withAllowedCharacters: .alphanumerics) else { return nil }
        return URL(string: (self == .vlc ? "vlc-x-callback://x-callback-url/stream?url=" : "infuse://x-callback-url/play?url=") + address)
    }
}
#endif

// ───────────────────────────── Choix ─────────────────────────────

/// Choix dans une liste, coché ou non.
struct ChoiceRow: View {
    let title: String
    let selected: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: Theme.s(10)) {
                Image(systemName: selected ? "checkmark.circle.fill" : "circle").foregroundStyle(selected ? Theme.accentBright : Theme.textFaint)
                Text(title).foregroundStyle(.white).lineLimit(2).multilineTextAlignment(.leading)
                Spacer(minLength: 0)
            }
            .font(Theme.label(15))
            .padding(.horizontal, Theme.s(14)).padding(.vertical, Theme.s(11))
            .background(RoundedRectangle(cornerRadius: Theme.s(12), style: .continuous).fill(selected ? Theme.accent.opacity(0.25) : Color.white.opacity(0.06)))
            .contentShape(Rectangle())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.03, cornerRadius: 12))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

/// Action d'un panneau.
struct ActionRow: View {
    let title: String
    let icon: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: Theme.s(12)) {
                Image(systemName: icon).foregroundStyle(Theme.accentBright).frame(width: Theme.s(24))
                Text(title).foregroundStyle(.white).lineLimit(2).multilineTextAlignment(.leading)
                Spacer(minLength: 0)
            }
            .font(Theme.label(15))
            .padding(.horizontal, Theme.s(14)).padding(.vertical, Theme.s(11))
            .background(RoundedRectangle(cornerRadius: Theme.s(12), style: .continuous).fill(Color.white.opacity(0.06)))
            .contentShape(Rectangle())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.03, cornerRadius: 12))
    }
}

/// Petits choix côte à côte (taille, vitesse, minuterie…).
struct ChoiceChips<Value: Hashable>: View {
    let values: [Value]
    let selected: Value
    let label: (Value) -> String
    /// Apple TV : la télécommande va d'elle-même sur le choix actuel.
    var takesFocus = false
    let action: (Value) -> Void

    var body: some View {
        FlowLayout(spacing: Theme.s(8)) {
            ForEach(values, id: \.self) { v in
                let on = v == selected
                Button { action(v) } label: {
                    Text(label(v)).font(Theme.label(14)).lineLimit(1)
                        .foregroundStyle(on ? Color.white : Theme.textDim)
                        .padding(.horizontal, Theme.s(14)).padding(.vertical, Theme.s(10))
                        .background(Capsule().fill(on ? AnyShapeStyle(Theme.accentGradient) : AnyShapeStyle(Color.white.opacity(0.08))))
                        .contentShape(Capsule())
                }
                .buttonStyle(FluxButtonStyle(focusScale: 1.06, cornerRadius: 40))
                .takesFocus(takesFocus && on)
                .accessibilityAddTraits(on ? .isSelected : [])
            }
        }
        .tvFocusSection()
    }
}
