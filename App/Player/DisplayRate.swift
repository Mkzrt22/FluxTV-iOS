#if os(tvOS)
import AVFoundation
import AVKit
import UIKit

/**
 Fréquence de la télé calée sur celle de la vidéo (24, 50 ou 60 images par seconde) : des mouvements fluides, sans saccades.
 Seulement si « Faire correspondre la fréquence d'images » est activé dans les réglages de l'Apple TV.
 */
@MainActor
final class DisplayRate {
    private weak var manager: AVDisplayManager?
    private var current: Float = 0

    /// AVKit ne sert ici qu'à la propriété qu'il ajoute à UIWindow. Sans l'une de ses classes, l'app est construite sans lui,
    /// et la première vidéo la faisait planter.
    private static let isAvailable = AVPlayerViewController.isSubclass(of: UIViewController.self)
        && UIWindow.instancesRespond(to: #selector(getter: UIWindow.avDisplayManager))

    func match(_ info: MediaInfo, in window: UIWindow?) {
        guard Self.isAvailable, let manager = window?.avDisplayManager, manager.isDisplayCriteriaMatchingEnabled, info.width > 0, info.height > 0,
              let rate = Self.rate(info.frameRate), abs(rate - current) > 0.05 else { return }
        var format: CMFormatDescription?
        CMVideoFormatDescriptionCreate(allocator: kCFAllocatorDefault, codecType: kCMVideoCodecType_H264, width: Int32(info.width),
                                       height: Int32(info.height), extensions: nil, formatDescriptionOut: &format)
        guard let format else { return }
        current = rate
        self.manager = manager
        manager.preferredDisplayCriteria = AVDisplayCriteria(refreshRate: rate, formatDescription: format)
    }

    /// Une chaîne à 25 images et une à 50 donnent la même fréquence : la télé ne se resynchronise pas à chaque zapping.
    private static func rate(_ frames: Double) -> Float? {
        switch frames {
        case 23..<24.5, 45..<61: return Float(frames)
        case 24.5..<31: return Float(frames * 2)
        default: return nil
        }
    }

    /// La télé revient à sa fréquence d'origine.
    func reset() {
        manager?.preferredDisplayCriteria = nil
        manager = nil
        current = 0
    }
}
#endif
