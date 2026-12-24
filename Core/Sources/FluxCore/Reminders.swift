import Foundation

/// Rappel d'un programme à venir (« Me prévenir »).
struct Reminder: Codable, Hashable, Identifiable, Sendable {
    let channel: ContentRef
    let title: String
    let start: Date
    let stop: Date

    var id: String { Reminder.id(channel.id, start) }
    static func id(_ channelId: String, _ start: Date) -> String { "\(channelId)@\(Int(start.timeIntervalSince1970))" }

    init(channel: ContentRef, programme: Programme) {
        self.channel = channel
        title = programme.title
        start = programme.start
        stop = programme.stop
    }
}

extension LibraryData {
    static let remindersMax = 50
    /// Le rappel paraît une minute avant le début.
    static let reminderLead: TimeInterval = 60

    func hasReminder(_ channelId: String, _ programme: Programme) -> Bool {
        let id = Reminder.id(channelId, programme.start)
        return reminders.contains { $0.id == id }
    }

    /// Ajoute un rappel (rangés par heure). False : déjà commencé, déjà là, ou plus de place.
    @discardableResult
    mutating func addReminder(_ r: Reminder, now: Date = Date()) -> Bool {
        purgeReminders(now: now)
        guard r.start > now, reminders.count < LibraryData.remindersMax, !reminders.contains(where: { $0.id == r.id }) else { return false }
        reminders.append(r)
        reminders.sort { ($0.start, $0.id) < ($1.start, $1.id) }
        return true
    }

    mutating func removeReminder(_ id: String) { reminders.removeAll { $0.id == id } }

    /// Oublie les programmes finis.
    mutating func purgeReminders(now: Date = Date()) { reminders.removeAll { $0.stop <= now } }

    /// Rappel à montrer maintenant : programme qui commence dans la minute, ou commencé depuis moins de 5 minutes.
    func dueReminder(now: Date = Date()) -> Reminder? {
        reminders.first { $0.start.addingTimeInterval(-LibraryData.reminderLead) <= now && now < min($0.stop, $0.start.addingTimeInterval(300)) }
    }

    /// Prochain moment où un rappel sera à montrer.
    func nextReminder(now: Date = Date()) -> Date? {
        reminders.map { $0.start.addingTimeInterval(-LibraryData.reminderLead) }.filter { $0 > now }.min()
    }
}
