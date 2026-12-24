import SwiftUI

extension View {
    /// Messages brefs et rappels de programmes, par-dessus l'écran. Le lecteur, présenté à part, a les siens.
    func messages(at edge: Edge = .top) -> some View { modifier(Messages(edge: edge)) }
}

private struct Messages: ViewModifier {
    @EnvironmentObject private var app: AppModel
    let edge: Edge

    func body(content: Content) -> some View {
        content.overlay(alignment: edge == .top ? .top : .bottom) {
            VStack(spacing: Theme.s(8)) {
                if let toast = app.toast {
                    ToastView(toast: toast).transition(.move(edge: edge).combined(with: .opacity))
                }
                if let reminder = app.reminder {
                    ReminderBanner(reminder: reminder).transition(.move(edge: edge).combined(with: .opacity))
                }
            }
            .padding(Edge.Set(edge), Theme.s(12))
            .animation(.spring(response: 0.35, dampingFraction: 0.8), value: app.reminder)
        }
    }
}

/// Programme demandé avec « Me prévenir », une minute avant son début. Sur Apple TV, il ne prend pas la télécommande : ⏯ l'ouvre.
private struct ReminderBanner: View {
    @EnvironmentObject private var app: AppModel
    let reminder: Reminder

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Theme.s(22), style: .continuous)
        VStack(alignment: .leading, spacing: Theme.s(10)) {
            HStack(spacing: Theme.s(12)) {
                Image(systemName: "bell.fill").font(.system(size: Theme.s(18))).foregroundStyle(Theme.gold)
                VStack(alignment: .leading, spacing: Theme.s(2)) {
                    Text(reminder.title).font(Theme.strong(15)).foregroundStyle(Theme.text).lineLimit(2)
                    Text("\(Format.hour(reminder.start)) · \(reminder.channel.name)").font(Theme.body(13)).foregroundStyle(Theme.textDim).lineLimit(1)
                }
                Spacer(minLength: 0)
                #if os(tvOS)
                HStack(spacing: Theme.s(6)) {
                    Image(systemName: "playpause.fill")
                    Text(T("Regarder", "Watch"))
                }
                .font(Theme.label(14)).foregroundStyle(Theme.text)
                #endif
            }
            #if os(iOS)
            HStack(spacing: 10) {
                PillButton(title: T("Regarder", "Watch"), systemImage: "play.fill") { app.watchReminder() }
                PillButton(title: T("Plus tard", "Later"), primary: false) { app.dismissReminder() }
            }
            #endif
        }
        .padding(Theme.s(16))
        .frame(maxWidth: Theme.s(460))
        .background(shape.fill(Theme.surface2.opacity(0.98)))
        .overlay(shape.strokeBorder(Theme.gold.opacity(0.4), lineWidth: 1))
        .shadow(color: .black.opacity(0.45), radius: 18, y: 8)
        .padding(.horizontal, Theme.s(16))
        .accessibilityElement(children: .contain)
    }
}
