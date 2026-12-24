import Foundation
import SwiftUI
import UIKit
import Combine
import AVFoundation

/// Position et durée, en secondes (durée 0 : direct). À part : elles changent plusieurs fois par seconde, et seule la barre
/// d'avancement est à redessiner.
final class PlaybackClock: ObservableObject {
    @Published var time: Double = 0
    @Published var duration: Double = 0
}

/// Piste à choisir dans une liste.
struct TrackChoice: Identifiable, Hashable {
    let id: Int32
    let title: String
}

/**
 Une séance de lecture : ce qui est ouvert, sa surveillance (`PlaybackSupervisor` : coupures, direct figé, vraie fin), le
 zapping, le replay, l'enchaînement des épisodes et l'enregistrement des reprises. `PlayerView` ne fait que l'afficher.
 */
@MainActor
final class PlayerSession: ObservableObject {
    let engine = VideoEngine()
    let clock = PlaybackClock()

    @Published private(set) var item: PlayItem
    @Published private(set) var phase = PlaybackSupervisor.Phase.opening
    @Published private(set) var isPaused = false
    /// Chaînes à zapper, et la place de celle en cours (nil : elle n'y est pas).
    @Published private(set) var channels: [LiveChannel]
    @Published private(set) var channelIndex: Int?
    /// Épisodes de la série, dans l'ordre.
    @Published private(set) var episodes: [Episode]
    /// Carte « Épisode suivant », et ses secondes restantes.
    @Published private(set) var upNext: Episode?
    @Published private(set) var countdown = 0
    @Published private(set) var speed: Double = 1
    /// Radio, ou chaîne sans image.
    @Published private(set) var isSoundOnly = false
    /// Déplacement en préparation : des appuis de suite s'ajoutent, la vidéo ne bouge qu'après le dernier.
    @Published private(set) var seekTarget: Double?

    private(set) var series: Series?

    private let app: AppModel
    private var watch: PlaybackSupervisor
    private var ticking: Task<Void, Never>?
    private var opening: Task<Void, Never>?
    private var counting: Task<Void, Never>?
    /// Adresse d'un replay en préparation.
    private var preparing: Task<Void, Never>?
    private var seeking: Task<Void, Never>?
    private var ramp = SeekRamp()
    private var forwards: [AnyCancellable] = []
    private var lastSave = Date.distantPast
    private var ticks = 0
    /// Contenu terminé et enregistré comme tel : plus de reprise à garder.
    private var isOver = false
    /// Zapping en cours : le moteur joue encore la chaîne d'avant, ce qu'il annonce ne compte pas.
    private var isWaitingToOpen = false
    /// Pause due à un appel ou à une autre app : la lecture reprend ensuite toute seule.
    private var interrupted = false
    private var toggledAt = Date.distantPast
    /// Secondes regardées avant la vidéo en cours, depuis l'ouverture du lecteur.
    private var watchedBefore: Double = 0
    /// Pistes choisies à la main dans cette vidéo : elles passent avant les langues retenues, même après une coupure.
    private var chosenAudio: Int32?, chosenSubtitle: Int32?
    /// Choix de pistes encore permis pour cette ouverture (VLC en refuse parfois une : ne pas insister).
    private var recalls = 0
    private let nowPlaying = NowPlaying()
    #if os(tvOS)
    private let display = DisplayRate()
    #endif

    /// Une chaîne regardée moins longtemps n'entre pas dans « Dernières chaînes ».
    private static let watchedChannelSeconds: Double = 10

    init(request: PlayerRequest, app: AppModel) {
        self.app = app
        item = request.item
        channels = request.channels
        channelIndex = request.channelIndex
        episodes = request.episodes
        series = request.series
        watch = PlayerSession.supervisor(for: request.item)
        forwards.append(engine.objectWillChange.sink { [weak self] _ in self?.objectWillChange.send() })
    }

    /// Replay : positions comptées depuis le début du programme, dont la durée est connue d'avance.
    private static func supervisor(for item: PlayItem) -> PlaybackSupervisor {
        let replay = item.url.isFileURL ? nil : item.replay
        return PlaybackSupervisor(isLive: item.isLive, isLocal: item.url.isFileURL, startAt: replay?.offset ?? item.startAt, length: replay?.duration)
    }

