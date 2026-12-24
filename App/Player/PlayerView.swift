import SwiftUI
import UIKit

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

/// Panneau ouvert par-dessus la vidéo.
enum PlayerPanel { case channels, day, options }

/// Bouton du lecteur : sous l'image sur iPhone et iPad, en haut des options sur Apple TV.
struct PlayerAction: Identifiable {
    var id: String { icon }
    let title: String
    let icon: String
    let run: () -> Void
}

/// Lecteur plein écran : direct (zapping, programme), replay et vidéo à la demande.
struct PlayerView: View {
    @EnvironmentObject private var app: AppModel
    @Environment(\.scenePhase) private var scenePhase
    @StateObject private var session: PlayerSession

    @State private var controlsVisible = true
    @State private var panel: PlayerPanel?
    @State private var showsInfo = false
    @State private var hideTask: Task<Void, Never>?
    @State private var scrubbing = false
    #if os(tvOS)
    @State private var holding: Task<Void, Never>?
    @FocusState private var catcherFocused: Bool
    #endif

    init(request: PlayerRequest, app: AppModel) {
        _session = StateObject(wrappedValue: PlayerSession(request: request, app: app))
    }

    private var item: PlayItem { session.item }
    private var isPlaying: Bool { session.phase == .playing && !session.isPaused }
    private var showsError: Bool { session.failureMessage != nil }

    var body: some View {
        ZStack {
            Color.black.ignoresSafeArea()
            VideoSurface(engine: session.engine).ignoresSafeArea()
            if session.isSoundOnly { RadioScreen(session: session).transition(.opacity) }
            catcher
            statusLayer
            if showsInfo { TechnicalInfo(engine: session.engine) }
            if controlsVisible && panel == nil && session.upNext == nil && !showsError {
                PlayerControls(session: session, actions: actions, scrubbing: $scrubbing, onUse: showControls,
                               onOptions: { openPanel(.options) }, onZap: zap)
                    .transition(.opacity)
            }
            if let target = session.seekTarget { seekLabel(target).transition(.opacity) }
            panels
            if let next = session.upNext {
                UpNextCard(episode: next, countdown: session.countdown, onPlay: playNext, onCancel: { session.cancelUpNext() })
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }
        }
        .animation(.easeInOut(duration: 0.25), value: controlsVisible)
        .animation(.spring(response: 0.35, dampingFraction: 0.85), value: panel)
        .animation(.easeOut(duration: 0.2), value: session.seekTarget == nil)
        .messages()
        .preferredColorScheme(.dark)
        .onAppear { start() }
        .onDisappear {
            hideTask?.cancel()
            session.finish()
            #if os(iOS)
            ScreenTurn.undo()
            #endif
        }
        .onChange(of: scenePhase) { _, phase in
            switch phase {
            case .background: session.leave()
            case .active: session.comeBack()
            default: session.saveNow()
            }
        }
        .onReceive(app.zapRequest) { ch in
            if panel != nil { closePanel() }
            session.zap(to: ch, in: app.channels(in: ch.categoryId))
            showControls()
        }
        .onChange(of: scrubbing) { _, on in if on { hideTask?.cancel() } else { scheduleHide() } }
        #if os(iOS)
        .statusBarHidden(true)
        .persistentSystemOverlays(.hidden)
        #endif
        #if os(tvOS)
        // Le message d'erreur ou la carte disparaît : la télécommande revient au lecteur
        .onChange(of: showsError) { _, shown in if !shown { focusPlayer() } }
        .onChange(of: session.upNext) { _, next in if next == nil { focusPlayer() } }
        .onPlayPauseCommand(perform: onPlayPause)
        .onExitCommand(perform: onExit)
        .background(RemotePresses(onClick: onClick, onHold: onHold))
        #endif
    }

    // ───────────────────────────── Couches ─────────────────────────────

