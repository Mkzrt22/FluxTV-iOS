import Foundation

/// Informations techniques d'une vidéo, telles que le moteur les donne, mises en mots.
struct MediaInfo: Equatable, Sendable {
    var width = 0
    var height = 0
    /// Images par seconde (0 : inconnu).
    var frameRate: Double = 0
    var videoCodec: String?
    var audioCodec: String?
    var channels = 0
    var sampleRate = 0
    /// Débit reçu, en bits par seconde.
    var bitrate: Double = 0
    var lostPictures = 0
    /// « ts », « m3u8 », « mkv »…
    var container: String?

    struct Line: Identifiable, Equatable, Sendable {
        var id: String { title }
        let title: String
        let value: String
    }

    var lines: [Line] {
        var out: [Line] = []
        if width > 0, height > 0 {
            let rate = frameRate > 0 ? " · " + T("\(MediaInfo.number(frameRate)) images/s", "\(MediaInfo.number(frameRate)) fps", "\(MediaInfo.number(frameRate)) fps") : ""
            out.append(Line(title: T("Image", "Picture"), value: "\(width) × \(height)" + rate))
        }
        if let videoCodec { out.append(Line(title: T("Vidéo", "Video"), value: videoCodec)) }
        if let audioCodec {
            let more = [channels > 0 ? MediaInfo.layout(channels) : nil, sampleRate > 0 ? MediaInfo.number(Double(sampleRate) / 1000) + " kHz" : nil]
            out.append(Line(title: T("Son", "Sound"), value: ([audioCodec] + more.compactMap { $0 }).joined(separator: " · ")))
        }
        if let container, !container.isEmpty { out.append(Line(title: "Format", value: container.uppercased())) }
        if bitrate > 0 { out.append(Line(title: T("Débit reçu", "Incoming bitrate"), value: MediaInfo.number(bitrate / 1_000_000) + " Mbit/s")) }
        out.append(Line(title: T("Images perdues", "Dropped frames"), value: String(lostPictures)))
        return out
    }

    /// « 25 », « 23,98 » (virgule en français et en portugais).
    static func number(_ v: Double) -> String {
        let rounded = (v * 100).rounded() / 100
        let s = rounded == rounded.rounded() ? String(Int(rounded)) : String(format: "%.2f", rounded).replacingOccurrences(of: "0+$", with: "", options: .regularExpression)
        return Tr.language == .en ? s : s.replacingOccurrences(of: ".", with: ",")
    }

    static func layout(_ channels: Int) -> String {
        switch channels {
        case 1: return "Mono"
        case 2: return T("Stéréo", "Stereo")
        case 6: return "5.1"
        case 8: return "7.1"
        default: return T("\(channels) canaux", "\(channels) channels", "\(channels) canais")
        }
    }

    /// Nom courant d'un codec, d'après ses quatre lettres dans VLC (« h264 », « a52 »…).
    static func codec(_ fourcc: UInt32) -> String {
        let raw = String(decoding: [0, 8, 16, 24].map { UInt8(truncatingIfNeeded: fourcc >> $0) }, as: UTF8.self)
            .trimmingCharacters(in: .whitespaces.union(CharacterSet(charactersIn: "\0")))
        let names = ["h264": "H.264", "avc1": "H.264", "hevc": "HEVC (H.265)", "hev1": "HEVC (H.265)", "hvc1": "HEVC (H.265)", "mpgv": "MPEG-2", "mp2v": "MPEG-2",
                     "mp1v": "MPEG-1", "mp4v": "MPEG-4", "divx": "MPEG-4", "xvid": "MPEG-4", "av01": "AV1", "vp80": "VP8", "vp90": "VP9", "vp09": "VP9", "vc-1": "VC-1", "wvc1": "VC-1",
                     "mp4a": "AAC", "aac": "AAC", "a52": "AC3 (Dolby Digital)", "ac-3": "AC3 (Dolby Digital)", "eac3": "E-AC3 (Dolby Digital+)", "ec-3": "E-AC3 (Dolby Digital+)",
                     "trhd": "TrueHD", "mlp": "MLP", "dts": "DTS", "mpga": "MPEG Audio", "mp2a": "MPEG Audio", "mp3": "MP3", "flac": "FLAC", "opus": "Opus", "vorb": "Vorbis",
                     "araw": "PCM", "s16l": "PCM", "s24l": "PCM", "lpcm": "PCM"]
        return names[raw.lowercased()] ?? raw.uppercased()
    }
}

/// Taille des sous-titres : part de la hauteur de l'image (1/20 à 1/9), comme la compte VLC.
enum SubtitleSize: String, CaseIterable, Codable, Sendable {
    case small, normal, large, huge

    var divider: Int {
        switch self {
        case .small: return 20
        case .normal: return 16
        case .large: return 12
        case .huge: return 9
        }
    }

    var label: String {
        switch self {
        case .small: return T("Petite", "Small")
        case .normal: return T("Normale", "Normal")
        case .large: return T("Grande", "Large")
        case .huge: return T("Très grande", "Very large")
        }
    }
}

/// Vitesses de lecture proposées (films, épisodes, replays).
enum PlaybackSpeed {
    static let all: [Double] = [0.75, 1, 1.25, 1.5, 2]
    static func label(_ v: Double) -> String { v == 1 ? T("Normale", "Normal") : MediaInfo.number(v) + "×" }
}
