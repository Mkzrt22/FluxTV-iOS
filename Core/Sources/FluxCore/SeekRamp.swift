import Foundation

/// Avance et retour rapides : des appuis rapprochés dans le même sens, ou une touche maintenue, font des pas de plus en plus grands.
struct SeekRamp: Equatable, Sendable {
    private var count = 0
    private var forward = true
    private var last = Date.distantPast

    /// Pas à faire, en secondes (négatif : retour).
    mutating func step(forward: Bool, now: Date = Date()) -> Double {
        count = forward == self.forward && now.timeIntervalSince(last) < 1 ? count + 1 : 0
        self.forward = forward
        last = now
        let size: Double
        switch count {
        case ..<4: size = 10
        case ..<8: size = 30
        case ..<14: size = 60
        case ..<22: size = 180
        default: size = 300
        }
        return forward ? size : -size
    }
}