    /// Secondes entre le début du programme et le début du flux ouvert (replay).
    private var base: Double { item.url.isFileURL ? 0 : item.replay?.offset ?? 0 }

    /// Chaîne en cours, ou celle dont on revoit un programme.
    var channel: LiveChannel? {
        item.replay?.channel ?? channelIndex.flatMap { channels.indices.contains($0) ? channels[$0] : nil }
    }

    private var nextEpisode: Episode? {
        guard series != nil, let i = episodes.firstIndex(where: { $0.id == item.ref.id }), i + 1 < episodes.count else { return nil }
        return episodes[i + 1]
    }
    var hasNextEpisode: Bool { nextEpisode != nil }

    /// Message d'erreur à la place de l'image.
    var failureMessage: String? {
        guard case .stopped(let failure) = phase else { return nil }
        if item.url.isFileURL { return T("Impossible de lire la vidéo de démonstration.", "Unable to play the demo video.") }
        if item.replay != nil {
            return failure == .noAnswer ? T("Ce replay ne répond pas. Le fournisseur ne l’a peut-être plus.", "This replay isn’t responding. The provider may no longer have it.")
                : T("Le replay s’est interrompu.", "The replay stopped.")
        }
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
        engine.onTracks = { [weak self] in self?.recallTracks() }
        listenToSystem()
        nowPlaying.start(self)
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
        guard engine.onSignal != nil else { return }
        save()
        app.watched(watchedBefore + watch.played, failed: watch.failure != nil)
        for t in [ticking, opening, counting, preparing, seeking] { t?.cancel() }
        engine.onSignal = nil
        engine.onTime = nil
        engine.onTracks = nil
        engine.stop()
        nowPlaying.stop()
        app.channelOnScreen = nil
        #if os(tvOS)
        display.reset()
        #endif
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
        for t in [opening, preparing, seeking] { t?.cancel() }
        seekTarget = nil
        item = new
        watchedBefore += watch.played
        watch = Self.supervisor(for: new)
        lastSave = Date()
        isOver = false
        chosenAudio = nil
        chosenSubtitle = nil
        isSoundOnly = false
        clock.time = new.isLive ? 0 : watch.position
        clock.duration = watch.duration
        engine.rate = new.isLive ? 1 : speed
        publish()
        if let ch = channel { app.guide.request(for: ch) }
        app.channelOnScreen = new.isLive ? new.ref.id : nil
        isWaitingToOpen = delay > 0
        guard isWaitingToOpen else { return load(new) }
        opening = Task {
            try? await Task.sleep(nanoseconds: UInt64(delay * 1_000_000_000))
            if Task.isCancelled { return }
            isWaitingToOpen = false
            load(new)
        }
    }

    private func load(_ new: PlayItem) {
        recalls = 4
        engine.open(new, caching: app.settings.networkCaching, subtitles: app.settings.subtitleStyle)
    }

    // ───────────────────────────── Surveillance ─────────────────────────────

    private func received(_ s: PlaybackSupervisor.Signal) {
        guard !isWaitingToOpen else { return }
        // Replay d'un programme en cours, arrivé au bout de ce qui est enregistré : le direct prend la suite
        if s == .ended, caughtUpWithLive { return backToLive(T("Tu as rejoint le direct", "You’ve caught up with live TV")) }
        apply(watch.signal(s))
    }

    private var caughtUpWithLive: Bool {
        guard let replay = item.replay, !item.url.isFileURL, !replay.programme.isPast(), watch.played > 5 else { return false }
        return Date().timeIntervalSince(replay.programme.start) - watch.position < 150
    }

    private func timeChanged(_ t: Double, _ d: Double) {
        guard !isWaitingToOpen else { return }
        let known = watch.played
        watch.time(t + base, duration: d)
        // Pendant une réouverture, la barre reste où elle en était
        clock.time = item.isLive ? t : watch.position
        if !item.isLive, abs(clock.duration - watch.duration) > 0.5 { clock.duration = watch.duration }
        if item.isLive, known < Self.watchedChannelSeconds, watch.played >= Self.watchedChannelSeconds { app.library.addHistory(item.ref) }
        publish()
    }

