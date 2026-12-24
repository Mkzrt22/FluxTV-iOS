import Foundation

/**
 Quand inviter à noter l'app : à qui s'en sert vraiment (plusieurs jours, plusieurs heures en tout), en fermant une lecture
 assez longue qui s'est bien passée. Une seule fois. Mêmes règles que sur Xbox.
 */
struct RatePolicy: Codable, Equatable {
    static let daysNeeded = 3
    static let secondsNeeded: Double = 2 * 3600
    static let sessionNeeded: Double = 10 * 60

    private(set) var days = 0
    private(set) var lastDay = ""
    private(set) var seconds: Double = 0
    var asked = false

    /// Lecture terminée. True : c'est le bon moment pour demander.
    mutating func add(_ watched: Double, failed: Bool, now: Date = Date(), calendar: Calendar = .current) -> Bool {
        guard watched > 0, watched.isFinite else { return false }
        seconds += watched
        let d = calendar.dateComponents([.year, .month, .day], from: now), day = "\(d.year ?? 0)-\(d.month ?? 0)-\(d.day ?? 0)"
        if day != lastDay {
            days += 1
            lastDay = day
        }
        return !asked && !failed && days >= RatePolicy.daysNeeded && seconds >= RatePolicy.secondsNeeded && watched >= RatePolicy.sessionNeeded
    }
}
