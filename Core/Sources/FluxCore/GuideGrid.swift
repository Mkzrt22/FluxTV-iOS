import Foundation

/// Case d'une ligne du guide en grille : un programme, ou un trou dont le guide ne dit rien.
struct GuideCell: Identifiable, Hashable, Sendable {
    /// Bornes de la case, coupées à la fenêtre.
    let start: Date
    let stop: Date
    let programme: Programme?

    var id: Date { start }
    var length: TimeInterval { stop.timeIntervalSince(start) }

    /// Trou trop court pour une case : il s'ajoute à la case d'avant.
    static let shortestGap: TimeInterval = 120

    /**
     Cases qui couvrent toute la fenêtre, sans trou ni chevauchement : la somme de leurs longueurs est toujours celle de la
     fenêtre. `list` : programmes déjà triés (`Programme.window`).
     */
    static func row(_ list: [Programme], from: Date, to: Date) -> [GuideCell] {
        guard to > from else { return [] }
        var out: [GuideCell] = [], at = from
        func fill(to end: Date) {
            guard end > at else { return }
            if let last = out.last, end.timeIntervalSince(at) < shortestGap {
                out[out.count - 1] = GuideCell(start: last.start, stop: end, programme: last.programme)
            } else {
                out.append(GuideCell(start: at, stop: end, programme: nil))
            }
            at = end
        }
        for p in list where p.stop > at && p.start < to {
            if p.start > at {
                // Trou très court au tout début : le programme commence avec la fenêtre
                if !(out.isEmpty && p.start.timeIntervalSince(at) < shortestGap) { fill(to: p.start) }
            }
            let end = min(p.stop, to)
            out.append(GuideCell(start: at, stop: end, programme: p))
            at = end
        }
        fill(to: to)
        return out
    }
}

/// Fenêtre d'heures du guide en grille.
struct GuideWindow: Hashable, Sendable {
    let start: Date
    let length: TimeInterval
    var end: Date { start.addingTimeInterval(length) }

    /// Heures lisibles : la fenêtre commence toujours à une demi-heure pile.
    static let step: TimeInterval = 1800

    init(start: Date, length: TimeInterval) {
        self.start = Date(timeIntervalSince1970: (start.timeIntervalSince1970 / GuideWindow.step).rounded(.down) * GuideWindow.step)
        self.length = length
    }

    /// Autour de maintenant : la demi-heure en cours d'abord.
    static func now(_ length: TimeInterval, _ now: Date = Date()) -> GuideWindow { GuideWindow(start: now, length: length) }

    func moved(by seconds: TimeInterval) -> GuideWindow { GuideWindow(start: start.addingTimeInterval(seconds), length: length) }

    /// Repères du haut de la grille, toutes les demi-heures.
    var marks: [Date] { stride(from: 0, to: length, by: GuideWindow.step).map { start.addingTimeInterval($0) } }

    /// Place d'un moment dans la fenêtre, de 0 à 1 ; nil : en dehors.
    func place(_ date: Date) -> Double? {
        let x = date.timeIntervalSince(start) / length
        return (0...1).contains(x) ? x : nil
    }
}