    private func tick() {
        guard !isWaitingToOpen else { return }
        ticks += 1
        if engine.hasPicture { watch.pictureAppeared() }
        apply(watch.tick())
        if phase == .playing, watch.played < 20 || ticks % 5 == 0 {
            engine.refreshTracks()
            if watch.played > 2, isSoundOnly != engine.isSoundOnly { isSoundOnly = engine.isSoundOnly }
        }
        #if os(tvOS)
        if phase == .playing, watch.played > 1, watch.played < 20 { display.match(engine.mediaInfo, in: engine.view.window) }
        #endif
        if !item.isLive, !isPaused, Date().timeIntervalSince(lastSave) > 10 { save() }
        if ticks % 5 == 0 { nowPlaying.update(self) }
        switch app.checkSleepTimer() {
        case .warning: app.showToast(T("Arrêt du lecteur dans 1 min", "Player stops in 1 min"))
        case .stop:
            close()
            app.showToast(T("Lecteur arrêté par la minuterie", "Player stopped by the sleep timer"))
        case nil: break
        }
    }

    private func apply(_ action: PlaybackSupervisor.Action?) {
        switch action {
        case .reopen(let at, let otherFormat):
            if let replay = item.replay, !item.url.isFileURL { return reopen(replay, at: at ?? watch.position) }
            var again = item
            if otherFormat, let url = PlaybackResolver.alternateLive(item.url) { again = again.with(url: url) }
            again.startAt = at
            load(again)
        case .finish:
            ended()
        case nil:
            break
        }
        publish()
    }

    private func publish() {
        if phase != watch.phase { phase = watch.phase; nowPlaying.update(self) }
        if isPaused != watch.isPaused { isPaused = watch.isPaused; nowPlaying.update(self) }
        // L'écran reste allumé pendant la lecture seulement
        let awake = !isPaused && watch.failure == nil
        if UIApplication.shared.isIdleTimerDisabled != awake { UIApplication.shared.isIdleTimerDisabled = awake }
        // L'autre format a marché : il servira pour les chaînes suivantes
        if watch.needsOtherFormat, let url = PlaybackResolver.alternateLive(item.url) {
            app.sessionLiveExtension = PlaybackResolver.liveExtension(of: url)
        }
    }

    // ───────────────────────────── Pause, déplacement, vitesse ─────────────────────────────

    /// (Le même appui arrive parfois deux fois sur Apple TV : par l'écran et par le système.)
    func togglePause() {
        guard Date().timeIntervalSince(toggledAt) > 0.3 else { return }
        toggledAt = Date()
        if isPaused { resume() } else { pause() }
    }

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

    var isSeekable: Bool {
        guard !item.isLive, clock.duration > 0 else { return false }
        return engine.isSeekable || (item.replay != nil && !item.url.isFileURL)
    }

    func seek(to seconds: Double) {
        seeking?.cancel()
        seekTarget = nil
        guard isSeekable else { return }
        let t = max(0, min(seconds, clock.duration - 1))
        if let replay = item.replay, !item.url.isFileURL, !(engine.isSeekable && t >= base && t - base < engine.length - 1) {
            return move(replay, to: t)
        }
        watch.seek(to: t)
        engine.seek(to: t - base)
        clock.time = t
    }

    /// Avance ou recul : plusieurs appuis de suite s'ajoutent, et la vidéo ne se déplace qu'une fois.
    func jump(by seconds: Double) {
        guard isSeekable else { return }
        let target = max(0, min((seekTarget ?? watch.position) + seconds, clock.duration - 1))
        seekTarget = target
        seeking?.cancel()
        seeking = Task {
            try? await Task.sleep(nanoseconds: 600_000_000)
            if !Task.isCancelled { seek(to: target) }
        }
    }

    /// Télécommande : des pas de plus en plus grands quand les appuis se suivent, ou touche maintenue.
    func step(forward: Bool) { jump(by: ramp.step(forward: forward)) }

