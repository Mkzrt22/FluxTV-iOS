import SwiftUI
import UIKit
import Combine

/// Surface vidéo (la vue de VLC), recadrée à chaque changement de taille (rotation).
struct VideoSurface: UIViewRepresentable {
    let engine: VideoEngine

    func makeUIView(context: Context) -> SurfaceView {
        let v = SurfaceView()
        v.backgroundColor = .black
        v.onLayout = { [weak engine] in engine?.applyAspect() }
        engine.view.frame = v.bounds
        engine.view.autoresizingMask = [.flexibleWidth, .flexibleHeight]
        v.addSubview(engine.view)
        return v
    }

    func updateUIView(_ uiView: SurfaceView, context: Context) {}

    final class SurfaceView: UIView {
        var onLayout: (() -> Void)?
        private var lastSize = CGSize.zero
        override func layoutSubviews() {
            super.layoutSubviews()
            if bounds.size != lastSize {
                lastSize = bounds.size
                onLayout?()
            }
        }
    }
}

/// Lecteur plein écran : direct (zapping, programme en cours) et vidéo à la demande.
struct PlayerView: View {
    @EnvironmentObject private var app: AppModel
    @EnvironmentObject private var guide: GuideStore
    @Environment(\.scenePhase) private var scenePhase
    @StateObject private var session: PlayerSession

    @State private var controlsVisible = true
    @State private var panel: Panel?
    @State private var hideTask: Task<Void, Never>?
    @State private var scrubbing = false
    @State private var seekFlash: String?
    #if os(tvOS)
    @FocusState private var catcherFocused: Bool
    #endif

    enum Panel { case channels, options }

    init(request: PlayerRequest, app: AppModel) {
        _session = StateObject(wrappedValue: PlayerSession(request: request, app: app))
    }

    private var item: PlayItem { session.item }
    private var engine: VideoEngine { session.engine }
    private var isPlaying: Bool { session.phase == .playing && !session.isPaused }
    private var showsError: Bool { session.failureMessage != nil }

    var body: some View {
        ZStack {
            Color.black.ignoresSafeArea()
            VideoSurface(engine: engine).ignoresSafeArea()

            #if os(tvOS)
            remoteCatcher
            #else
            // Toucher l'image affiche ou masque les commandes
            Color.clear
                .contentShape(Rectangle())
                .ignoresSafeArea()
                .onTapGesture { toggleControls() }
            #endif

            statusLayer

            if controlsVisible && panel == nil && session.upNext == nil {
                controlsLayer.transition(.opacity)
            }
            if let flash = seekFlash {
                Text(flash)
                    .font(Theme.title(20))
                    .foregroundStyle(.white)
                    .padding(.horizontal, Theme.s(18)).padding(.vertical, Theme.s(10))
                    .background(.ultraThinMaterial, in: Capsule())
                    .transition(.opacity)
            }
            if panel == .channels {
                ChannelPanel(channels: session.channels, currentId: item.ref.id, onPick: { pick($0) }, onClose: { closePanel() })
                    .transition(.move(edge: .leading).combined(with: .opacity))
            }
            #if os(tvOS)
            if panel == .options {
                OptionsPanel(engine: engine, onClose: { closePanel() })
                    .transition(.move(edge: .trailing).combined(with: .opacity))
            }
            #endif
            if let next = session.upNext {
                UpNextCard(episode: next, countdown: session.countdown,
                           onPlay: { playNext() }, onCancel: { session.cancelUpNext() })
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }
        }
        .animation(.easeInOut(duration: 0.25), value: controlsVisible)
        .animation(.spring(response: 0.35, dampingFraction: 0.85), value: panel)
        .animation(.easeOut(duration: 0.2), value: seekFlash)
        .preferredColorScheme(.dark)
        .onAppear { start() }
        .onDisappear { hideTask?.cancel(); session.finish() }
        .onChange(of: scenePhase) { _, phase in
            switch phase {
            case .background: session.leave()
            case .active: session.comeBack()
            default: session.saveNow()
            }
        }
        #if os(iOS)
        .statusBarHidden(true)
        .persistentSystemOverlays(.hidden)
        #endif
        #if os(tvOS)
        // Le message d'erreur ou la carte disparaît : la télécommande revient au lecteur
        .onChange(of: showsError) { _, shown in if !shown { focusPlayer() } }
        .onChange(of: session.upNext) { _, next in if next == nil { focusPlayer() } }
        .onPlayPauseCommand {
            // Direct : la pause n'a pas d'intérêt, ⏯ ouvre l'audio et les sous-titres
            if item.isLive { openPanel(.options) } else { session.togglePause(); showControls() }
        }
        .onExitCommand { onExit() }
        #endif
    }

