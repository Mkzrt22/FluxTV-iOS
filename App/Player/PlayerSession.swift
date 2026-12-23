import Foundation
import SwiftUI
import UIKit
import Combine
import AVFoundation

/**
 Une séance de lecture : ce qui est ouvert, sa surveillance (`PlaybackSupervisor` : coupures, direct figé, vraie fin), le
 zapping, l'enchaînement des épisodes et l'enregistrement des reprises. `PlayerView` ne fait que l'afficher.
 */
@MainActor
final class PlayerSession: ObservableObject {
    let engine = VideoEngine()

    @Published private(set) var item: PlayItem
    @Published private(set) var phase = PlaybackSupervisor.Phase.opening
    @Published private(set) var isPaused = false
    @Published private(set) var channelIndex: Int?
    /// Épisodes de la série, dans l'ordre.
    @Published private(set) var episodes: [Episode]
    /// Carte « Épisode suivant », et ses secondes restantes.
    @Published private(set) var upNext: Episode?
    @Published private(set) var countdown = 0

    let channels: [LiveChannel]
    private(set) var series: Series?

    private let app: AppModel
    private var watch: PlaybackSupervisor
    private var ticking: Task<Void, Never>?
    private var opening: Task<Void, Never>?
    private var counting: Task<Void, Never>?
    private var forwards: [AnyCancellable] = []
    private var lastSave = Date.distantPast
    /// Contenu terminé et enregistré comme tel : plus de reprise à garder.
    private var isOver = false
    /// Zapping en cours : le moteur joue encore la chaîne d'avant, ce qu'il annonce ne compte pas.
    private var isWaitingToOpen = false
    /// Pause due à un appel ou à une autre app : la lecture reprend ensuite toute seule.
    private var interrupted = false

    /// Une chaîne regardée moins longtemps n'entre pas dans « Dernières chaînes ».
    private static let watchedChannelSeconds: Double = 10

    init(request: PlayerRequest, app: AppModel) {
        self.app = app
        item = request.item
        channels = request.channels
        channelIndex = request.channelIndex
        episodes = request.episodes
        series = request.series
        watch = PlaybackSupervisor(isLive: request.item.isLive, isLocal: request.item.url.isFileURL, startAt: request.item.startAt)
        forwards.append(engine.objectWillChange.sink { [weak self] _ in self?.objectWillChange.send() })
    }

    var channel: LiveChannel? { channelIndex.flatMap { channels.indices.contains($0) ? channels[$0] : nil } }

    private var nextEpisode: Episode? {
        guard series != nil, let i = episodes.firstIndex(where: { $0.id == item.ref.id }), i + 1 < episodes.count else { return nil }
        return episodes[i + 1]
    }
    var hasNextEpisode: Bool { nextEpisode != nil }

    /// Message d'erreur à la place de l'image.
    var failureMessage: String? {
        guard case .stopped(let failure) = phase else { return nil }
        if item.url.isFileURL { return T("Impossible de lire la vidéo de démonstration.", "Unable to play the demo video.") }
        switch (item.isLive, failure) {
        case (true, .noAnswer): return T("Cette chaîne ne répond pas pour le moment.", "This channel isn’t responding right now.")
        case (true, .interrupted): return T("Le direct s’est interrompu.", "The live stream stopped.")
        case (false, .noAnswer): return T("Lecture impossible\u{A0}: le serveur ne renvoie pas cette vidéo.", "Can’t play: the server doesn’t send this video.")
        case (false, .interrupted): return T("Le serveur n’envoie plus la vidéo. Ta position est gardée\u{A0}: tu pourras reprendre ici.",
                                             "The server stopped sending the video. Your position is saved: you can resume from here.")
        }
    }

    // ───────────────────────────── Début et fin ─────────────────────────────

