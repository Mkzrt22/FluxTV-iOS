import Foundation
import MediaPlayer
import UIKit

/**
 Centre de contrôle, écouteurs, clavier, télécommande de l'iPhone pour l'Apple TV : ce qui est lu, et ses commandes. Tout est retiré
 quand l'app quitte l'écran (FluxTV ne continue pas en arrière-plan).
 */
@MainActor
final class NowPlaying {
    private weak var session: PlayerSession?
    private var targets: [(command: MPRemoteCommand, target: Any)] = []
    private var artwork: (address: String, picture: MPMediaItemArtwork)?
    private var loading: String?

    func start(_ session: PlayerSession) {
        self.session = session
        if targets.isEmpty { listen() }
        update(session)
    }

    func stop() {
        for t in targets { t.command.removeTarget(t.target) }
        targets = []
        MPNowPlayingInfoCenter.default().nowPlayingInfo = nil
    }

    func update(_ session: PlayerSession) {
        guard !targets.isEmpty else { return }
        let item = session.item, center = MPRemoteCommandCenter.shared()
        // Titre d'un contenu pour adultes : jamais sur l'écran verrouillé
        let secret = item.ref.adult == true
        var info: [String: Any] = [
            MPMediaItemPropertyTitle: secret ? "FluxTV" : item.title,
            MPNowPlayingInfoPropertyMediaType: MPNowPlayingInfoMediaType.video.rawValue,
            MPNowPlayingInfoPropertyIsLiveStream: item.isLive,
            MPNowPlayingInfoPropertyPlaybackRate: session.phase == .playing && !session.isPaused ? (item.isLive ? 1 : session.speed) : 0,
        ]
        if !secret, let subtitle = item.isLive ? session.programme?.title : item.subtitle { info[MPMediaItemPropertyArtist] = subtitle }
        if !item.isLive {
            info[MPMediaItemPropertyPlaybackDuration] = session.clock.duration
            info[MPNowPlayingInfoPropertyElapsedPlaybackTime] = session.clock.time
        }
        if !secret, let address = item.artwork, !address.isEmpty {
            if let artwork, artwork.address == address { info[MPMediaItemPropertyArtwork] = artwork.picture } else { load(address) }
        }
        MPNowPlayingInfoCenter.default().nowPlayingInfo = info

        #if os(tvOS)
        // Direct : ⏯ ouvre les options (voir `PlayerView`), ce n'est pas une pause
        let mayPause = !item.isLive
        #else
        let mayPause = true
        #endif
        for command in [center.playCommand, center.pauseCommand, center.togglePlayPauseCommand] { command.isEnabled = mayPause }
        for command in [center.skipForwardCommand, center.skipBackwardCommand, center.changePlaybackPositionCommand] { command.isEnabled = session.isSeekable }
        center.nextTrackCommand.isEnabled = item.isLive ? session.channels.count > 1 : session.hasNextEpisode
        center.previousTrackCommand.isEnabled = item.isLive && session.channels.count > 1
    }

    private func listen() {
        let center = MPRemoteCommandCenter.shared()
        center.skipForwardCommand.preferredIntervals = [10]
        center.skipBackwardCommand.preferredIntervals = [10]
        on(center.playCommand) { s, _ in s.resume() }
        on(center.pauseCommand) { s, _ in s.pause() }
        on(center.togglePlayPauseCommand) { s, _ in s.togglePause() }
        on(center.skipForwardCommand) { s, _ in s.jump(by: 10) }
        on(center.skipBackwardCommand) { s, _ in s.jump(by: -10) }
        on(center.nextTrackCommand) { s, _ in if s.item.isLive { s.zap(by: 1) } else { s.playNext() } }
        on(center.previousTrackCommand) { s, _ in s.zap(by: -1) }
        on(center.changePlaybackPositionCommand) { s, position in if let position { s.seek(to: position) } }
    }

    private func on(_ command: MPRemoteCommand, _ action: @escaping @MainActor (PlayerSession, TimeInterval?) -> Void) {
        let target = command.addTarget { [weak self] event in
            let position = (event as? MPChangePlaybackPositionCommandEvent)?.positionTime
            Task { @MainActor [weak self] in
                guard let self, let session = self.session else { return }
                action(session, position)
                self.update(session)
            }
            return .success
        }
        targets.append((command, target))
    }

    private func load(_ address: String) {
        guard loading != address else { return }
        loading = address
        Task {
            guard let image = await ImageLoader.shared.image(address, maxPixel: 600) else { return }
            artwork = (address, MPMediaItemArtwork(boundsSize: image.size) { _ in image })
            if let session, session.item.artwork == address { update(session) }
        }
    }
}