    // ───────────────────────────── Couches ─────────────────────────────

    @ViewBuilder private var statusLayer: some View {
        if let message = session.failureMessage {
            ErrorCard(message: message, onRetry: { session.retry() }, onClose: { session.close() })
        } else if session.phase != .playing, !session.isPaused, session.upNext == nil {
            VStack(spacing: Theme.s(14)) {
                ProgressView().tint(.white).scaleEffect(1.4 * Theme.scale)
                if let text = waitingText { Text(text).font(Theme.label(14)).foregroundStyle(.white.opacity(0.85)) }
            }
            .shadow(color: .black.opacity(0.6), radius: 8)
            .allowsHitTesting(false)
        }
    }

    private var waitingText: String? {
        switch session.phase {
        case .opening: return item.isLive ? T("Ouverture de \(item.title)…", "Opening \(item.title)…", "Abrindo \(item.title)…") : T("Chargement…", "Loading…")
        case .reconnecting: return T("Reconnexion…", "Reconnecting…")
        default: return nil
        }
    }

    private var controlsLayer: some View {
        ZStack {
            VStack(spacing: 0) {
                LinearGradient(colors: [.black.opacity(0.75), .clear], startPoint: .top, endPoint: .bottom)
                    .frame(height: Theme.s(150))
                Spacer()
                LinearGradient(colors: [.clear, .black.opacity(0.85)], startPoint: .top, endPoint: .bottom)
                    .frame(height: Theme.s(item.isLive ? 220 : 200))
            }
            .ignoresSafeArea()
            .allowsHitTesting(false)

            VStack(spacing: 0) {
                topBar
                Spacer()
                #if os(iOS)
                centerButtons
                Spacer()
                #endif
                if item.isLive { liveInfo } else { vodBar }
            }
            .padding(.horizontal, Theme.pagePadding)
            .padding(.vertical, Theme.s(14))
        }
        #if os(iOS)
        .contentShape(Rectangle())
        .onTapGesture { toggleControls() }
        #endif
    }

    private var topBar: some View {
        HStack(alignment: .top, spacing: Theme.s(14)) {
            #if os(iOS)
            RoundIconButton(systemImage: "xmark", label: T("Fermer", "Close")) { session.close() }
            #endif
            VStack(alignment: .leading, spacing: Theme.s(3)) {
                Text(item.title).font(Theme.title(20)).foregroundStyle(.white).lineLimit(1)
                if let sub = item.subtitle, !sub.isEmpty, !item.isLive {
                    Text(sub).font(Theme.body(14)).foregroundStyle(.white.opacity(0.75)).lineLimit(1)
                }
            }
            Spacer(minLength: 0)
            #if os(iOS)
            optionsMenus
            #endif
            ClockLabel()
        }
    }

    #if os(iOS)
    private var centerButtons: some View {
        HStack(spacing: Theme.s(44)) {
            if item.isLive {
                RoundIconButton(systemImage: "chevron.up", label: T("Chaîne précédente", "Previous channel")) { zap(by: -1) }
                    .opacity(session.channels.count > 1 ? 1 : 0)
            } else {
                RoundIconButton(systemImage: "gobackward.10", label: T("Reculer de 10 secondes", "Back 10 seconds")) { jump(-10) }
            }
            Button {
                session.togglePause()
                showControls()
            } label: {
                Image(systemName: session.isPaused ? "play.fill" : "pause.fill")
                    .font(.system(size: 30, weight: .bold))
                    .foregroundStyle(.white)
                    .frame(width: 76, height: 76)
                    .background(Circle().fill(.ultraThinMaterial))
            }
            .buttonStyle(FluxButtonStyle(cornerRadius: 40, showsRing: false))
            .accessibilityLabel(session.isPaused ? T("Lecture", "Play") : "Pause")
            if item.isLive {
                RoundIconButton(systemImage: "chevron.down", label: T("Chaîne suivante", "Next channel")) { zap(by: 1) }
                    .opacity(session.channels.count > 1 ? 1 : 0)
            } else {
                RoundIconButton(systemImage: "goforward.10", label: T("Avancer de 10 secondes", "Forward 10 seconds")) { jump(10) }
            }
        }
    }

