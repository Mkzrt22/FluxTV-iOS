import SwiftUI

/// Premier lancement : compte Xtream, lien de playlist M3U, ou démonstration. `isChange` : la source en place reste tant que
/// la nouvelle ne fonctionne pas.
struct SetupView: View {
    @EnvironmentObject private var app: AppModel
    var isChange = false

    enum Mode: String, CaseIterable { case xtream, playlist }

    @State private var mode: Mode = .xtream
    @State private var server = ""
    @State private var username = ""
    @State private var password = ""
    @State private var playlistURL = ""
    @State private var epgURL = ""
    @State private var error: String?
    @State private var connection: Task<Void, Never>?
    #if os(tvOS)
    @State private var showsPhone = false
    #endif
    private var busy: Bool { connection != nil }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Theme.s(18)) {
                BrandLogo(size: 44)
                    .padding(.bottom, Theme.s(4))
                VStack(alignment: .leading, spacing: Theme.s(6)) {
                    Text(isChange ? T("Changer de source", "Change source") : T("Bienvenue", "Welcome"))
                        .font(Theme.display(30)).foregroundStyle(Theme.text)
                    Text(isChange
                         ? T("Ta source actuelle reste en place tant que la nouvelle ne fonctionne pas.", "Your current source stays until the new one works.")
                         : T("Ajoute ton abonnement\u{A0}: FluxTV affiche tes chaînes, ton guide TV, tes films et tes séries.",
                             "Add your subscription: FluxTV shows your channels, TV guide, movies and series."))
                        .font(Theme.bodyRegular(15)).foregroundStyle(Theme.textDim)
                        .fixedSize(horizontal: false, vertical: true)
                }

                #if os(tvOS)
                Button { showsPhone = true } label: {
                    HStack(spacing: Theme.s(16)) {
                        Image(systemName: "qrcode").font(.system(size: Theme.s(28), weight: .semibold)).foregroundStyle(Theme.accentBright)
                        VStack(alignment: .leading, spacing: Theme.s(3)) {
                            Text(T("Depuis mon téléphone", "From my phone")).font(Theme.title(17)).foregroundStyle(Theme.text)
                            Text(T("Scanne un QR code et tape tout sur ton téléphone. Le plus simple.", "Scan a QR code and type everything on your phone. The easiest way."))
                                .font(Theme.body(14)).foregroundStyle(Theme.textDim)
                        }
                        Spacer(minLength: 0)
                    }
                    .padding(Theme.s(16))
                    .background(RoundedRectangle(cornerRadius: Theme.s(16), style: .continuous).fill(Theme.glassStrong))
                }
                .buttonStyle(FluxButtonStyle(focusScale: 1.03, cornerRadius: 16))
                .disabled(busy)
                #endif

                Picker(T("Type de source", "Source type"), selection: $mode) {
                    Text(T("Compte Xtream", "Xtream account")).tag(Mode.xtream)
                    Text(T("Playlist M3U", "M3U playlist")).tag(Mode.playlist)
                }
                .pickerStyle(.segmented)

                if mode == .xtream {
                    xtreamFields
                } else {
                    playlistFields
                }

                if let error {
                    HStack(alignment: .top, spacing: Theme.s(8)) {
                        Image(systemName: "exclamationmark.circle.fill").foregroundStyle(Theme.error)
                        Text(error).font(Theme.body(14)).foregroundStyle(Theme.error).fixedSize(horizontal: false, vertical: true)
                    }
                    .transition(.opacity)
                }

                // Côte à côte s'il y a la place, sinon l'un sous l'autre (iPhone)
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: Theme.s(12)) { actionButtons }
                    VStack(alignment: .leading, spacing: Theme.s(10)) { actionButtons }
                }
                .padding(.top, Theme.s(4))

                if isChange {
                    PillButton(title: T("Garder ma source actuelle", "Keep my current source"), systemImage: "xmark", primary: false) {
                        app.changingSource = false
                    }
                }

                Text(T("FluxTV est un lecteur\u{A0}: il ne fournit aucune chaîne ni aucun contenu. Utilise uniquement des sources auxquelles tu as légalement accès. Tes identifiants restent chiffrés sur cet appareil.",
                       "FluxTV is a player: it provides no channels or content. Only use sources you have legal access to. Your login details stay encrypted on this device."))
                    .font(Theme.bodyRegular(12))
                    .foregroundStyle(Theme.textFaint)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.top, Theme.s(8))
            }
            .padding(Theme.s(28))
            .frame(maxWidth: Theme.s(560))
            .background(RoundedRectangle(cornerRadius: Theme.s(28), style: .continuous).fill(Theme.surface.opacity(0.82)))
            .overlay(RoundedRectangle(cornerRadius: Theme.s(28), style: .continuous).strokeBorder(Theme.stroke, lineWidth: 1))
            .padding(.horizontal, Theme.pagePadding)
            .padding(.vertical, Theme.s(40))
            .frame(maxWidth: .infinity)
        }
        .scrollDismissesKeyboardIfAvailable()
        .onAppear { fill() }
        // Écran refermé pendant la connexion : la source en place ne change pas
        .onDisappear { connection?.cancel() }
        #if os(tvOS)
        .fullScreenCover(isPresented: $showsPhone) { PhonePage(.source).environmentObject(app) }
        #endif
        .animation(.easeInOut(duration: 0.2), value: mode)
        .animation(.easeInOut(duration: 0.2), value: error)
    }

    @ViewBuilder private var actionButtons: some View {
        if let embedded = EmbeddedAccount.load(), embedded != app.source {
            PillButton(title: T("Mon compte", "My account"), systemImage: "person.fill") { error = nil; run(embedded) }
                .disabled(busy)
        }
        PillButton(title: busy ? T("Connexion…", "Connecting…") : T("Se connecter", "Sign in"), systemImage: busy ? nil : "arrow.right") { connect() }
            .disabled(busy)
        if app.source != .demo {
            PillButton(title: T("Essayer la démo", "Try the demo"), systemImage: "sparkles", primary: false) { tryDemo() }
                .disabled(busy)
        }
        if busy { ProgressView().tint(Theme.accentBright) }
    }

    private var xtreamFields: some View {
        VStack(alignment: .leading, spacing: Theme.s(14)) {
            #if os(iOS)
            FluxField(label: T("Serveur", "Server"), text: $server, placeholder: T("http://mon-serveur.com:8080", "http://my-server.com:8080"), keyboard: .URL)
            #else
            FluxField(label: T("Serveur", "Server"), text: $server, placeholder: T("http://mon-serveur.com:8080", "http://my-server.com:8080"))
            #endif
            FluxField(label: T("Nom d’utilisateur", "Username"), text: $username, placeholder: T("Nom d’utilisateur", "Username"))
            FluxField(label: T("Mot de passe", "Password"), text: $password, placeholder: T("Mot de passe", "Password"), secure: true)
        }
    }

    private var playlistFields: some View {
        VStack(alignment: .leading, spacing: Theme.s(14)) {
            #if os(iOS)
            FluxField(label: T("Adresse de la playlist", "Playlist URL"), text: $playlistURL, placeholder: "http://…/playlist.m3u", keyboard: .URL)
            FluxField(label: T("Guide TV (facultatif)", "TV guide (optional)"), text: $epgURL, placeholder: "http://…/guide.xml", keyboard: .URL)
            #else
            FluxField(label: T("Adresse de la playlist", "Playlist URL"), text: $playlistURL, placeholder: "http://…/playlist.m3u")
            FluxField(label: T("Guide TV (facultatif)", "TV guide (optional)"), text: $epgURL, placeholder: "http://…/guide.xml")
            #endif
            Text(T("Un lien «\u{A0}get.php?username=…&password=…\u{A0}» est reconnu automatiquement comme un compte Xtream (affiches, résumés et guide TV en plus).",
                   "A “get.php?username=…&password=…” link is recognized automatically as an Xtream account (with posters, summaries and TV guide)."))
                .font(Theme.bodyRegular(12)).foregroundStyle(Theme.textFaint)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    /// Même abonnement avec un autre mot de passe ou une autre adresse : le reste n'est pas à retaper.
    private func fill() {
        guard isChange, server.isEmpty, playlistURL.isEmpty else { return }
        switch app.source {
        case .xtream(let a)?:
            server = a.server
            username = a.username
        case .playlist?:
            mode = .playlist
        case .demo?, nil:
            break
        }
    }

    private func connect() {
        error = nil
        if let source = mode == .xtream ? Source.typed(server: server, username: username, password: password) : Source.typed(playlist: playlistURL, epg: epgURL) {
            run(source)
        } else {
            error = mode == .xtream ? T("Remplis le serveur, le nom d’utilisateur et le mot de passe.", "Fill in the server, username and password.")
                : T("Indique l’adresse de la playlist.", "Enter the playlist URL.")
        }
    }

    private func tryDemo() {
        error = nil
        run(.demo)
    }

    private func run(_ source: Source) {
        guard !busy else { return }
        connection = Task {
            do {
                try await app.connect(source)
            } catch {
                if !Task.isCancelled { self.error = FluxError.message(error) }
            }
            connection = nil
        }
    }
}

extension View {
    /// iPhone : le clavier se ferme quand on fait défiler.
    @ViewBuilder func scrollDismissesKeyboardIfAvailable() -> some View {
        #if os(iOS)
        self.scrollDismissesKeyboard(.interactively)
        #else
        self
        #endif
    }
}