    func start() {
        guard ticking == nil else { return }
        VideoEngine.configureAudioSession()
        engine.onSignal = { [weak self] s in self?.received(s) }
        engine.onTime = { [weak self] t, d in self?.timeChanged(t, d) }
        listenToSystem()
        open(item)
        ticking = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 1_000_000_000)
                self?.tick()
            }
        }
        findEpisodes()
    }

    func finish() {
        save()
        for t in [ticking, opening, counting] { t?.cancel() }
        engine.onSignal = nil
        engine.onTime = nil
        engine.stop()
        UIApplication.shared.isIdleTimerDisabled = false
    }

    func close() {
        finish()
        app.player = nil
    }

    /// Épisode lancé depuis l'accueil : sa série est retrouvée pour enchaîner.
    private func findEpisodes() {
        guard item.ref.kind == .episode, episodes.isEmpty else { return }
        let ref = item.ref
        Task {
            guard let found = await app.series(of: ref) else { return }
            series = found.series
            episodes = found.episodes
        }
    }

    private func open(_ new: PlayItem, after delay: TimeInterval = 0) {
        opening?.cancel()
        item = new
        watch = PlaybackSupervisor(isLive: new.isLive, isLocal: new.url.isFileURL, startAt: new.startAt)
        lastSave = Date()
        isOver = false
        publish()
        if let ch = channel { app.guide.request(for: ch) }
        isWaitingToOpen = delay > 0
        guard isWaitingToOpen else { return engine.open(new, caching: app.settings.networkCaching) }
        opening = Task {
            try? await Task.sleep(nanoseconds: UInt64(delay * 1_000_000_000))
            if Task.isCancelled { return }
            isWaitingToOpen = false
            engine.open(new, caching: app.settings.networkCaching)
        }
    }

    // ───────────────────────────── Surveillance ─────────────────────────────

    private func received(_ s: PlaybackSupervisor.Signal) { if !isWaitingToOpen { apply(watch.signal(s)) } }

    private func timeChanged(_ t: Double, _ d: Double) {
        guard !isWaitingToOpen else { return }
        let known = watch.played
        watch.time(t, duration: d)
        // Pendant une réouverture, la barre reste où elle en était
        engine.clock.time = item.isLive ? t : watch.position
        if item.isLive, known < Self.watchedChannelSeconds, watch.played >= Self.watchedChannelSeconds { app.library.addHistory(item.ref) }
        publish()
    }

    private func tick() {
        guard !isWaitingToOpen else { return }
        if engine.hasPicture { watch.pictureAppeared() }
        apply(watch.tick())
        if !item.isLive, !isPaused, Date().timeIntervalSince(lastSave) > 10 { save() }
    }

    private func apply(_ action: PlaybackSupervisor.Action?) {
        switch action {
        case .reopen(let at, let otherFormat):
            var again = item
            if otherFormat, let url = PlaybackResolver.alternateLive(item.url) { again = again.with(url: url) }
            again.startAt = at
            engine.open(again, caching: app.settings.networkCaching)
        case .finish:
            ended()
        case nil:
            break
        }
        publish()
    }

    private func publish() {
        if phase != watch.phase { phase = watch.phase }
        if isPaused != watch.isPaused { isPaused = watch.isPaused }
        // L'écran reste allumé pendant la lecture seulement
        let awake = !isPaused && watch.failure == nil
        if UIApplication.shared.isIdleTimerDisabled != awake { UIApplication.shared.isIdleTimerDisabled = awake }
        // L'autre format a marché : il servira pour les chaînes suivantes
        if watch.needsOtherFormat, let url = PlaybackResolver.alternateLive(item.url) {
            app.sessionLiveExtension = PlaybackResolver.liveExtension(of: url)
        }
    }

    // ───────────────────────────── Commandes ─────────────────────────────

    func togglePause() { if isPaused { resume() } else { pause() } }

    func pause() {
        guard !isPaused, engine.pause() else { return }
        watch.pause()
        save()
        publish()
    }

    func resume() {
        guard isPaused else { return }
        interrupted = false
        if let action = watch.resume() { apply(action) } else { engine.play() }
        publish()
    }

    func retry() { apply(watch.retry()) }

    var isSeekable: Bool { !item.isLive && engine.isSeekable }

    func seek(to seconds: Double) {
        guard isSeekable else { return }
        let t = max(0, min(seconds, engine.clock.duration - 1))
        watch.seek(to: t)
        engine.seek(to: t)
    }

    /// Avance ou recul depuis la dernière position demandée : plusieurs appuis de suite s'ajoutent.
    func jump(by seconds: Double) { seek(to: watch.position + seconds) }

    func zap(by delta: Int) {
        guard channels.count > 1, let i = channelIndex else { return }
        zap(to: channels[(i + delta + channels.count) % channels.count], after: 0.35)
    }

    /// `after` : en zappant vite, seule la dernière chaîne est ouverte.
    func zap(to channel: LiveChannel, after delay: TimeInterval = 0) {
        guard let new = app.playItem(for: channel) else { return }
        channelIndex = channels.firstIndex { $0.id == channel.id }
        open(new, after: delay)
    }

    // ───────────────────────────── Épisode suivant, reprise ─────────────────────────────

    private func ended() {
        save(ended: true)
        isOver = true
        guard let next = nextEpisode, app.settings.autoplayNext else { return close() }
        upNext = next
        countdown = 8
        counting?.cancel()
        counting = Task {
            while countdown > 0 {
                try? await Task.sleep(nanoseconds: 1_000_000_000)
                if Task.isCancelled { return }
                countdown -= 1
            }
            playNext()
        }
    }

    func cancelUpNext() {
        counting?.cancel()
        upNext = nil
        close()
    }

    func playNext() {
        counting?.cancel()
        let next = upNext ?? nextEpisode
        if upNext == nil { save() }
        upNext = nil
        guard let next, let series, let new = app.playItem(for: next, of: series, cover: series.cover) else { return }
        app.library.addHistory(new.ref)
        open(new)
    }

    /// Enregistre la position. Épisode terminé (ou quitté pendant le générique) : le suivant prend sa place dans « Continuer à regarder ».
    private func save(ended: Bool = false) {
        guard !item.isLive, !isOver, watch.played > 0, watch.position > 0 else { return }
        lastSave = Date()
        let d = watch.duration
        if ended, d <= 0 {
            app.library.setWatched(item.ref.id, true)
        } else if !app.library.savePosition(item.ref, position: ended ? d : watch.position, duration: d) {
            return
        }
        if let series, let next = nextEpisode, !app.library.isWatched(next.id) {
            app.library.setUpNext(next.ref(in: series, image: series.cover))
        }
    }

    // ───────────────────────────── Appels, casque, autre app ─────────────────────────────

    /// L'app passe derrière une autre : la vidéo attend son retour.
    func leave() {
        saveNow()
        guard !watch.isAway else { return }
        watch.leave()
        if !isPaused, !isOver { engine.pause() }
    }

    /// Écrit tout de suite : iOS peut fermer l'app d'un instant à l'autre.
    func saveNow() {
        save()
        app.library.flush()
    }

    func comeBack() {
        guard watch.isAway else { return }
        if let action = watch.comeBack() { apply(action) } else if !isPaused, !isOver, watch.failure == nil { engine.play() }
        publish()
    }

    private func listenToSystem() {
        let center = NotificationCenter.default
        // Casque débranché : pause, le son ne part pas dans le haut-parleur
        forwards.append(center.publisher(for: AVAudioSession.routeChangeNotification).receive(on: DispatchQueue.main).sink { [weak self] n in
            let reason = n.userInfo?[AVAudioSessionRouteChangeReasonKey] as? UInt
            if reason == AVAudioSession.RouteChangeReason.oldDeviceUnavailable.rawValue { self?.pause() }
        })
        #if os(iOS)
        forwards.append(center.publisher(for: AVAudioSession.interruptionNotification).receive(on: DispatchQueue.main).sink { [weak self] n in
            let info = n.userInfo
            // App simplement mise en veille par iOS : ce n'est pas un appel (`leave` et `comeBack` s'en occupent)
            guard info?["AVAudioSessionInterruptionReasonKey"] as? UInt != 1 else { return }
            let began = info?[AVAudioSessionInterruptionTypeKey] as? UInt == AVAudioSession.InterruptionType.began.rawValue
            let options = AVAudioSession.InterruptionOptions(rawValue: info?[AVAudioSessionInterruptionOptionKey] as? UInt ?? 0)
            self?.interruption(began: began, mayResume: options.contains(.shouldResume))
        })
        #endif
    }

    /// Appel téléphonique, Siri… : pause, puis reprise si iOS la conseille.
    private func interruption(began: Bool, mayResume: Bool) {
        if began {
            guard !isPaused, !watch.isAway else { return }
            pause()
            interrupted = isPaused
        } else if interrupted {
            interrupted = false
            try? AVAudioSession.sharedInstance().setActive(true)
            if mayResume { resume() }
        }
    }
}