    /// Audio, sous-titres, format d'image : menus natifs de l'iPhone.
    private var optionsMenus: some View {
        HStack(spacing: Theme.s(10)) {
            if item.isLive && session.channels.count > 1 {
                RoundIconButton(systemImage: "list.bullet", label: T("Liste des chaînes", "Channel list")) { openPanel(.channels) }
            }
            Menu {
                if !engine.audioTracks.isEmpty {
                    Section("Audio") {
                        ForEach(engine.audioTracks) { t in
                            Button { engine.selectAudio(t.id) } label: {
                                if t.id == engine.currentAudio { Label(t.name, systemImage: "checkmark") } else { Text(t.name) }
                            }
                        }
                    }
                }
                if !engine.subtitleTracks.isEmpty {
                    Section(T("Sous-titres", "Subtitles")) {
                        ForEach(engine.subtitleTracks) { t in
                            Button { engine.selectSubtitle(t.id) } label: {
                                if t.id == engine.currentSubtitle { Label(t.name, systemImage: "checkmark") } else { Text(t.name) }
                            }
                        }
                    }
                }
                Section(T("Image", "Picture")) {
                    ForEach(AspectMode.allCases, id: \.self) { m in
                        Button { engine.setAspect(m) } label: {
                            if m == engine.aspect { Label(m.label, systemImage: "checkmark") } else { Text(m.label) }
                        }
                    }
                }
            } label: {
                Image(systemName: "ellipsis")
                    .font(.system(size: 17, weight: .bold))
                    .foregroundStyle(.white)
                    .frame(width: 46, height: 46)
                    .background(Circle().fill(Theme.glassStrong))
            }
            .accessibilityLabel(T("Options\u{A0}: audio, sous-titres, image", "Options: audio, subtitles, picture"))
            if session.hasNextEpisode {
                RoundIconButton(systemImage: "forward.end.fill", label: T("Épisode suivant", "Next episode")) { playNext() }
            }
        }
    }
    #endif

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
                        Text(Format.hour.string(from: now.start)).font(Theme.mono(12)).foregroundStyle(.white.opacity(0.8))
                        ProgressLine(value: now.progress(), color: Theme.onAir, height: 3)
                        Text(Format.hour.string(from: now.stop)).font(Theme.mono(12)).foregroundStyle(.white.opacity(0.8))
                    }
                    .frame(maxWidth: Theme.s(520))
                }
                if let next = nn.next {
                    Text(T("Ensuite  ", "Next  ") + "\(Format.hour.string(from: next.start))  \(next.title)")
                        .font(Theme.body(13)).foregroundStyle(.white.opacity(0.7)).lineLimit(1)
                }
                #if os(tvOS)
                Text(session.channels.count > 1
                     ? T("⬆︎ ⬇︎ chaînes   ·   OK liste des chaînes   ·   ⏯ audio et sous-titres", "⬆︎ ⬇︎ channels   ·   OK channel list   ·   ⏯ audio and subtitles")
                     : T("⏯ audio et sous-titres", "⏯ audio and subtitles"))
                    .font(Theme.body(11)).foregroundStyle(.white.opacity(0.55)).padding(.top, Theme.s(4))
                #endif
            }
            Spacer(minLength: 0)
        }
    }

    private var vodBar: some View {
        VodBar(clock: engine.clock, scrubbing: $scrubbing) { t in
            session.seek(to: t)
        }
        .onChange(of: scrubbing) { _, on in if on { hideTask?.cancel() } else { scheduleHide() } }
    }

    #if os(tvOS)
    /// Apple TV : la télécommande pilote le lecteur (aucun bouton à viser).
    private var remoteCatcher: some View {
        Button(action: onSelect) {
            Color.clear.frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .buttonStyle(InvisibleButtonStyle())
        .focused($catcherFocused)
        .onMoveCommand(perform: onMove)
        // Erreur : la télécommande doit pouvoir atteindre « Réessayer » et « Fermer »
        .disabled(panel != nil || session.upNext != nil || showsError)
        .ignoresSafeArea()
    }

    private func onSelect() {
        if item.isLive {
            if session.channels.count > 1 { openPanel(.channels) } else { showControls() }
        } else {
            session.togglePause()
            showControls()
        }
    }

    private func onMove(_ direction: MoveCommandDirection) {
        switch direction {
        case .left:
            if item.isLive { showControls() } else { jump(-10) }
        case .right:
            if item.isLive { showControls() } else { jump(10) }
        case .up:
            if item.isLive { zap(by: -1) } else { showControls() }
        case .down:
            if item.isLive { zap(by: 1) } else { openPanel(.options) }
        @unknown default:
            break
        }
    }

    private func onExit() {
        if panel != nil { closePanel() }
        else if session.upNext != nil { session.cancelUpNext() }
        else if controlsVisible && isPlaying { controlsVisible = false }
        else { session.close() }
    }

    private func focusPlayer() { Task { catcherFocused = true } }
    #endif

    // ───────────────────────────── Actions ─────────────────────────────

    private func start() {
        session.start()
        scheduleHide()
        #if os(tvOS)
        catcherFocused = true
        #endif
    }

    private func jump(_ seconds: Double) {
        guard session.isSeekable else { return }
        session.jump(by: seconds)
        flash(seconds > 0 ? "+\(Int(seconds)) s" : "−\(Int(-seconds)) s")
        showControls()
    }

    private func flash(_ text: String) {
        seekFlash = text
        Task {
            try? await Task.sleep(nanoseconds: 700_000_000)
            if seekFlash == text { seekFlash = nil }
        }
    }

    private func zap(by delta: Int) {
        session.zap(by: delta)
        showControls()
    }

    private func pick(_ channel: LiveChannel) {
        closePanel()
        session.zap(to: channel)
    }

    private func playNext() {
        session.playNext()
        showControls()
    }

    private func openPanel(_ p: Panel) {
        hideTask?.cancel()
        panel = p
    }

    private func closePanel() {
        panel = nil
        showControls()
        #if os(tvOS)
        catcherFocused = true
        #endif
    }

    private func toggleControls() {
        if controlsVisible { controlsVisible = false; hideTask?.cancel() } else { showControls() }
    }

    private func showControls() {
        controlsVisible = true
        scheduleHide()
    }

    private func scheduleHide() {
        hideTask?.cancel()
        #if DEBUG
        // Captures pour l'App Store : « -FluxTVKeepControls YES » laisse les commandes à l'écran
        if UserDefaults.standard.bool(forKey: "FluxTVKeepControls") { return }
        #endif
        hideTask = Task {
            try? await Task.sleep(nanoseconds: 4_500_000_000)
            if Task.isCancelled { return }
            if isPlaying && !scrubbing && panel == nil { controlsVisible = false }
        }
    }
}