    @ViewBuilder private var statusLayer: some View {
        if let message = session.failureMessage {
            ErrorCard(message: message, zaps: item.isLive && session.channels.count > 1, onRetry: { session.retry() }, onClose: { session.close() })
                #if os(tvOS)
                .onMoveCommand { move in if item.isLive, move == .up || move == .down { zap(by: move == .down ? 1 : -1) } }
                #endif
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

    /// Où ira la vidéo quand les appuis s'arrêteront.
    private func seekLabel(_ target: Double) -> some View {
        HStack(spacing: Theme.s(8)) {
            Image(systemName: target < session.clock.time ? "backward.fill" : "forward.fill").font(.system(size: Theme.s(15), weight: .bold))
            Text(Format.clock(target)).font(Theme.title(20)).monospacedDigit()
        }
        .foregroundStyle(.white)
        .padding(.horizontal, Theme.s(18)).padding(.vertical, Theme.s(10))
        .background(Capsule().fill(Color.black.opacity(0.6)))
        .allowsHitTesting(false)
    }

    @ViewBuilder private var panels: some View {
        switch panel {
        case .channels:
            ChannelsPanel(session: session, onPick: pick, onClose: closePanel)
                .transition(.move(edge: .leading).combined(with: .opacity))
        case .day:
            if let channel = session.channel {
                SidePanel(edge: .trailing, title: channel.name, onClose: closePanel) {
                    DayGuide(channel: channel, playing: item.replay?.programme,
                             onWatch: { closePanel(); if !item.isLive { session.backToLive() } },
                             onReplay: { p in closePanel(); session.play(p, of: channel) })
                }
                .transition(.move(edge: .trailing).combined(with: .opacity))
            }
        case .options:
            OptionsPanel(session: session, engine: session.engine, actions: actions, showsInfo: $showsInfo, onClose: closePanel)
                .transition(.move(edge: .trailing).combined(with: .opacity))
        case nil:
            EmptyView()
        }
    }

    /// Ce qu'on peut faire en plus de regarder.
    private var actions: [PlayerAction] {
        var out: [PlayerAction] = []
        let channel = session.channel
        #if os(iOS)
        if channel != nil, !app.channels().isEmpty {
            out.append(PlayerAction(title: T("Chaînes", "Channels"), icon: "list.bullet") { openPanel(.channels) })
        }
        #else
        if session.favorite != nil {
            out.append(PlayerAction(title: session.isFavorite ? T("Retirer des favoris", "Remove from favorites") : T("Ajouter aux favoris", "Add to favorites"),
                                    icon: session.isFavorite ? "star.slash" : "star") { session.toggleFavorite() })
        }
        #endif
        if channel != nil {
            out.append(PlayerAction(title: T("Programme", "Schedule"), icon: "calendar") { openPanel(.day) })
        }
        if item.replay != nil {
            out.append(PlayerAction(title: T("Revenir au direct", "Back to live"), icon: "dot.radiowaves.left.and.right") { use { session.backToLive() } })
        }
        if session.canRestart || session.isSeekable {
            out.append(PlayerAction(title: T("Depuis le début", "From the beginning"), icon: "arrow.counterclockwise") { use { session.restart() } })
        }
        if item.isLive, let previous = session.previousChannel {
            out.append(PlayerAction(title: previous.name, icon: "arrow.uturn.backward") { use { session.zap(to: previous) } })
        }
        if session.hasNextEpisode {
            out.append(PlayerAction(title: T("Épisode suivant", "Next episode"), icon: "forward.end.fill") { use { session.playNext() } })
        }
        return out
    }

    /// Action qui change ce qui est lu : le panneau ouvert se ferme.
    private func use(_ action: () -> Void) {
        action()
        if panel != nil { closePanel() } else { showControls() }
    }

    // ───────────────────────────── Doigt ─────────────────────────────

    #if os(iOS)
    /// Toucher l'image montre ou cache les commandes. Film : deux appuis à gauche ou à droite, 10 secondes. Direct : glisser
    /// vers le haut ou le bas change de chaîne.
    private var catcher: some View {
        GeometryReader { g in
            let area = Color.clear.contentShape(Rectangle())
            if session.isSeekable {
                area.gesture(SpatialTapGesture(count: 2)
                    .onEnded { tap in
                        session.jump(by: tap.location.x < g.size.width / 2 ? -10 : 10)
                    }
                    .exclusively(before: TapGesture().onEnded { toggleControls() }))
            } else {
                area
                    .onTapGesture { toggleControls() }
                    .gesture(DragGesture(minimumDistance: 30).onEnded { drag in
                        let move = drag.translation, start = drag.startLocation.y
                        // Les bords appartiennent à l'iPhone (centre de contrôle, retour à l'accueil)
                        guard item.isLive, abs(move.height) > 60, abs(move.height) > 2 * abs(move.width), start > 60, start < g.size.height - 60 else { return }
                        zap(by: move.height < 0 ? 1 : -1)
                    })
            }
        }
        .ignoresSafeArea()
        .accessibilityElement()
        .accessibilityLabel(item.title)
        .accessibilityHint(T("Montre ou cache les commandes", "Shows or hides the controls"))
        .accessibilityAddTraits(.isButton)
        .accessibilityAction { toggleControls() }
    }
    #endif

    // ───────────────────────────── Télécommande ─────────────────────────────

    #if os(tvOS)
    /// Apple TV : la télécommande pilote le lecteur (aucun bouton à viser).
    private var catcher: some View {
        Button(action: onSelect) {
            Color.clear.frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .buttonStyle(InvisibleButtonStyle())
        .focused($catcherFocused)
        .onMoveCommand(perform: onMove)
        .accessibilityLabel(item.title)
        .accessibilityHint(item.isLive ? T("OK ouvre la liste des chaînes", "OK opens the channel list") : T("OK met en pause ou relance", "OK pauses or resumes"))
        // Erreur, panneau : la télécommande doit pouvoir atteindre leurs boutons
        .disabled(isBusy)
        .ignoresSafeArea()
    }

    private var isBusy: Bool { panel != nil || session.upNext != nil || showsError }

    private func onSelect() {
        if item.isLive {
            openPanel(.channels)
        } else {
            session.togglePause()
            showControls()
        }
    }

    private func onMove(_ direction: MoveCommandDirection) {
        switch direction {
        case .left where !item.isLive: seekStep(forward: false)
        case .right where !item.isLive: seekStep(forward: true)
        case .up where item.isLive: zap(by: -1)
        case .down where item.isLive: zap(by: 1)
        case .down: openPanel(.options)
        default: showControls()
        }
    }

    private func seekStep(forward: Bool) {
        session.step(forward: forward)
        showControls()
    }

    /// Clic à gauche ou à droite de l'anneau (un glissement n'en est pas un) : chaîne précédente, programme de la chaîne.
    private func onClick(_ right: Bool) {
        guard item.isLive, !isBusy else { return }
        if right { openPanel(.day) } else if let previous = session.previousChannel { session.zap(to: previous); showControls() }
    }

    /// Clic maintenu : avance ou retour rapide, jusqu'à ce qu'on relâche.
    private func onHold(_ right: Bool, _ down: Bool) {
        holding?.cancel()
        guard down, !item.isLive, !isBusy else { return }
        holding = Task {
            while !Task.isCancelled {
                seekStep(forward: right)
                try? await Task.sleep(nanoseconds: 250_000_000)
            }
        }
    }

    private func onPlayPause() {
        if app.watchReminder() { return }
        // Direct : la pause n'a pas d'intérêt, ⏯ ouvre l'audio et les sous-titres
        if !item.isLive {
            session.togglePause()
            showControls()
        } else if panel == .options {
            closePanel()
        } else if !isBusy {
            openPanel(.options)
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
        #if DEBUG
        // Essais sur simulateur : « -FluxTVPanel options » ouvre un panneau
        switch UserDefaults.standard.string(forKey: "FluxTVPanel") {
        case "channels": openPanel(.channels)
        case "day": openPanel(.day)
        case "options": openPanel(.options)
        case "info": showsInfo = true
        default: break
        }
        #endif
    }

    private func zap(by delta: Int) {
        session.zap(by: delta)
        showControls()
    }

    private func pick(_ channel: LiveChannel, _ list: [LiveChannel]) {
        closePanel()
        if channel.id != session.channel?.id || !item.isLive { session.zap(to: channel, in: list) }
    }

    private func playNext() {
        session.playNext()
        showControls()
    }

    private func openPanel(_ p: PlayerPanel) {
        hideTask?.cancel()
        panel = p
    }

    private func closePanel() {
        panel = nil
        showControls()
        #if os(tvOS)
        focusPlayer()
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
        // VoiceOver lit les commandes une à une : elles restent
        if UIAccessibility.isVoiceOverRunning { return }
        hideTask = Task {
            try? await Task.sleep(nanoseconds: 4_500_000_000)
            if Task.isCancelled { return }
            if isPlaying && !scrubbing && panel == nil { controlsVisible = false }
        }
    }
}

#if os(tvOS)
/// Bouton sans aucun effet visuel (zone de capture de la télécommande).
struct InvisibleButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View { configuration.label.contentShape(Rectangle()) }
}

/// Appuis de la télécommande que SwiftUI ne distingue pas d'un glissement : clic à gauche ou à droite, et clic maintenu.
private struct RemotePresses: UIViewRepresentable {
    /// Vrai : à droite.
    let onClick: (Bool) -> Void
    /// À droite, puis : appuyé (vrai) ou relâché.
    let onHold: (Bool, Bool) -> Void

    func makeUIView(context: Context) -> Probe { Probe() }

    func updateUIView(_ probe: Probe, context: Context) {
        probe.onClick = onClick
        probe.onHold = onHold
    }

    /// Les appuis arrivent à l'élément qui a le focus, puis remontent jusqu'à la fenêtre : c'est elle qu'on écoute.
    final class Probe: UIView, UIGestureRecognizerDelegate {
        var onClick: ((Bool) -> Void)?
        var onHold: ((Bool, Bool) -> Void)?
        private var installed: [UIGestureRecognizer] = []

        override func willMove(toWindow new: UIWindow?) {
            super.willMove(toWindow: new)
            for g in installed { g.view?.removeGestureRecognizer(g) }
            installed = []
            guard let new else { return }
            for press in [UIPress.PressType.leftArrow, .rightArrow] {
                let tap = UITapGestureRecognizer(target: self, action: #selector(tapped))
                let hold = UILongPressGestureRecognizer(target: self, action: #selector(held))
                hold.minimumPressDuration = 0.45
                for g in [tap, hold] {
                    g.allowedPressTypes = [NSNumber(value: press.rawValue)]
                    g.cancelsTouchesInView = false
                    g.delegate = self
                    g.name = press == .rightArrow ? "right" : "left"
                    new.addGestureRecognizer(g)
                    installed.append(g)
                }
            }
        }

        @objc private func tapped(_ g: UIGestureRecognizer) { onClick?(g.name == "right") }

        @objc private func held(_ g: UIGestureRecognizer) {
            switch g.state {
            case .began: onHold?(g.name == "right", true)
            case .ended, .cancelled, .failed: onHold?(g.name == "right", false)
            default: break
            }
        }

        func gestureRecognizer(_ g: UIGestureRecognizer, shouldRecognizeSimultaneouslyWith other: UIGestureRecognizer) -> Bool { true }
    }
}
#endif

// ───────────────────────────── Messages du lecteur ─────────────────────────────

private struct ErrorCard: View {
    let message: String
    /// Direct : on peut passer à une autre chaîne sans fermer le lecteur.
    let zaps: Bool
    let onRetry: () -> Void
    let onClose: () -> Void

    var body: some View {
        VStack(spacing: Theme.s(12)) {
            Image(systemName: "exclamationmark.triangle.fill")
                .font(.system(size: Theme.s(30))).foregroundStyle(Theme.onAir)
            Text(T("Lecture interrompue", "Playback interrupted")).font(Theme.title(20)).foregroundStyle(.white)
            Text(message).font(Theme.bodyRegular(14)).foregroundStyle(Theme.textDim).multilineTextAlignment(.center)
            HStack(spacing: Theme.s(12)) {
                PillButton(title: T("Réessayer", "Retry"), systemImage: "arrow.clockwise", action: onRetry).takesFocus()
                PillButton(title: T("Fermer", "Close"), primary: false, action: onClose)
            }
            .padding(.top, Theme.s(6))
            #if os(tvOS)
            if zaps {
                HStack(spacing: Theme.s(6)) {
                    Image(systemName: "chevron.up.chevron.down").foregroundStyle(.white)
                    Text(T("changer de chaîne", "change channel")).foregroundStyle(Theme.textDim)
                }
                .font(Theme.body(13))
            }
            #endif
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
                        PillButton(title: T("Lire", "Play"), systemImage: "play.fill", action: onPlay).takesFocus()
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
