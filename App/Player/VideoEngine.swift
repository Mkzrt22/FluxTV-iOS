import Foundation
import UIKit
import Combine
import AVFoundation
#if os(tvOS)
import TVVLCKit
#else
import MobileVLCKit
#endif

/// Format d'image.
enum AspectMode: String, CaseIterable {
    case fit, fill, stretch

    var label: String {
        switch self {
        case .fit: return T("Adapté", "Fit")
        case .fill: return T("Remplir l’écran", "Fill screen")
        case .stretch: return T("Étiré", "Stretched")
        }
    }
}

/// Apparence des sous-titres.
struct SubtitleStyle: Equatable {
    var size = SubtitleSize.normal
    /// Fond sombre derrière le texte.
    var background = false

    var options: [String] {
        (size == .normal ? [] : ["--freetype-rel-fontsize=\(size.divider)"]) + (background ? ["--freetype-background-opacity=170"] : [])
    }
}

/**
 Moteur de lecture : VLC (VLCKit). Il lit tout ce que les fournisseurs envoient — flux
 MPEG-TS du direct, HLS, films MKV / AVI, son AC3, E-AC3 et DTS — là où le lecteur d'Apple
 refuse la moitié des formats. Il ne décide de rien : ce qu'il annonce part à la séance de lecture (`PlayerSession`).
 */
final class VideoEngine: NSObject, ObservableObject, VLCMediaPlayerDelegate {
    /// Pistes, dont « aucune » (-1) quand VLC la propose.
    @Published private(set) var audioTracks: [TrackInfo] = []
    @Published private(set) var subtitleTracks: [TrackInfo] = []
    @Published private(set) var currentAudio: Int32 = -1
    @Published private(set) var currentSubtitle: Int32 = -1
    @Published private(set) var aspect: AspectMode = .fit

    /// Lecture, pause, fin, erreur (sur le fil principal).
    var onSignal: ((PlaybackSupervisor.Signal) -> Void)?
    /// Position et durée, tant que l'image avance (sur le fil principal).
    var onTime: ((Double, Double) -> Void)?
    /// Pistes découvertes, ou choisies par VLC.
    var onTracks: (() -> Void)?

    /// Vue à placer dans l'écran ; l'image est dessinée dans `surface`.
    let view: UIView = {
        let v = UIView()
        v.backgroundColor = .black
        v.isUserInteractionEnabled = false
        return v
    }()

    private var surface = VideoEngine.makeSurface()
    private var player = VLCMediaPlayer()
    private var style = SubtitleStyle()
    private var lastTimeUpdate = Date.distantPast

    override init() {
        super.init()
        connect()
    }

    deinit {
        player.delegate = nil
        player.stop()
    }

    static func configureAudioSession() {
        let s = AVAudioSession.sharedInstance()
        try? s.setCategory(.playback, mode: .moviePlayback, options: [])
        try? s.setActive(true)
    }

    private static func makeSurface() -> UIView {
        let v = UIView()
        v.backgroundColor = .black
        v.autoresizingMask = [.flexibleWidth, .flexibleHeight]
        return v
    }

    private func connect() {
        surface.frame = view.bounds
        view.addSubview(surface)
        player.delegate = self
        player.drawable = surface
    }

    /// VLC ne lit l'apparence des sous-titres qu'à la création du lecteur : nouvelle apparence, nouveau lecteur.
    private func replacePlayer(_ new: SubtitleStyle) {
        let old = player, oldSurface = surface
        old.delegate = nil
        old.stop()
        style = new
        player = new.options.isEmpty ? VLCMediaPlayer() : VLCMediaPlayer(options: new.options)
        surface = VideoEngine.makeSurface()
        connect()
        // L'ancien se ferme derrière : il garde sa vue jusque-là
        DispatchQueue.main.asyncAfter(deadline: .now() + 3) {
            oldSurface.removeFromSuperview()
            withExtendedLifetime(old) {}
        }
    }

    // ───────────────────────────── Ouverture ─────────────────────────────