    func setSpeed(_ value: Double) {
        speed = value
        engine.rate = item.isLive ? 1 : value
    }

    /// Sous-titres plus grands, fond : VLC ne les change qu'à l'ouverture. La vidéo est rouverte au même endroit s'ils sont affichés.
    func setSubtitleStyle(_ style: SubtitleStyle) {
        guard style != app.settings.subtitleStyle else { return }
        app.settings.subtitleStyle = style
        guard engine.currentSubtitle >= 0, watch.failure == nil else { return }
        if isPaused { resume() }
        apply(watch.retry())
    }

    // ───────────────────────────── Pistes ─────────────────────────────

    var audioChoices: [TrackChoice] { Self.choices(engine.audioTracks) }

    /// Un sous-titre s'écrit en bas de l'image.
    var showsSubtitle: Bool { engine.currentSubtitle >= 0 }

    var subtitleChoices: [TrackChoice] {
        let list = Self.choices(engine.subtitleTracks)
        return list.isEmpty ? [] : [TrackChoice(id: -1, title: T("Désactivés", "Off"))] + list
    }

    private static func choices(_ tracks: [TrackInfo]) -> [TrackChoice] {
        tracks.filter { $0.id >= 0 }.enumerated().map { TrackChoice(id: $0.element.id, title: $0.element.label(number: $0.offset + 1)) }
    }

    /// La langue choisie servira aussi pour les vidéos suivantes.
    func selectAudio(_ id: Int32) {
        chosenAudio = id
        engine.selectAudio(id)
        if let key = engine.audioTracks.first(where: { $0.id == id })?.languageKey { app.settings.audioLanguage = key }
    }

    func selectSubtitle(_ id: Int32) {
        chosenSubtitle = id
        engine.selectSubtitle(id)
        if id < 0 { app.settings.subtitleLanguage = TrackMemory.off }
        else if let key = engine.subtitleTracks.first(where: { $0.id == id })?.languageKey { app.settings.subtitleLanguage = key }
    }

    /// Pistes découvertes : celles qui ont été choisies ici, sinon celles des langues retenues.
    private func recallTracks() {
        guard recalls > 0 else { return }
        let audio = engine.audioTracks, subtitles = engine.subtitleTracks
        if let id = audio.first(where: { $0.id == chosenAudio })?.id ?? TrackMemory.audio(app.settings.audioLanguage, in: audio), id != engine.currentAudio {
            recalls -= 1
            engine.selectAudio(id)
        }
        let known = chosenSubtitle == -1 ? -1 : subtitles.first { $0.id == chosenSubtitle }?.id
        if !subtitles.isEmpty, let id = known ?? TrackMemory.subtitle(app.settings.subtitleLanguage, in: subtitles), id != engine.currentSubtitle {
            recalls -= 1
            engine.selectSubtitle(id)
        }
    }

    // ───────────────────────────── Chaînes ─────────────────────────────

    func zap(by delta: Int) {
        guard channels.count > 1 else { return }
        // Chaîne en cours absente de la liste (favori retiré…) : on part du début
        let i = channelIndex ?? (delta > 0 ? -1 : 0)
        zap(to: channels[(i + delta + channels.count) % channels.count], after: 0.35)
    }

    /// `after` : en zappant vite, seule la dernière chaîne est ouverte. `list` : liste où zapper ensuite.
    func zap(to channel: LiveChannel, in list: [LiveChannel]? = nil, after delay: TimeInterval = 0) {
        guard let new = app.playItem(for: channel) else { return }
        if let list, !list.isEmpty { channels = list }
        if !channels.contains(where: { $0.id == channel.id }) {
            let mates = app.channels(in: channel.categoryId)
            channels = mates.contains { $0.id == channel.id } ? mates : [channel]
        }
        channelIndex = channels.firstIndex { $0.id == channel.id }
        open(new, after: delay)
    }

    /// Dernière chaîne regardée avant celle-ci.
    var previousChannel: LiveChannel? {
        let current = channel?.id
        return app.recentChannels.first { $0.id != current }
    }