// ───────────────────────────── Éléments du lecteur ─────────────────────────────

/// Bouton sans aucun effet visuel (zone de capture de la télécommande).
struct InvisibleButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View { configuration.label.contentShape(Rectangle()) }
}

/// Barre d'avancement d'un film : à part, car elle se redessine plusieurs fois par seconde.
private struct VodBar: View {
    @ObservedObject var clock: PlaybackClock
    @Binding var scrubbing: Bool
    let onSeek: (Double) -> Void
    @State private var target: Double = 0

    var body: some View {
        let shown = scrubbing ? target : clock.time
        VStack(spacing: Theme.s(8)) {
            #if os(iOS)
            if clock.duration > 0 {
                Slider(value: Binding(get: { scrubbing ? target : clock.time }, set: { target = $0 }),
                       in: 0...max(1, clock.duration),
                       onEditingChanged: { editing in
                           if editing {
                               target = clock.time
                               scrubbing = true
                           } else {
                               onSeek(target)
                               scrubbing = false
                           }
                       })
                    .tint(Theme.accentBright)
            }
            #else
            ProgressLine(value: clock.duration > 0 ? clock.time / clock.duration : 0, color: Theme.accentBright, height: 6)
            #endif
            HStack {
                Text(Format.clock(shown)).font(Theme.mono(13)).foregroundStyle(.white.opacity(0.9))
                Spacer()
                #if os(tvOS)
                Text(T("◀︎ ▶︎ ±10 s   ·   OK pause   ·   ⬇︎ audio et sous-titres", "◀︎ ▶︎ ±10 s   ·   OK pause   ·   ⬇︎ audio and subtitles")).font(Theme.body(11)).foregroundStyle(.white.opacity(0.55))
                Spacer()
                #endif
                Text(clock.duration > 0 ? "−" + Format.clock(max(0, clock.duration - shown)) : "")
                    .font(Theme.mono(13)).foregroundStyle(.white.opacity(0.9))
            }
        }
    }
}

