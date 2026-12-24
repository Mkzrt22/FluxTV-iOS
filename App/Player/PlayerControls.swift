import SwiftUI
import UIKit

/// Commandes par-dessus la vidéo : titre et boutons en haut, programme ou barre d'avancement en bas.
struct PlayerControls: View {
    @EnvironmentObject private var app: AppModel
    @EnvironmentObject private var guide: GuideStore
    @ObservedObject var session: PlayerSession
    let actions: [PlayerAction]
    @Binding var scrubbing: Bool
    /// Un bouton a servi : les commandes restent encore un peu.
    let onUse: () -> Void
    let onOptions: () -> Void
    let onZap: (Int) -> Void
    #if os(iOS)
    @Environment(\.verticalSizeClass) private var height
    @Environment(\.horizontalSizeClass) private var width
    #endif

    private var item: PlayItem { session.item }

    var body: some View {
        ZStack {
            VStack(spacing: 0) {
                LinearGradient(colors: [.black.opacity(0.75), .clear], startPoint: .top, endPoint: .bottom)
                    .frame(height: Theme.s(topShade))
                Spacer()
                LinearGradient(colors: [.clear, .black.opacity(0.85)], startPoint: .top, endPoint: .bottom)
                    .frame(height: Theme.s(220))
            }
            .ignoresSafeArea()
            .allowsHitTesting(false)

            VStack(spacing: Theme.s(12)) {
                topBar
                Spacer()
                #if os(iOS)
                centerButtons
                Spacer()
                #endif
                if item.isLive { liveInfo } else { VodBar(clock: session.clock, target: session.seekTarget, scrubbing: $scrubbing) { session.seek(to: $0) } }
                #if os(iOS)
                actionRow
                #else
                remoteHelp.opacity(helpOnTop ? 0 : 1)
                #endif
            }
            .padding(.horizontal, Theme.pagePadding)
            .padding(.vertical, Theme.s(14))
        }
    }

    // ───────────────────────────── En haut ─────────────────────────────

    #if os(tvOS)
    /// Film sous-titré : VLC écrit le sous-titre tout en bas de l'image, là où est l'aide. Elle passe alors sous le titre
    /// (sa place reste vide en bas : la barre d'avancement ne descend pas sur le sous-titre).
    private var helpOnTop: Bool { !item.isLive && session.showsSubtitle }
    private var topShade: CGFloat { helpOnTop ? 210 : 150 }

    private var remoteHelp: some View { RemoteHelp(isLive: item.isLive, hasPrevious: session.previousChannel != nil) }
    #else
    private let topShade: CGFloat = 150
    #endif

    private var topBar: some View {
        HStack(alignment: .top, spacing: Theme.s(12)) {
            #if os(iOS)
            PlayerButton(icon: "xmark", label: T("Fermer", "Close")) { session.close() }
            #endif
            VStack(alignment: .leading, spacing: Theme.s(3)) {
                Text(item.title).font(Theme.title(20)).foregroundStyle(.white).lineLimit(1).minimumScaleFactor(0.75)
                if let sub = item.subtitle, !sub.isEmpty, !item.isLive {
                    Text(sub).font(Theme.body(14)).foregroundStyle(.white.opacity(0.75)).lineLimit(1)
                }
                #if os(tvOS)
                if helpOnTop { remoteHelp.padding(.top, Theme.s(6)) }
                #endif
            }
            .allowsHitTesting(false)
            Spacer(minLength: 0)
            if let end = app.sleepTimer?.end {
                Label(Format.hour(end), systemImage: "moon.zzz.fill")
                    .font(Theme.label(13)).foregroundStyle(.white.opacity(0.85))
                    .padding(.top, Theme.s(8))
                    .accessibilityLabel(T("Arrêt du lecteur à \(Format.hour(end))", "Player stops at \(Format.hour(end))", "O player para às \(Format.hour(end))"))
            }
            #if os(iOS)
            if session.favorite != nil {
                PlayerButton(icon: session.isFavorite ? "star.fill" : "star", tint: session.isFavorite ? Theme.gold : .white,
                             label: session.isFavorite ? T("Retirer des favoris", "Remove from favorites") : T("Ajouter aux favoris", "Add to favorites")) {
                    session.toggleFavorite()
                    onUse()
                }
            }
            if UIDevice.current.userInterfaceIdiom == .phone {
                let wide = height == .compact
                PlayerButton(icon: wide ? "arrow.down.right.and.arrow.up.left" : "arrow.up.left.and.arrow.down.right",
                             label: wide ? T("Quitter le plein écran", "Exit full screen") : T("Plein écran", "Full screen")) {
                    ScreenTurn.set(landscape: !wide)
                    onUse()
                }
            }
            if width == .regular || height == .compact { ClockLabel().padding(.top, 8) }
            #else
            ClockLabel()
            #endif
        }
    }

