import Foundation

/// Minuterie de mise en veille : le lecteur se ferme à l'heure dite, après un message une minute avant.
struct SleepTimer: Equatable, Sendable {
    enum Choice: Hashable, Sendable { case minutes(Int), endOfProgramme }
    enum Event: Equatable { case warning, stop }

    static let minutes = [15, 30, 45, 60, 90, 120]

    let choice: Choice
    let end: Date
    private var warned = false

    init(minutes: Int, now: Date = Date()) {
        choice = .minutes(minutes)
        end = now.addingTimeInterval(TimeInterval(minutes * 60))
    }

    /// Direct : fin du programme en cours.
    init(programme: Programme) {
        choice = .endOfProgramme
        end = programme.stop
    }

    /// À appeler régulièrement : rend chaque événement une seule fois.
    mutating func check(now: Date = Date()) -> Event? {
        let left = end.timeIntervalSince(now)
        if left <= 0 { return .stop }
        if left <= 60, !warned { warned = true; return .warning }
        return nil
    }
}