    /// Ouvre un contenu. `caching` : mémoire tampon réseau (ms).
    func open(_ item: PlayItem, caching: Int, subtitles: SubtitleStyle) {
        if subtitles != style { replacePlayer(subtitles) }
        let media = VLCMedia(url: item.url)
        if !item.url.isFileURL {
            let buffer = item.isLive ? caching : max(caching, 3000)
            media.addOption(":network-caching=\(buffer)")
            media.addOption(":live-caching=\(buffer)")
            media.addOption(":http-reconnect")
            if let ua = item.userAgent, !ua.isEmpty { media.addOption(":http-user-agent=\(ua)") }
        }
        if let start = item.startAt, start > 5 { media.addOption(":start-time=\(Int(start))") }
        if !audioTracks.isEmpty { audioTracks = [] }
        if !subtitleTracks.isEmpty { subtitleTracks = [] }
        lastTimeUpdate = Date()          // une dernière position du flux précédent peut encore arriver : ignorée
        player.media = media
        player.play()
        if rate != 1 { player.rate = Float(rate) }
        applyAspect()
    }

    func stop() { player.stop() }

    // ───────────────────────────── Commandes ─────────────────────────────

    func play() { player.play() }

    /// False si ce flux ne sait pas se mettre en pause (VLC l'arrêterait).
    @discardableResult
    func pause() -> Bool {
        guard player.canPause else { return false }
        player.pause()
        return true
    }

    /// Vitesse de lecture ; elle vaut aussi pour les contenus ouverts ensuite.
    var rate: Double = 1 { didSet { if rate != oldValue { player.rate = Float(rate) } } }

    /// Une image est affichée.
    var hasPicture: Bool { player.hasVideoOut }

    /// Radio, ou chaîne qui n'envoie que du son.
    var isSoundOnly: Bool { player.numberOfVideoTracks == 0 && player.numberOfAudioTracks > 0 }

    /// Durée du flux ouvert, en secondes (0 : inconnue).
    var length: Double { max(0, Double(player.media?.length.intValue ?? 0) / 1000) }

    var isSeekable: Bool { player.isSeekable && length > 0 }

    func seek(to seconds: Double) { player.time = VLCTime(int: Int32(seconds * 1000)) }

    func selectAudio(_ id: Int32) {
        player.currentAudioTrackIndex = id
        currentAudio = id
    }

    func selectSubtitle(_ id: Int32) {
        player.currentVideoSubTitleIndex = id
        currentSubtitle = id
    }

    func setAspect(_ mode: AspectMode) {
        aspect = mode
        applyAspect()
    }

    /// Recadrage d'après les proportions de l'écran (remplir) ou déformation (étiré).
    func applyAspect() {
        let size = view.bounds.size
        let ratio: String? = size.width > 0 && size.height > 0
            ? "\(Int(size.width.rounded())):\(Int(size.height.rounded()))" : nil
        switch aspect {
        case .fit:
            setCString(nil) { self.player.videoCropGeometry = $0 }
            setCString(nil) { self.player.videoAspectRatio = $0 }
        case .fill:
            setCString(nil) { self.player.videoAspectRatio = $0 }
            setCString(ratio) { self.player.videoCropGeometry = $0 }
        case .stretch:
            setCString(nil) { self.player.videoCropGeometry = $0 }
            setCString(ratio) { self.player.videoAspectRatio = $0 }
        }
    }

    private func setCString(_ s: String?, _ apply: (UnsafeMutablePointer<CChar>?) -> Void) {
        guard let s else { apply(nil); return }
        // VLC recopie la valeur : le pointeur n'a besoin d'être valide que pendant l'appel
        s.withCString { apply(UnsafeMutablePointer(mutating: $0)) }
    }

    // ───────────────────────────── Informations ─────────────────────────────