    // ───────────────────────────── Au milieu, en bas (iPhone, iPad) ─────────────────────────────

    #if os(iOS)
    private var centerButtons: some View {
        HStack(spacing: 44) {
            if item.isLive {
                PlayerButton(icon: "chevron.up", label: T("Chaîne d’avant dans la liste", "Channel up")) { onZap(-1) }
                    .opacity(session.channels.count > 1 ? 1 : 0)
            } else {
                PlayerButton(icon: "gobackward.10", label: T("Reculer de 10 secondes", "Back 10 seconds")) { session.jump(by: -10); onUse() }
            }
            PlayerButton(icon: session.isPaused ? "play.fill" : "pause.fill", size: 76, label: session.isPaused ? T("Lecture", "Play") : "Pause") {
                session.togglePause()
                onUse()
            }
            if item.isLive {
                PlayerButton(icon: "chevron.down", label: T("Chaîne d’après dans la liste", "Channel down")) { onZap(1) }
                    .opacity(session.channels.count > 1 ? 1 : 0)
            } else {
                PlayerButton(icon: "goforward.10", label: T("Avancer de 10 secondes", "Forward 10 seconds")) { session.jump(by: 10); onUse() }
            }
        }
    }

    private var actionRow: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: 10) {
                ForEach(actions) { a in chip(a.title, a.icon, a.run) }
                chip(T("Options", "Options"), "slider.horizontal.3", onOptions)
            }
        }
        .scrollBounceBehavior(.basedOnSize, axes: .horizontal)
    }

    private func chip(_ title: String, _ icon: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Label(title, systemImage: icon)
                .font(Theme.label(14)).foregroundStyle(.white).lineLimit(1)
                .padding(.horizontal, 14).frame(minHeight: 44)
                .background(Capsule().fill(Color.black.opacity(0.45)))
                .overlay(Capsule().strokeBorder(Color.white.opacity(0.2), lineWidth: 1))
                .contentShape(Capsule())
        }
        .buttonStyle(FluxButtonStyle(cornerRadius: 40, showsRing: false))
    }
    #endif

    // ───────────────────────────── Direct ─────────────────────────────

    private var liveInfo: some View {
        let ch = session.channel
        let nn: (now: Programme?, next: Programme?) = ch.map { guide.nowNext($0) } ?? (nil, nil)
        return HStack(alignment: .center, spacing: Theme.s(16)) {
            RemoteImage(url: item.artwork, contentMode: .fit, maxSize: 90, placeholderTitle: item.title, placeholderIcon: "tv")
                .padding(Theme.s(8))
                .frame(width: Theme.s(96), height: Theme.s(64))
                .background(RoundedRectangle(cornerRadius: Theme.s(12), style: .continuous).fill(Color.white.opacity(0.1)))
                .clipShape(RoundedRectangle(cornerRadius: Theme.s(12), style: .continuous))
            VStack(alignment: .leading, spacing: Theme.s(5)) {
                HStack(spacing: Theme.s(10)) {
                    if let n = ch?.num, n > 0 {
                        Text(String(n)).font(Theme.strong(13)).foregroundStyle(Theme.text)
                            .padding(.horizontal, Theme.s(7)).padding(.vertical, Theme.s(2))
                            .background(RoundedRectangle(cornerRadius: Theme.s(6)).fill(Theme.accent.opacity(0.35)))
                    }
                    Badge(text: T("Direct", "Live"), style: .live)
                    ForEach(ch?.badges ?? [], id: \.self) { Badge(text: $0) }
                }
                Text(nn.now?.title ?? item.title)
                    .font(Theme.title(19)).foregroundStyle(.white).lineLimit(1)
                if let now = nn.now {
                    HStack(spacing: Theme.s(10)) {
                        Text(Format.hour(now.start)).font(Theme.mono(13)).foregroundStyle(.white.opacity(0.8))
                        ProgressLine(value: now.progress(), color: Theme.onAir, height: 3)
                        Text(Format.hour(now.stop)).font(Theme.mono(13)).foregroundStyle(.white.opacity(0.8))
                    }
                    .frame(maxWidth: Theme.s(520))
                }
                if let next = nn.next {
                    Text(T("Ensuite  ", "Next  ") + "\(Format.hour(next.start))  \(next.title)")
                        .font(Theme.body(13)).foregroundStyle(.white.opacity(0.75)).lineLimit(1)
                }
            }
            Spacer(minLength: 0)
        }
        .allowsHitTesting(false)
    }
}

