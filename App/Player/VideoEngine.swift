import Foundation
import UIKit
import Combine
import AVFoundation
#if os(tvOS)
import TVVLCKit
#else
import MobileVLCKit
#endif

/// Piste audio ou de sous-titres.
struct MediaTrack: Identifiable, Hashable {
    let id: Int32
    let name: String
}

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

/// Position et durée, en secondes (durée 0 = direct). À part : elles changent plusieurs fois par seconde, et seule la barre
/// d'avancement est à redessiner.
final class PlaybackClock: ObservableObject {
    @Published var time: Double = 0
    @Published var duration: Double = 0
}

/**
 Moteur de lecture : VLC (VLCKit). Il lit tout ce que les fournisseurs envoient — flux
 MPEG-TS du direct, HLS, films MKV / AVI, son AC3, E-AC3 et DTS — là où le lecteur d'Apple
 refuse la moitié des formats. Il ne décide de rien : ce qu'il annonce part à la séance de lecture (`PlayerSession`).
 */
final class VideoEngine: NSObject, ObservableObject, VLCMediaPlayerDelegate {
    @Published private(set) var audioTracks: [MediaTrack] = []
    @Published private(set) var subtitleTracks: [MediaTrack] = []
    @Published private(set) var currentAudio: Int32 = -1
    @Published private(set) var currentSubtitle: Int32 = -1
    @Published private(set) var aspect: AspectMode = .fit

    let clock = PlaybackClock()

    /// Lecture, pause, fin, erreur (sur le fil principal).
    var onSignal: ((PlaybackSupervisor.Signal) -> Void)?
    /// Position et durée, tant que l'image avance (sur le fil principal).
    var onTime: ((Double, Double) -> Void)?

    let view: UIView = {
        let v = UIView()
        v.backgroundColor = .black
        v.isUserInteractionEnabled = false
        return v
    }()

    private let player = VLCMediaPlayer()
    private var lastTimeUpdate = Date.distantPast

    override init() {
        super.init()
        player.delegate = self
        player.drawable = view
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

    // ───────────────────────────── Ouverture ─────────────────────────────

    /// Ouvre un contenu. `caching` : mémoire tampon réseau (ms).
    func open(_ item: PlayItem, caching: Int) {
        let media = VLCMedia(url: item.url)
        if !item.url.isFileURL {
            let buffer = item.isLive ? caching : max(caching, 3000)
            media.addOption(":network-caching=\(buffer)")
            media.addOption(":live-caching=\(buffer)")
            media.addOption(":http-reconnect")
            if let ua = item.userAgent, !ua.isEmpty { media.addOption(":http-user-agent=\(ua)") }
        }
        if let start = item.startAt, start > 5 { media.addOption(":start-time=\(Int(start))") }
        onMain {
            self.clock.time = item.startAt ?? 0
            self.clock.duration = 0
            if !self.audioTracks.isEmpty { self.audioTracks = [] }
            if !self.subtitleTracks.isEmpty { self.subtitleTracks = [] }
        }
        lastTimeUpdate = Date()          // une dernière position du flux précédent peut encore arriver : ignorée
        player.media = media
        player.play()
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

    /// Une image est affichée.
    var hasPicture: Bool { player.hasVideoOut }

    var isSeekable: Bool { player.isSeekable && clock.duration > 0 }

    func seek(to seconds: Double) {
        player.time = VLCTime(int: Int32(seconds * 1000))
        onMain { self.clock.time = seconds }
    }

    func selectAudio(_ id: Int32) {
        player.currentAudioTrackIndex = id
        onMain { self.currentAudio = id }
    }

    func selectSubtitle(_ id: Int32) {
        player.currentVideoSubTitleIndex = id
        onMain { self.currentSubtitle = id }
    }

    func setAspect(_ mode: AspectMode) {
        onMain { self.aspect = mode }
        aspectMode = mode
        applyAspect()
    }

    private var aspectMode: AspectMode = .fit

    /// Recadrage d'après les proportions de l'écran (remplir) ou déformation (étiré).
    func applyAspect() {
        let size = view.bounds.size
        let ratio: String? = size.width > 0 && size.height > 0
            ? "\(Int(size.width.rounded())):\(Int(size.height.rounded()))" : nil
        switch aspectMode {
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
        refreshTracks()
        if let signal { onMain { self.onSignal?(signal) } }
    }

    func mediaPlayerTimeChanged(_ aNotification: Notification) {
        // Limité à 4 ou 5 mises à jour par seconde (l'affichage n'a pas besoin de plus)
        let now = Date()
        guard now.timeIntervalSince(lastTimeUpdate) > 0.2 else { return }
        lastTimeUpdate = now
        let t = max(0, Double(player.time.intValue) / 1000)
        let lengthMs = player.media?.length.intValue ?? 0
        let d = lengthMs > 0 ? Double(lengthMs) / 1000 : 0
        onMain {
            if abs(self.clock.duration - d) > 0.5 { self.clock.duration = d }
            if self.audioTracks.isEmpty { self.refreshTracks() }
            self.onTime?(t, d)
        }
    }

    private func refreshTracks() {
        let audio = Self.tracks(names: player.audioTrackNames, indexes: player.audioTrackIndexes)
        let subs = Self.tracks(names: player.videoSubTitlesNames, indexes: player.videoSubTitlesIndexes)
        let a = player.currentAudioTrackIndex
        let s = player.currentVideoSubTitleIndex
        onMain {
            if audio != self.audioTracks { self.audioTracks = audio }
            if subs != self.subtitleTracks { self.subtitleTracks = subs }
            self.currentAudio = a
            self.currentSubtitle = s
        }
    }

    private static func tracks(names: [Any], indexes: [Any]) -> [MediaTrack] {
        zip(names, indexes).compactMap { name, index in
            let id: Int32
            if let n = index as? NSNumber { id = n.int32Value } else if let i = index as? Int { id = Int32(i) } else { return nil }
            let label = (name as? String).map(Self.trackLabel) ?? T("Piste \(id)", "Track \(id)", "Faixa \(id)")
            return MediaTrack(id: id, name: id < 0 ? T("Désactivés", "Off") : label)
        }
    }

    /// « Track 1 - [French] » → « Français » (ou « French » en anglais) pour les langues courantes.
    static func trackLabel(_ raw: String) -> String {
        var s = raw
        if let open = s.lastIndex(of: "["), let close = s.lastIndex(of: "]"), open < close {
            s = String(s[s.index(after: open)..<close])
        } else if let dash = s.range(of: " - ") {
            s = String(s[dash.upperBound...])
        }
        let fr = T("Français", "French"), en = T("Anglais", "English"), de = T("Allemand", "German"),
            es = T("Espagnol", "Spanish"), it = T("Italien", "Italian"), ar = T("Arabe", "Arabic")
        let names = ["french": fr, "english": en, "german": de, "spanish": es,
                     "italian": it, "arabic": ar, "portuguese": T("Portugais", "Portuguese"), "dutch": T("Néerlandais", "Dutch"),
                     "fre": fr, "fra": fr, "eng": en, "ger": de, "deu": de,
                     "spa": es, "ita": it, "ara": ar, "disable": T("Désactivés", "Off")]
        let key = s.trimmingCharacters(in: .whitespaces).lowercased()
        return names[key] ?? s.trimmingCharacters(in: .whitespaces)
    }

    private func onMain(_ work: @escaping () -> Void) {
        if Thread.isMainThread { work() } else { DispatchQueue.main.async(execute: work) }
    }
}
