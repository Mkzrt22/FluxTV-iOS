#if os(tvOS)
import SwiftUI

/// Apple TV : ajouter sa source, ou garder et restaurer une sauvegarde, depuis un téléphone (QR code).
struct PhonePage: View {
    @EnvironmentObject private var app: AppModel
    @Environment(\.dismiss) private var dismiss
    @Environment(\.scenePhase) private var scenePhase
    @StateObject private var server: PhoneLinkServer
    @State private var connection: Task<Void, Never>?
    /// Source reçue en dernier.
    @State private var sent: Source?

    init(_ purpose: PhoneLink.Purpose) { _server = StateObject(wrappedValue: PhoneLinkServer(purpose)) }

    private var isBackup: Bool { server.purpose == .backup }

    var body: some View {
        ZStack {
            AppBackground()
            HStack(spacing: Theme.s(56)) {
                explanation.frame(maxWidth: Theme.s(420), alignment: .leading)
                code
            }
        }
        .onAppear(perform: open)
        .onDisappear(perform: close)
        .onChange(of: scenePhase) { _, phase in
            // Au retour dans l'app : une page neuve
            if phase == .background { server.pause() } else if phase == .active, server.step == .starting { server.start() }
        }
        .messages()
    }

    private var explanation: some View {
        VStack(alignment: .leading, spacing: Theme.s(16)) {
            Eyebrow(text: isBackup ? T("Sauvegarde et restauration", "Backup and restore") : T("Depuis mon téléphone", "From my phone"))
            Text(T("Scanne ce QR code avec ton téléphone", "Scan this QR code with your phone")).font(Theme.display(26)).foregroundStyle(Theme.text)
            step(1, T("Connecte ton téléphone au même Wi-Fi que ta télé.", "Connect your phone to the same Wi-Fi as your TV."))
            step(2, T("Vise le QR code avec l’appareil photo, puis ouvre le lien.", "Point the camera at the QR code, then open the link."))
            step(3, isBackup ? T("Télécharge la sauvegarde pour la garder, ou choisis un fichier à restaurer.", "Download the backup to keep it, or choose a file to restore.")
                 : T("Colle ton compte Xtream ou ton lien de playlist, puis touche «\u{A0}Envoyer à la télé\u{A0}».", "Paste your Xtream account or playlist link, then tap “Send to the TV”."))
            status.padding(.top, Theme.s(4))
            HStack(spacing: Theme.s(12)) {
                if !server.isOpen, server.step != .starting {
                    PillButton(title: [.noNetwork, .cannotOpen].contains(server.step) ? T("Réessayer", "Retry") : T("Nouveau QR code", "New QR code"),
                               systemImage: "arrow.clockwise") { server.start() }
                }
                PillButton(title: T("Retour", "Back"), systemImage: "chevron.left", primary: false) { dismiss() }
            }
        }
        .fixedSize(horizontal: false, vertical: true)
    }

    private func step(_ n: Int, _ text: String) -> some View {
        HStack(alignment: .top, spacing: Theme.s(12)) {
            Text("\(n)").font(Theme.strong(15)).foregroundStyle(.white)
                .frame(width: Theme.s(28), height: Theme.s(28)).background(Circle().fill(Theme.accentFill))
            Text(text).font(Theme.body(15)).foregroundStyle(Theme.textDim).padding(.top, Theme.s(3))
        }
        .accessibilityElement(children: .combine)
    }

    private var status: some View {
        let (text, isError) = message
        return VStack(alignment: .leading, spacing: Theme.s(8)) {
            HStack(spacing: Theme.s(10)) {
                if server.step == .starting || server.step == .connecting || server.step == .waiting { ProgressView().tint(Theme.accentBright) }
                Text(text).font(Theme.label(15)).foregroundStyle(isError ? Theme.error : Theme.text)
            }
            if server.showsHint {
                Text(T("Le téléphone n’arrive pas à ouvrir la page\u{A0}? Vérifie qu’il est sur le même Wi-Fi que la télé, et pas en 4G ou 5G.",
                       "Your phone can’t open the page? Make sure it’s on the same Wi-Fi as the TV, not on 4G or 5G."))
                    .font(Theme.body(14)).foregroundStyle(Theme.gold)
            }
        }
    }

    private var message: (String, Bool) {
        switch server.step {
        case .starting: return (T("Préparation du QR code…", "Preparing the QR code…"), false)
        case .waiting: return (T("En attente de ton téléphone…", "Waiting for your phone…"), false)
        case .connecting: return (T("Infos reçues\u{A0}: connexion à ton abonnement…", "Details received: connecting to your subscription…"), false)
        case .failed(let why): return (why + " " + T("Tu peux corriger sur ton téléphone.", "You can fix it on your phone."), true)
        case .noNetwork: return (T("Ta télé n’est connectée à aucun réseau local. Branche-la en Wi-Fi ou par câble, puis réessaie.",
                                   "Your TV isn’t connected to a local network. Connect it with Wi-Fi or a cable, then try again."), true)
        case .cannotOpen: return (T("La page pour le téléphone n’a pas pu s’ouvrir. Réessaie.", "The page for your phone couldn’t open. Try again."), true)
        case .tooManyCodes: return (T("Page fermée\u{A0}: trop d’essais avec un mauvais code. Affiche un nouveau QR code pour recommencer.",
                                      "Page closed: too many tries with a wrong code. Show a new QR code to start again."), true)
        case .expired: return (T("Page fermée au bout de 15 minutes. Affiche un nouveau QR code pour recommencer.",
                                 "Page closed after 15 minutes. Show a new QR code to start again."), true)
        }
    }

    private var code: some View {
        VStack(spacing: Theme.s(14)) {
            // Page fermée : QR code estompé, plus personne ne le scanne
            QRCode(text: server.address.isEmpty ? "https://getfluxtv.com" : server.address, size: 230)
                .opacity(server.isOpen ? 1 : server.address.isEmpty ? 0 : 0.18)
            VStack(spacing: Theme.s(4)) {
                Text(T("Pas de QR code\u{A0}? Tape cette adresse dans le navigateur du téléphone\u{A0}:", "No QR code? Type this address into your phone’s browser:"))
                    .font(Theme.body(13)).foregroundStyle(Theme.textDim).multilineTextAlignment(.center)
                Text(verbatim: server.address).font(Theme.mono(15)).foregroundStyle(Theme.text)
            }
            .opacity(server.isOpen ? 1 : 0)
        }
        .frame(width: Theme.s(300))
    }

    // ───────────────────────────── Ce que le téléphone envoie ─────────────────────────────

    private func open() {
        server.onSource = { connect($0) }
        server.export = { [weak app = app] in app?.makeBackup() }
        server.restore = { [weak app = app] data in
            guard let app else { return nil }
            let count = app.restoreBackup(data)
            if count ?? 0 > 0 { app.showToast(T("Sauvegarde restaurée depuis ton téléphone.", "Backup restored from your phone.")) }
            return count
        }
        server.start()
    }

    private func close() {
        connection?.cancel()
        guard server.step == .connecting else { return server.stop() }
        // Source ajoutée à l'instant, ou écran quitté trop tôt : le téléphone a le temps de le savoir
        if app.source != sent { server.report(T("La télé a quitté cet écran\u{A0}: scanne à nouveau le QR code.", "The TV left this screen: scan the QR code again.")) }
        server.stopSoon()
    }

    private func connect(_ source: Source) {
        sent = source
        connection = Task {
            do {
                try await app.connect(source)
                server.report(nil)
                dismiss()
            } catch {
                if !Task.isCancelled { server.report(FluxError.message(error)) }
            }
        }
    }
}
#endif