// ───────────────────────────── Éléments ─────────────────────────────

/// Bouton rond posé sur la vidéo : fond sombre, lisible aussi sur une image claire.
struct PlayerButton: View {
    let icon: String
    var tint: Color = .white
    var size: CGFloat = 46
    let label: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: icon)
                .font(.system(size: size * 0.38, weight: .bold))
                .foregroundStyle(tint)
                .frame(width: size, height: size)
                .background(Circle().fill(Color.black.opacity(0.45)))
                .overlay(Circle().strokeBorder(Color.white.opacity(0.2), lineWidth: 1))
                .contentShape(Circle())
        }
        .buttonStyle(FluxButtonStyle(cornerRadius: 40, showsRing: false))
        .accessibilityLabel(label)
    }
}

/// Barre d'avancement d'un film : à part, car elle se redessine plusieurs fois par seconde.
private struct VodBar: View {
    @ObservedObject var clock: PlaybackClock
    /// Endroit visé pendant une avance rapide.
    let target: Double?
    @Binding var scrubbing: Bool
    let onSeek: (Double) -> Void
    @State private var finger: Double = 0

    var body: some View {
        let shown = scrubbing ? finger : target ?? clock.time
        VStack(spacing: Theme.s(8)) {
            #if os(iOS)
            if clock.duration > 0 {
                Slider(value: Binding(get: { shown }, set: { finger = $0 }),
                       in: 0...max(1, clock.duration),
                       onEditingChanged: { editing in
                           if editing {
                               finger = clock.time
                               scrubbing = true
                           } else {
                               onSeek(finger)
                               scrubbing = false
                           }
                       })
                    .tint(Theme.accentBright)
                    .accessibilityLabel(T("Position dans la vidéo", "Position in the video"))
                    .accessibilityValue(Format.clock(shown))
            }
            #else
            ProgressLine(value: clock.duration > 0 ? shown / clock.duration : 0, color: Theme.accentBright, height: 6)
            #endif
            HStack {
                Text(Format.clock(shown))
                Spacer()
                if clock.duration > 0 { Text("−" + Format.clock(max(0, clock.duration - shown))) }
            }
            .font(Theme.mono(13)).foregroundStyle(.white.opacity(0.9))
            .allowsHitTesting(false)
        }
    }
}

/// Heure courante.
struct ClockLabel: View {
    var body: some View {
        TimelineView(.periodic(from: .now, by: 20)) { context in
            Text(Format.hour(context.date))
                .font(Theme.display(20))
                .foregroundStyle(.white)
                .monospacedDigit()
        }
    }
}

#if os(tvOS)
/// Touches de la télécommande, en bas du lecteur.
private struct RemoteHelp: View {
    let isLive: Bool
    let hasPrevious: Bool