/// Heure courante.
struct ClockLabel: View {
    var body: some View {
        TimelineView(.periodic(from: .now, by: 20)) { context in
            Text(Format.hour.string(from: context.date))
                .font(Theme.display(20))
                .foregroundStyle(.white)
                .monospacedDigit()
        }
    }
}

private struct ErrorCard: View {
    let message: String
    let onRetry: () -> Void
    let onClose: () -> Void

    var body: some View {
        VStack(spacing: Theme.s(12)) {
            Image(systemName: "exclamationmark.triangle.fill")
                .font(.system(size: Theme.s(30))).foregroundStyle(Theme.onAir)
            Text(T("Lecture interrompue", "Playback interrupted")).font(Theme.title(20)).foregroundStyle(.white)
            Text(message).font(Theme.bodyRegular(14)).foregroundStyle(Theme.textDim).multilineTextAlignment(.center)
            HStack(spacing: Theme.s(12)) {
                PillButton(title: T("Réessayer", "Retry"), systemImage: "arrow.clockwise", action: onRetry)
                PillButton(title: T("Fermer", "Close"), primary: false, action: onClose)
            }
            .padding(.top, Theme.s(6))
        }
        .padding(Theme.s(28))
        .frame(maxWidth: Theme.s(460))
        .background(RoundedRectangle(cornerRadius: Theme.s(24), style: .continuous).fill(Theme.surface.opacity(0.96)))
        .overlay(RoundedRectangle(cornerRadius: Theme.s(24), style: .continuous).strokeBorder(Theme.onAir.opacity(0.5), lineWidth: 1))
        .padding(Theme.s(20))
    }
}

private struct UpNextCard: View {
    let episode: Episode
    let countdown: Int
    let onPlay: () -> Void
    let onCancel: () -> Void

    var body: some View {
        VStack {
            Spacer()
            HStack {
                Spacer()
                VStack(alignment: .leading, spacing: Theme.s(8)) {
                    Eyebrow(text: T("Épisode suivant", "Next episode"))
                    Text("\(episode.label) · \(episode.title)").font(Theme.title(18)).foregroundStyle(.white).lineLimit(2)
                    Text(T("Lecture dans \(countdown) s", "Playing in \(countdown) s", "Começa em \(countdown) s")).font(Theme.body(13)).foregroundStyle(Theme.textDim)
                    HStack(spacing: Theme.s(10)) {
                        PillButton(title: T("Lire", "Play"), systemImage: "play.fill", action: onPlay)
                        PillButton(title: T("Annuler", "Cancel"), primary: false, action: onCancel)
                    }
                    .padding(.top, Theme.s(4))
                }
                .padding(Theme.s(20))
                .frame(maxWidth: Theme.s(420), alignment: .leading)
                .background(RoundedRectangle(cornerRadius: Theme.s(22), style: .continuous).fill(Theme.surface.opacity(0.95)))
                .overlay(RoundedRectangle(cornerRadius: Theme.s(22), style: .continuous).strokeBorder(Theme.stroke, lineWidth: 1))
            }
        }
        .padding(Theme.pagePadding)
        .padding(.bottom, Theme.s(20))
    }
}

/// Liste des chaînes pendant la lecture (zapping).
private struct ChannelPanel: View {
    @EnvironmentObject private var guide: GuideStore
    let channels: [LiveChannel]
    let currentId: String
    let onPick: (LiveChannel) -> Void
    let onClose: () -> Void
    @FocusState private var focused: String?

