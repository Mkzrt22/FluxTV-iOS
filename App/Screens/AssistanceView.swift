import SwiftUI
import UIKit

/// Aide, contact et infos techniques (sans rien du compte).
struct AssistanceView: View {
    @EnvironmentObject private var app: AppModel

    /// Page du site, en français ou en anglais (il n'y en a pas en portugais).
    private static var help: String { "https://" + helpPage + "/" }
    private static var helpPage: String { T("getfluxtv.com/assistance", "getfluxtv.com/en/help", "getfluxtv.com/en/help") }
    private static let email = "fluxtv.support@gmail.com"

    #if os(tvOS)
    /// Deux colonnes : tout tient à l'écran (une liste où il n'y a rien à choisir ne défile pas).
    var body: some View {
        HStack(alignment: .top, spacing: Theme.s(56)) {
            VStack(alignment: .leading, spacing: Theme.s(10)) {
                QRCode(text: Self.help, size: 190).padding(.bottom, Theme.s(8))
                Text(T("Aide et questions fréquentes", "Help and FAQ")).font(Theme.title(20)).foregroundStyle(Theme.text)
                Text(T("Scanne ce QR code avec ton téléphone, ou écris-nous\u{A0}:", "Scan this QR code with your phone, or email us:")).font(Theme.body(15)).foregroundStyle(Theme.textDim)
                Text(verbatim: Self.helpPage + "\n" + Self.email).font(Theme.label(15)).foregroundStyle(Theme.accentBright)
            }
            .frame(width: Theme.s(320), alignment: .leading)
            VStack(alignment: .leading, spacing: Theme.s(14)) {
                Text(T("Infos techniques", "Technical info")).font(Theme.title(20)).foregroundStyle(Theme.text)
                ForEach(details, id: \.0) { title, value in
                    HStack(alignment: .firstTextBaseline) {
                        Text(title).foregroundStyle(Theme.textDim)
                        Spacer(minLength: Theme.s(12))
                        Text(value).foregroundStyle(Theme.text)
                    }
                    .font(Theme.label(15))
                    .accessibilityElement(children: .combine)
                }
                Text(Self.privacy).font(Theme.body(13)).foregroundStyle(Theme.textFaint)
            }
        }
        .fixedSize(horizontal: false, vertical: true)
        .tvReadable()
        .padding(Theme.readableMargin)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .fluxScreen()
    }
    #else
    var body: some View {
        List {
            Section {
                if let help = URL(string: Self.help) {
                    Link(destination: help) { Label(T("Aide et questions fréquentes", "Help and FAQ"), systemImage: "questionmark.circle") }
                }
                if let mail {
                    Link(destination: mail) { Label(T("Écrire à l’assistance", "Email support"), systemImage: "envelope") }
                }
            } footer: { Text(verbatim: Self.email) }

            Section {
                ForEach(details, id: \.0) { title, value in
                    HStack(alignment: .firstTextBaseline) {
                        Text(title).foregroundStyle(Theme.text)
                        Spacer(minLength: Theme.s(12))
                        Text(value).foregroundStyle(Theme.textDim).multilineTextAlignment(.trailing)
                    }
                }
                Button {
                    UIPasteboard.general.string = report
                    app.showToast(T("Infos copiées", "Info copied"))
                } label: { Label(T("Copier ces infos", "Copy this info"), systemImage: "doc.on.doc") }
            } header: { ListHeader(T("Infos techniques", "Technical info")) } footer: {
                ListFooter(Self.privacy)
            }
        }
        .fluxList()
        .screenTitle(T("Assistance", "Support"))
    }
    #endif

    private static var privacy: String {
        T("Ni ton serveur ni tes identifiants n’y figurent\u{A0}: tu peux les envoyer sans crainte.", "Your server and login details aren’t included: you can send this safely.")
    }

    /// « 1.3 (17) »
    static var version: String {
        let info = Bundle.main.infoDictionary
        return "\(info?["CFBundleShortVersionString"] as? String ?? "") (\(info?["CFBundleVersion"] as? String ?? ""))"
    }

    private var details: [(String, String)] {
        let device = UIDevice.current, settings = app.settings
        var out = [("FluxTV", Self.version), (T("Appareil", "Device"), "\(Self.model) · \(device.systemName) \(device.systemVersion)"),
                   (T("Langue", "Language"), Lang.name(app.language))]
        switch app.source {
        case .xtream?: out.append(("Source", T("Compte Xtream", "Xtream account")))
        case .playlist(_, let epg)?: out.append(("Source", T("Playlist M3U", "M3U playlist") + (epg == nil ? "" : " + XMLTV")))
        case .demo?: out.append(("Source", T("Démo hors ligne", "Offline demo")))
        case nil: break
        }
        if let live = app.live { out.append((T("Chaînes", "Channels"), String(live.channels.count))) }
        out.append((T("Format du direct", "Live format"), settings.liveFormat == "auto" ? "auto (\(app.liveExtension))" : settings.liveFormat))
        out.append((T("Mémoire tampon", "Buffer"), MediaInfo.number(Double(settings.networkCaching) / 1000) + " s"))
        return out
    }

    private var report: String { details.map { "\($0.0): \($0.1)" }.joined(separator: "\n") }

    private var mail: URL? {
        var link = URLComponents()
        link.scheme = "mailto"
        link.path = Self.email
        link.queryItems = [URLQueryItem(name: "subject", value: "FluxTV \(Self.version)"), URLQueryItem(name: "body", value: "\n\n\n" + report)]
        return link.url
    }

    /// Modèle exact (« iPhone16,1 ») : l'app n'a que « iPhone » sinon.
    private static var model: String {
        var info = utsname()
        uname(&info)
        let name = withUnsafeBytes(of: &info.machine) { String(decoding: $0.prefix { $0 != 0 }, as: UTF8.self) }
        return name.isEmpty ? UIDevice.current.model : name
    }
}