    // ───────────────────────────── Replay ─────────────────────────────

    /// Programme en cours sur la chaîne, ou celui qu'on revoit.
    var programme: Programme? { item.replay?.programme ?? channel.flatMap { app.guide.nowNext($0).now } }

    /// « Depuis le début » du programme en cours.
    var canRestart: Bool {
        guard item.isLive, let channel, let now = programme else { return false }
        return Catchup.canReplay(channel, now)
    }

    func restart() {
        if item.isLive, let channel, let now = programme { play(now, of: channel) } else { seek(to: 0) }
    }

    /// Programme passé, ou « depuis le début » de celui en cours.
    func play(_ programme: Programme, of channel: LiveChannel) {
        prepare(channel, programme, from: nil) { [weak self] new in
            guard let self else { return }
            if !channels.contains(where: { $0.id == channel.id }) { channels = app.channels(in: channel.categoryId) }
            channelIndex = channels.firstIndex { $0.id == channel.id }
            open(new)
        }
    }

    /// Fabrique l'adresse d'un replay (elle peut demander l'heure du serveur).
    private func prepare(_ channel: LiveChannel, _ programme: Programme, from: Date?, _ ready: @escaping (PlayItem) -> Void) {
        guard let repo = app.repo else { return }
        preparing?.cancel()
        preparing = Task {
            let new = await repo.replay(channel, programme, from: from)
            if Task.isCancelled { return }
            if let new { ready(new) } else { app.showToast(T("Replay indisponible pour ce programme", "Replay not available for this program"), isError: true) }
        }
    }

    /// Déplacement dans un replay que VLC ne sait pas parcourir : le serveur est rappelé à la minute voulue.
    private func move(_ replay: Replay, to target: Double) {
        guard let from = replay.jump(to: target, from: watch.position) else {
            // Plus loin que ce qui est enregistré : le programme est en cours, on rejoint le direct
            if target > watch.position, !replay.programme.isPast() { backToLive(nil) }
            return
        }
        let shown = max(0, from.timeIntervalSince(replay.programme.start))
        watch.seek(to: shown)
        clock.time = shown
        prepare(replay.channel, replay.programme, from: from) { [weak self] in self?.open($0) }
    }

    /// Coupure pendant un replay : le même endroit, à la minute près. La surveillance continue (essais comptés).
    private func reopen(_ replay: Replay, at position: Double) {
        let from = replay.jump(to: position, from: position) ?? replay.from
        prepare(replay.channel, replay.programme, from: from) { [weak self] new in
            guard let self else { return }
            item = new
            watch.seek(to: new.replay?.offset ?? 0)
            load(new)
        }
        publish()
    }

    /// Retour à la chaîne en direct.
    func backToLive(_ message: String? = nil) {
        guard let channel = item.replay?.channel else { return }
        if let message { app.showToast(message) }
        zap(to: channel)
    }

    // ───────────────────────────── Favori ─────────────────────────────

    /// Ce que le bouton étoile ajoute : la chaîne (aussi pendant un replay), le film, ou la série.
    var favorite: ContentRef? {
        if let channel, item.ref.kind == .live { return channel.ref(group: app.categoryName(channel.categoryId)) }
        switch item.ref.kind {
        case .movie: return item.ref
        case .episode: return series?.ref(group: nil)
        default: return nil
        }
    }

    var isFavorite: Bool { favorite.map { app.library.isFavorite($0.id) } ?? false }

    func toggleFavorite() { if let favorite { app.toggleFavorite(favorite) } }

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
        guard !item.isLive, item.replay == nil, !isOver, watch.played > 0, watch.position > 0 else { return }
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
        nowPlaying.stop()
    }

    /// Écrit tout de suite : iOS peut fermer l'app d'un instant à l'autre.
    func saveNow() {
        save()
        app.library.flush()
    }

    func comeBack() {
        guard watch.isAway else { return }
        if let action = watch.comeBack() { apply(action) } else if !isPaused, !isOver, watch.failure == nil { engine.play() }
        nowPlaying.start(self)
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