    var body: some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: Theme.s(10)) {
                HStack {
                    Text(T("Chaînes", "Channels")).font(Theme.title(20)).foregroundStyle(.white)
                    Spacer()
                    #if os(iOS)
                    RoundIconButton(systemImage: "xmark", label: T("Fermer la liste", "Close the list"), action: onClose)
                    #endif
                }
                ScrollViewReader { proxy in
                    ScrollView {
                        LazyVStack(spacing: Theme.s(6)) {
                            ForEach(channels) { ch in
                                Button { onPick(ch) } label: { row(ch) }
                                    .buttonStyle(FluxButtonStyle(focusScale: 1.03, cornerRadius: 14))
                                    .focused($focused, equals: ch.id)
                                    .id(ch.id)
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
                }
            }
            .padding(Theme.s(18))
            .frame(width: Theme.s(380))
            .frame(maxHeight: .infinity)
            .background(Theme.abyss.opacity(0.94))
            .overlay(alignment: .trailing) { Rectangle().fill(Theme.stroke).frame(width: 1) }
            Spacer(minLength: 0)
        }
        .ignoresSafeArea(edges: .vertical)
        #if os(iOS)
        .background(Color.black.opacity(0.001).onTapGesture { onClose() })
        #endif
    }

    private func row(_ ch: LiveChannel) -> some View {
        let now = guide.nowNext(ch).now
        let playing = ch.id == currentId
        return HStack(spacing: Theme.s(12)) {
            Text(ch.num > 0 ? String(ch.num) : "").font(Theme.mono(12)).foregroundStyle(Theme.textFaint).frame(width: Theme.s(34), alignment: .trailing)
            RemoteImage(url: ch.logo, contentMode: .fit, maxSize: 60, placeholderTitle: ch.name, placeholderIcon: "tv")
                .padding(Theme.s(4))
                .frame(width: Theme.s(56), height: Theme.s(38))
                .background(RoundedRectangle(cornerRadius: Theme.s(8)).fill(Color.white.opacity(0.08)))
                .clipShape(RoundedRectangle(cornerRadius: Theme.s(8)))
            VStack(alignment: .leading, spacing: Theme.s(2)) {
                Text(ch.name).font(Theme.label(14)).foregroundStyle(playing ? Theme.accentBright : Theme.text).lineLimit(1)
                if let now {
                    Text(now.title).font(Theme.body(12)).foregroundStyle(Theme.textDim).lineLimit(1)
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

#if os(tvOS)
/// Apple TV : audio, sous-titres et format d'image.
private struct OptionsPanel: View {
    @ObservedObject var engine: VideoEngine
    let onClose: () -> Void

    var body: some View {
        HStack(spacing: 0) {
            Spacer(minLength: 0)
            ScrollView {
                VStack(alignment: .leading, spacing: Theme.s(14)) {
                    Text(T("Options", "Options")).font(Theme.title(22)).foregroundStyle(.white)
                    if !engine.audioTracks.isEmpty {
                        section("Audio")
                        ForEach(engine.audioTracks) { t in
                            option(t.name, selected: t.id == engine.currentAudio) { engine.selectAudio(t.id) }
                        }
                    }
                    if !engine.subtitleTracks.isEmpty {
                        section(T("Sous-titres", "Subtitles"))
                        ForEach(engine.subtitleTracks) { t in
                            option(t.name, selected: t.id == engine.currentSubtitle) { engine.selectSubtitle(t.id) }
                        }
                    }
                    section(T("Image", "Picture"))
                    ForEach(AspectMode.allCases, id: \.self) { m in
                        option(m.label, selected: m == engine.aspect) { engine.setAspect(m) }
                    }
                }
                .padding(Theme.s(24))
            }
            .frame(width: Theme.s(420))
            .frame(maxHeight: .infinity)
            .background(Theme.abyss.opacity(0.95))
        }
        .ignoresSafeArea()
        .onExitCommand { onClose() }
    }

    private func section(_ t: String) -> some View {
        Eyebrow(text: t).padding(.top, Theme.s(8))
    }

    private func option(_ title: String, selected: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack {
                Image(systemName: selected ? "checkmark.circle.fill" : "circle")
                    .foregroundStyle(selected ? Theme.accentBright : Theme.textFaint)
                Text(title).font(Theme.label(15)).foregroundStyle(.white)
                Spacer()
            }
            .padding(.horizontal, Theme.s(14)).padding(.vertical, Theme.s(10))
            .background(RoundedRectangle(cornerRadius: Theme.s(12)).fill(selected ? Theme.accent.opacity(0.25) : Color.white.opacity(0.05)))
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.03, cornerRadius: 12))
    }
}
#endif