    /// Taille de l'image, codecs, débit : ce qui est lu en ce moment.
    var mediaInfo: MediaInfo {
        var info = MediaInfo()
        guard let media = player.media else { return info }
        let all = media.tracksInformation.compactMap { $0 as? [String: Any] }
        func tracks(_ type: String) -> [[String: Any]] { all.filter { $0[VLCMediaTracksInformationType] as? String == type } }
        func number(_ track: [String: Any], _ key: String) -> Int { (track[key] as? NSNumber)?.intValue ?? 0 }
        func codec(_ track: [String: Any]) -> String? {
            let code = number(track, VLCMediaTracksInformationCodec)
            return code == 0 ? nil : MediaInfo.codec(UInt32(truncatingIfNeeded: code))
        }
        if let v = tracks(VLCMediaTracksInformationTypeVideo).first {
            info.width = number(v, VLCMediaTracksInformationVideoWidth)
            info.height = number(v, VLCMediaTracksInformationVideoHeight)
            info.videoCodec = codec(v)
            let rate = number(v, VLCMediaTracksInformationFrameRate), base = number(v, VLCMediaTracksInformationFrameRateDenominator)
            if rate > 0, base > 0 { info.frameRate = Double(rate) / Double(base) }
        }
        // Les pistes sont dans le même ordre dans les deux listes (leurs numéros, eux, diffèrent parfois)
        let sounds = tracks(VLCMediaTracksInformationTypeAudio)
        let rank = audioTracks.filter { $0.id >= 0 }.firstIndex { $0.id == currentAudio } ?? 0
        if sounds.indices.contains(rank) {
            info.audioCodec = codec(sounds[rank])
            info.channels = number(sounds[rank], VLCMediaTracksInformationAudioChannelsNumber)
            info.sampleRate = number(sounds[rank], VLCMediaTracksInformationAudioRate)
        }
        let stats = media.statistics
        info.bitrate = Double(stats.demuxBitrate) * 8_000_000        // VLC compte en octets par microseconde
        info.lostPictures = Int(stats.lostPictures)
        info.container = media.url?.pathExtension
        return info
    }

    // ───────────────────────────── Événements VLC ─────────────────────────────

    func mediaPlayerStateChanged(_ aNotification: Notification) {
        let signal: PlaybackSupervisor.Signal?
        switch player.state {
        case .playing: signal = .playing
        case .paused: signal = .paused
        case .ended: signal = .ended
        case .error: signal = .failed
        default: signal = nil
        }
        onMain {
            self.refreshTracks()
            if let signal { self.onSignal?(signal) }
        }
    }

    func mediaPlayerTimeChanged(_ aNotification: Notification) {
        // Limité à 4 ou 5 mises à jour par seconde (l'affichage n'a pas besoin de plus)
        let now = Date()
        guard now.timeIntervalSince(lastTimeUpdate) > 0.2 else { return }
        lastTimeUpdate = now
        let t = max(0, Double(player.time.intValue) / 1000), d = length
        onMain {
            if self.audioTracks.isEmpty { self.refreshTracks() }
            self.onTime?(t, d)
        }
    }

    /// Relit les pistes : elles arrivent parfois quelques secondes après l'image.
    func refreshTracks() {
        let audio = Self.tracks(player.audioTrackNames, player.audioTrackIndexes)
        let subtitles = Self.tracks(player.videoSubTitlesNames, player.videoSubTitlesIndexes)
        let a = player.currentAudioTrackIndex, s = player.currentVideoSubTitleIndex
        guard audio != audioTracks || subtitles != subtitleTracks || a != currentAudio || s != currentSubtitle else { return }
        if audio != audioTracks { audioTracks = audio }
        if subtitles != subtitleTracks { subtitleTracks = subtitles }
        if a != currentAudio { currentAudio = a }
        if s != currentSubtitle { currentSubtitle = s }
        onTracks?()
    }

    private static func tracks(_ names: [Any], _ indexes: [Any]) -> [TrackInfo] {
        zip(names, indexes).compactMap { name, index in
            guard let id = (index as? NSNumber)?.int32Value else { return nil }
            return TrackInfo(id: id, vlcName: name as? String ?? "")
        }
    }

    private func onMain(_ work: @escaping () -> Void) {
        if Thread.isMainThread { work() } else { DispatchQueue.main.async(execute: work) }
    }
}
