import Foundation
#if os(iOS)
import UserNotifications
#endif

/**
 Rappels de programmes quand FluxTV n'est pas ouvert : notifications de l'iPhone et de l'iPad, posées sur l'appareil (aucun
 serveur). L'Apple TV n'en affiche pas : là, le rappel ne paraît que dans l'app ouverte.
 */
@MainActor
final class Notices: NSObject {
    /// Notification touchée : identifiant de la chaîne à ouvrir.
    var onOpen: ((String) -> Void)?

    #if os(iOS)
    override init() {
        super.init()
        UNUserNotificationCenter.current().delegate = self
    }

    /// Demande l'accord une seule fois (iOS s'en souvient). False : refusé.
    func ask() async -> Bool { (try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound])) ?? false }

    /// Notifications remises à jour d'après les rappels en place.
    func update(_ reminders: [Reminder]) {
        let center = UNUserNotificationCenter.current()
        center.removeAllPendingNotificationRequests()
        for r in reminders {
            let wait = r.start.addingTimeInterval(-LibraryData.reminderLead).timeIntervalSinceNow
            guard wait > 0 else { continue }
            let content = UNMutableNotificationContent(), hour = Format.hour(r.start)
            content.title = r.title
            content.body = T("À \(hour) sur \(r.channel.name)", "At \(hour) on \(r.channel.name)", "Às \(hour) em \(r.channel.name)")
            content.sound = .default
            content.userInfo = ["channel": r.channel.id]
            center.add(UNNotificationRequest(identifier: r.id, content: content, trigger: UNTimeIntervalNotificationTrigger(timeInterval: wait, repeats: false)))
        }
    }
    #else
    func ask() async -> Bool { false }
    func update(_ reminders: [Reminder]) {}
    #endif
}

#if os(iOS)
extension Notices: UNUserNotificationCenterDelegate {
    /// App ouverte : son propre message suffit.
    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification) async -> UNNotificationPresentationOptions { [] }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse) async {
        guard let channel = response.notification.request.content.userInfo["channel"] as? String else { return }
        await MainActor.run { onOpen?(channel) }
    }
}
#endif