    private var keys: [(icon: String, text: String)] {
        if !isLive {
            return [("chevron.left.chevron.right", T("avancer, reculer", "seek")), ("button.programmable", T("pause", "pause")), ("chevron.down", T("audio, sous-titres, options", "audio, subtitles, options"))]
        }
        return [("chevron.up.chevron.down", T("changer de chaîne", "change channel")), ("button.programmable", T("liste des chaînes", "channel list")),
                ("chevron.right", T("programme", "schedule"))] + (hasPrevious ? [("chevron.left", T("chaîne précédente", "previous channel"))] : [])
            + [("playpause.fill", T("audio, sous-titres, options", "audio, subtitles, options"))]
    }

    var body: some View {
        HStack(spacing: Theme.s(20)) {
            ForEach(keys, id: \.icon) { key in
                HStack(spacing: Theme.s(6)) {
                    Image(systemName: key.icon).foregroundStyle(.white)
                    Text(key.text).foregroundStyle(.white.opacity(0.7))
                }
            }
            Spacer(minLength: 0)
        }
        .font(Theme.body(13))
        .lineLimit(1)
        .accessibilityHidden(true)
    }
}
#endif

#if os(iOS)
/// Bouton plein écran de l'iPhone : tourne l'image, même si l'orientation est verrouillée.
@MainActor
enum ScreenTurn {
    private static var turned = false

    static func set(landscape: Bool) {
        turned = landscape
        let scene = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }.first { $0.activationState == .foregroundActive }
        scene?.requestGeometryUpdate(.iOS(interfaceOrientations: landscape ? .landscapeRight : .portrait))
    }

    /// Lecteur fermé : l'app revient comme elle était.
    static func undo() { if turned { set(landscape: false) } }
}
#endif

/// Radio, ou chaîne sans image : son logo, son nom et le programme en cours.
struct RadioScreen: View {
    @EnvironmentObject private var guide: GuideStore
    @ObservedObject var session: PlayerSession

    var body: some View {
        let item = session.item
        ZStack {
            AppBackground()
            VStack(spacing: Theme.s(14)) {
                RemoteImage(url: item.artwork, contentMode: .fit, maxSize: 260, placeholderTitle: item.title, placeholderIcon: "radio")
                    .padding(Theme.s(24))
                    .frame(width: Theme.s(230), height: Theme.s(180))
                    .background(RoundedRectangle(cornerRadius: Theme.s(28), style: .continuous).fill(Color.white.opacity(0.08)))
                    .clipShape(RoundedRectangle(cornerRadius: Theme.s(28), style: .continuous))
                Text(item.title).font(Theme.display(26)).foregroundStyle(.white).multilineTextAlignment(.center).lineLimit(2)
                if let now = session.programme?.title { Text(now).font(Theme.body(15)).foregroundStyle(Theme.textDim).lineLimit(1) }
                Image(systemName: "waveform")
                    .font(.system(size: Theme.s(26), weight: .semibold)).foregroundStyle(Theme.accentBright)
                    .symbolEffect(.variableColor.iterative, isActive: session.phase == .playing && !session.isPaused)
                    .accessibilityHidden(true)
            }
            .padding(Theme.s(24))
        }
        .allowsHitTesting(false)
    }
}

/// Image, codecs, débit : pour comprendre une chaîne qui saccade.
struct TechnicalInfo: View {
    let engine: VideoEngine

    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { _ in
            VStack(alignment: .leading, spacing: Theme.s(4)) {
                ForEach(engine.mediaInfo.lines) { line in
                    HStack(spacing: Theme.s(10)) {
                        Text(line.title).foregroundStyle(.white.opacity(0.7)).frame(width: Theme.s(120), alignment: .leading)
                        Text(line.value).foregroundStyle(.white)
                    }
                }
            }
            .font(Theme.mono(13))
            .padding(Theme.s(12))
            .background(RoundedRectangle(cornerRadius: Theme.s(12), style: .continuous).fill(Color.black.opacity(0.65)))
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .padding(.horizontal, Theme.pagePadding)
        .padding(.top, Theme.s(76))
        .allowsHitTesting(false)
    }
}
