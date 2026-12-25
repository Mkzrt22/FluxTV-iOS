import StoreKit
import SwiftUI

/// Réglages : source, langue, lecture, son et sous-titres, contenus, données, Pack Soutien, à propos.
struct SettingsView: View {
    @EnvironmentObject private var app: AppModel
    @State private var confirmRemoval = false
    @State private var confirmClear = false
    @State private var refreshing = false
    @State private var showsParental = false
    @State private var showsBackup = false
    /// Réglage du thème Or à l'écran.
    @State private var showsGold = false
    /// Fenêtre de paiement d'Apple.
    @Environment(\.purchase) private var purchase

    // Réglages : liaisons explicites (l'objet des réglages est partagé par toute l'app)
    private var autoplay: Binding<Bool> { Binding(get: { app.settings.autoplayNext }, set: { app.settings.autoplayNext = $0 }) }
    private var liveFormat: Binding<String> { Binding(get: { app.settings.liveFormat }, set: { app.settings.liveFormat = $0 }) }
    private var caching: Binding<Int> { Binding(get: { app.settings.networkCaching }, set: { app.settings.networkCaching = $0 }) }
    private var goldTheme: Binding<Bool> { Binding(get: { app.support.goldTheme }, set: { app.support.setGoldTheme($0) }) }
    private var language: Binding<Tr.Language> { Binding(get: { app.language }, set: { app.changeLanguage($0) }) }
    /// Langues retenues par le lecteur ; vide : il choisit.
    private var audio: Binding<String> { Binding(get: { app.settings.audioLanguage ?? "" }, set: { app.settings.audioLanguage = $0.isEmpty ? nil : $0 }) }
    private var subtitles: Binding<String> { Binding(get: { app.settings.subtitleLanguage ?? "" }, set: { app.settings.subtitleLanguage = $0.isEmpty ? nil : $0 }) }
    private var subtitleSize: Binding<SubtitleSize> { Binding(get: { app.settings.subtitleStyle.size }, set: { app.settings.subtitleStyle.size = $0 }) }
    private var subtitleBackground: Binding<Bool> { Binding(get: { app.settings.subtitleStyle.background }, set: { app.settings.subtitleStyle.background = $0 }) }

    var body: some View {
        ScrollViewReader { page in
            list.task {
                guard app.reopenAtSupport else { return }
                // Page refaite après un changement de couleurs : elle redescend au Pack Soutien, dès que la liste est en place
                for _ in 0..<20 where !showsGold {
                    page.scrollTo(Self.goldRow, anchor: .center)
                    try? await Task.sleep(nanoseconds: 100_000_000)
                }
                if !Task.isCancelled { app.reopenAtSupport = false }
            }
        }
        .task { await app.support.load() }
    }

    private var list: some View {
        List {
            Section {
                sourceRow
                if let problem = app.accountProblem {
                    Label { Text(problem).fixedSize(horizontal: false, vertical: true) } icon: {
                        Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(Theme.gold)
                    }
                    .foregroundStyle(Theme.text)
                }
                if let info = app.account {
                    if let exp = info.expiry {
                        row(T("Fin de l’abonnement", "Subscription ends"), Tr.date(exp))
                    } else {
                        row(T("Fin de l’abonnement", "Subscription ends"), T("Illimité", "Never"))
                    }
                    if let max = info.maxConnections {
                        row(T("Connexions simultanées", "Simultaneous connections"), "\(info.activeConnections ?? 0) / \(max)")
                    }
                }
                Button {
                    refreshing = true
                    Task {
                        await app.refreshAll()
                        await app.refreshAccount()
                        refreshing = false
                    }
                } label: {
                    HStack {
                        Label(T("Actualiser les listes", "Refresh lists"), systemImage: "arrow.clockwise")
                        Spacer()
                        if refreshing { ProgressView() }
                    }
                }
                .disabled(refreshing)
                Button { app.changeSource() } label: {
                    Label(T("Changer de source", "Change source"), systemImage: "arrow.left.arrow.right")
                }
                Button(role: .destructive) { app.withCode(T("Pour retirer la source.", "To remove the source.")) { confirmRemoval = true } } label: {
                    Label(T("Retirer cette source", "Remove this source"), systemImage: "rectangle.portrait.and.arrow.right")
                }
            } header: { ListHeader(T("Source", "Source")) }

            // Titre dans les trois langues, pour s'y retrouver même dans une autre
            Section {
                Picker(selection: language) {
                    ForEach(Tr.Language.allCases, id: \.self) { Text(verbatim: Lang.name($0)).tag($0) }
                } label: { Label(T("Langue de l’app", "App language"), systemImage: "globe") }
                .tvPickerStyle()
            } header: { ListHeader("Langue · Language · Idioma") }

            Section {
                Toggle(isOn: autoplay) { Label(T("Enchaîner les épisodes", "Autoplay next episode"), systemImage: "forward.end") }
                Picker(selection: liveFormat) {
                    Text(T("Automatique", "Automatic")).tag("auto")
                    Text(T("MPEG-TS (le plus compatible)", "MPEG-TS (most compatible)")).tag("ts")
                    Text(verbatim: "HLS").tag("m3u8")
                } label: { Label(T("Format du direct", "Live format"), systemImage: "antenna.radiowaves.left.and.right") }
                .tvPickerStyle()
                Picker(selection: caching) {
                    Text(T("Courte (1 s)", "Short (1 s)")).tag(1000)
                    Text(T("Normale (1,5 s)", "Normal (1.5 s)")).tag(1500)
                    Text(T("Longue (3 s)", "Long (3 s)")).tag(3000)
                    Text(T("Très longue (6 s)", "Very long (6 s)")).tag(6000)
                } label: { Label(T("Mémoire tampon", "Buffer"), systemImage: "timer") }
                .tvPickerStyle()
            } header: { ListHeader(T("Lecture", "Playback")) } footer: {
                ListFooter(T("Si le direct coupe souvent, choisis une mémoire tampon plus longue.", "If live TV often cuts out, choose a longer buffer."))
            }

            Section {
                Picker(selection: audio) {
                    Text(T("Automatique", "Automatic")).tag("")
                    languages(app.settings.audioLanguage)
                } label: { Label(T("Langue du son", "Audio language"), systemImage: "waveform") }
                .tvPickerStyle()
                Picker(selection: subtitles) {
                    Text(T("Automatique", "Automatic")).tag("")
                    Text(T("Aucun", "None")).tag(TrackMemory.off)
                    languages(app.settings.subtitleLanguage)
                } label: { Label(T("Sous-titres", "Subtitles"), systemImage: "captions.bubble") }
                .tvPickerStyle()
                Picker(selection: subtitleSize) {
                    ForEach(SubtitleSize.allCases, id: \.self) { Text($0.label).tag($0) }
                } label: { Label(T("Taille des sous-titres", "Subtitle size"), systemImage: "textformat.size") }
                .tvPickerStyle()
                Toggle(isOn: subtitleBackground) { Label(T("Fond sombre derrière les sous-titres", "Dark background behind subtitles"), systemImage: "rectangle.fill") }
            } header: { ListHeader(T("Son et sous-titres", "Audio and subtitles")) } footer: {
                ListFooter(T("La langue choisie dans le lecteur est retenue ici.", "The language you choose in the player is remembered here."))
            }

            Section {
                NavigationLink {
                    ChoicesView()
                } label: {
                    LabeledContent { Text(ChoicesView.summary(app.library.data.choices.countries)) } label: {
                        Label(T("Mes pays et catégories", "My countries and categories"), systemImage: "globe.europe.africa")
                    }
                }
                Button { app.withCode { showsParental = true } } label: {
                    HStack {
                        Label(T("Contrôle parental", "Parental controls"), systemImage: "lock")
                        Spacer(minLength: 0)
                        Text(app.settings.parentalCode == nil ? T("Sans code", "No PIN") : T("Code en place", "PIN set")).foregroundStyle(.secondary)
                    }
                }
            } header: { ListHeader(T("Contenus", "Content")) } footer: {
                ListFooter(T("Contenus pour adultes et catégories masquées\u{A0}: dans Contrôle parental.", "Adult content and hidden categories: under Parental controls."))
            }

            Section {
                Button { app.withCode { showsBackup = true } } label: {
                    Label(T("Sauvegarde et restauration", "Backup and restore"), systemImage: "externaldrive")
                }
                Button(role: .destructive) { confirmClear = true } label: {
                    Label(T("Effacer l’historique, les reprises et les favoris", "Clear history, resume points and favorites"), systemImage: "trash")
                }
            } header: { ListHeader(T("Mes données", "My data")) } footer: {
                ListFooter(T("Favoris, reprises et historique restent uniquement sur cet appareil.", "Favorites, resume points and history stay on this device only."))
            }

            if app.support.isShown { supportSection }

            Section {
                row(T("Version", "Version"), AssistanceView.version)
                NavigationLink {
                    AssistanceView()
                } label: { Label(T("Assistance", "Support"), systemImage: "questionmark.circle") }
                NavigationLink {
                    LegalView()
                } label: { Label(T("Licences et confidentialité", "Licenses and privacy"), systemImage: "doc.text") }
                NavigationLink {
                    LicenseNoticesView()
                } label: { Label(T("Textes des licences", "License texts"), systemImage: "doc.plaintext") }
                #if os(iOS)
                Link(destination: URL(string: T("https://getfluxtv.com/confidentialite/", "https://getfluxtv.com/en/privacy/", "https://getfluxtv.com/en/privacy/"))!) {
                    Label(T("Politique de confidentialité", "Privacy policy"), systemImage: "hand.raised")
                }
                #endif
            } header: { ListHeader(T("À propos", "About")) } footer: {
                ListFooter(T("FluxTV est un lecteur\u{A0}: il ne fournit aucune chaîne ni aucun contenu. Utilise uniquement les contenus auxquels tu as légalement accès.",
                       "FluxTV is a player: it provides no channels or content. Only use content you have legal access to."))
            }
        }
        .fluxList()
        .screenTitle(T("Réglages", "Settings"))
        .navigationDestination(isPresented: $showsParental) { ParentalView() }
        #if os(tvOS)
        .fullScreenCover(isPresented: $showsBackup) { PhonePage(.backup).environmentObject(app) }
        #else
        .navigationDestination(isPresented: $showsBackup) { BackupView() }
        #endif
        .confirmationDialog(T("Retirer cette source\u{A0}?", "Remove this source?"), isPresented: $confirmRemoval, titleVisibility: .visible) {
            Button(T("Retirer", "Remove"), role: .destructive) { app.removeSource() }
            Button(T("Annuler", "Cancel"), role: .cancel) {}
        } message: {
            Text(T("La source et ses listes seront effacées de cet appareil, et tu reviendras à l’écran de bienvenue. Tes favoris et tes reprises sont gardés pour son retour.",
                   "The source and its lists will be erased from this device, and you’ll go back to the welcome screen. Your favorites and progress are kept for its return."))
        }
        .confirmationDialog(T("Tout effacer\u{A0}?", "Clear everything?"), isPresented: $confirmClear, titleVisibility: .visible) {
            Button(T("Effacer", "Clear"), role: .destructive) {
                app.library.clearAll()
                app.settings.forgetSearches()
            }
            Button(T("Annuler", "Cancel"), role: .cancel) {}
        } message: {
            Text(T("Favoris, reprises, historique et dernières recherches de cette source.", "This source’s favorites, resume points and history, and recent searches."))
        }
    }

    // ───────────────────────────── Pack Soutien ─────────────────────────────

    private static let goldRow = "or"

    private var supportSection: some View {
        Section {
            if app.support.owned {
                Toggle(isOn: goldTheme) { Label(T("Thème Or", "Gold theme"), systemImage: "heart.fill") }
                    .takesFocus(app.reopenAtSupport)
                    .onAppear { showsGold = true }
                    .id(Self.goldRow)
            } else {
                Button {
                    Task { answer(await app.support.buy { try await purchase($0, options: []) }) }
                } label: {
                    HStack {
                        Label(T("Pack Soutien", "Supporter Pack"), systemImage: "heart.fill")
                        Spacer(minLength: Theme.s(12))
                        if app.support.busy { ProgressView() } else { Text(app.support.price ?? "").foregroundStyle(.secondary) }
                    }
                }
                Button {
                    Task { answer(await app.support.restore()) }
                } label: { Label(T("Restaurer mon achat", "Restore my purchase"), systemImage: "arrow.counterclockwise") }
            }
        } header: { ListHeader(T("Soutenir FluxTV", "Support FluxTV")) } footer: {
            ListFooter(app.support.owned
                 ? T("Merci pour ton soutien\u{A0}! Le thème Or et le badge Soutien sont à toi, pour toujours, sur ton iPhone, ton iPad et ton Apple TV.",
                     "Thank you for your support! The Gold theme and the Supporter badge are yours, forever, on your iPhone, iPad and Apple TV.")
                 : T("FluxTV est gratuit et le restera. Si l’app te plaît, le Pack Soutien aide à la faire vivre. En remerciement, il débloque le thème Or et le badge Soutien. Achat unique, sans abonnement.",
                     "FluxTV is free and will stay free. If you enjoy the app, the Supporter Pack helps keep it going. As a thank-you, it unlocks the Gold theme and the Supporter badge. One-time purchase, no subscription."))
        }
    }

    private func answer(_ outcome: SupportStore.Outcome) {
        switch outcome {
        case .done: app.showToast(T("Merci\u{A0}! Le Pack Soutien est à toi.", "Thank you! The Supporter Pack is yours."))
        case .pending: app.showToast(T("Demande envoyée\u{A0}: le Pack Soutien arrivera dès qu’elle sera acceptée.", "Request sent: the Supporter Pack will arrive once it’s approved."))
        case .nothing: app.showToast(T("Aucun Pack Soutien sur ce compte Apple", "No Supporter Pack on this Apple Account"), isError: true)
        case .network: app.showToast(T("Pas de connexion à l’App Store. Réessaie dans un instant.", "Can’t reach the App Store. Try again in a moment."), isError: true)
        case .failed: app.showToast(T("L’achat n’a pas abouti. Réessaie plus tard.", "The purchase didn’t go through. Try again later."), isError: true)
        case .cancelled: break
        }
    }

    @ViewBuilder private var sourceRow: some View {
        switch app.source {
        case .xtream(let a)?:
            row(T("Compte Xtream", "Xtream account"), a.username)
            row(T("Serveur", "Server"), URLComponents(string: a.server)?.host ?? a.server)
        case .playlist(let url, _)?:
            row("Playlist", URLComponents(string: url)?.host ?? url)
        case .demo?:
            row(T("Source", "Source"), T("Démo hors ligne", "Offline demo"))
        case nil:
            row(T("Source", "Source"), T("Aucune", "None"))
        }
    }

    /// Langues les plus courantes, et celle qui est retenue si elle n'en est pas.
    private func languages(_ current: String?) -> some View {
        var all = ["fr", "en", "pt", "es", "de", "it", "ar", "tr", "nl", "pl", "ru", "ja", "ko", "hi", "zh"]
        if let current, current != TrackMemory.off, !all.contains(current) { all.append(current) }
        return ForEach(all, id: \.self) { Text(Languages.name($0) ?? $0).tag($0) }
    }

    private func row(_ title: String, _ value: String) -> some View {
        HStack {
            Text(title).foregroundStyle(Theme.text)
            Spacer()
            Text(value).foregroundStyle(Theme.textDim).multilineTextAlignment(.trailing)
        }
    }
}

private struct LicenseNoticesView: View {
    private static let paragraphs: [String] = {
        guard let file = Bundle.main.url(forResource: "Licences", withExtension: "txt"),
              let text = try? String(contentsOf: file, encoding: .utf8) else { return [] }
        return text.components(separatedBy: "\n\n").filter { !$0.isEmpty }
    }()

    var body: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: Theme.s(14)) {
                ForEach(Self.paragraphs.indices, id: \.self) { i in
                    Text(verbatim: Self.paragraphs[i])
                        .fixedSize(horizontal: false, vertical: true)
                        .tvReadable()
                }
            }
            .font(Theme.bodyRegular(14))
            .foregroundStyle(Theme.text)
            .padding(Theme.readableMargin)
            .frame(maxWidth: Theme.s(820), alignment: .leading)
        }
        .fluxScreen()
        .screenTitle(T("Textes des licences", "License texts"))
    }
}

/// Licences des composants et politique de confidentialité.
struct LegalView: View {
    @EnvironmentObject private var app: AppModel

    /// Achat intégré : une phrase de plus, seulement quand l'app en parle.
    private var supportNote: String {
        guard app.support.isShown else { return "" }
        return "\n" + T("Le Pack Soutien, facultatif, est vendu par Apple\u{A0}: FluxTV ne voit ni ton nom, ni ton moyen de paiement.",
                        "The Supporter Pack is optional and sold by Apple: FluxTV never sees your name or payment method.")
    }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Theme.s(18)) {
                block(T("Confidentialité", "Privacy"), T("""
                FluxTV ne collecte aucune donnée. Pas de compte FluxTV, pas de publicité, pas de mesure d’audience.
                Ton abonnement (adresse du serveur, identifiants) est enregistré uniquement sur cet appareil, chiffré (trousseau sécurisé d’Apple ou, à défaut, fichier chiffré par le système), et n’est envoyé qu’au serveur de ton fournisseur.
                Favoris, reprises et historique restent sur cet appareil. Pour les effacer\u{A0}: Réglages › Mes données. «\u{A0}Retirer cette source\u{A0}» efface ton compte et ses listes de l’appareil.
                Politique de confidentialité complète\u{A0}: getfluxtv.com/confidentialite
                """, """
                FluxTV collects no data. No FluxTV account, no ads, no analytics.
                Your subscription (server address, login details) is stored only on this device, encrypted (Apple’s secure keychain or, failing that, a file encrypted by the system), and is only sent to your provider’s server.
                Favorites, resume points and history stay on this device. To erase them: Settings › My data. “Remove this source” erases your account and its lists from the device.
                Full privacy policy: getfluxtv.com/en/privacy
                """, """
                O FluxTV não coleta nenhum dado. Sem conta FluxTV, sem anúncios, sem medição de audiência.
                Sua assinatura (endereço do servidor, dados de acesso) fica salva somente neste dispositivo, criptografada (nas Chaves da Apple ou, se não for possível, em um arquivo criptografado pelo sistema), e só é enviada ao servidor do seu provedor.
                Favoritos, progresso e histórico ficam neste dispositivo. Para apagá-los: Configurações › Meus dados. “Remover esta fonte” apaga sua conta e as listas dela do dispositivo.
                Política de privacidade completa (em inglês): getfluxtv.com/en/privacy
                """) + supportNote)
                block(T("Contenus", "Content"), T("""
                En dehors de la démo, FluxTV lit les sources que tu ajoutes. Utilise uniquement les contenus auxquels tu as légalement accès.
                La démo fonctionne hors ligne. Une mire créée pour FluxTV et deux films intégrés à l’app simulent trois chaînes en direct. Tu retrouves ces mêmes films dans Films et Séries.
                """, """
                Outside the demo, FluxTV plays the sources you add. Only use content you have legal access to.
                The demo works offline. A test pattern created for FluxTV and two films included in the app simulate three live channels. You can also play both films in Movies and Series.
                """, """
                Fora da demonstração, o FluxTV reproduz as fontes que você adiciona. Use somente conteúdo ao qual você tem acesso legal.
                A demonstração funciona offline. Uma tela de teste criada para o FluxTV e dois filmes incluídos no app simulam três canais ao vivo. Você também encontra esses filmes em Filmes e Séries.
                """))
                block(T("Films de la démo", "Demo films"), T("""
                Big Buck Bunny, réalisé par Sacha Goedegebure
                © 2008 Blender Foundation / www.bigbuckbunny.org

                Tears of Steel, réalisé par Ian Hubert
                © 2012 Blender Foundation / https://mango.blender.org/

                Les deux films ont été réencodés pour la lecture hors ligne, avec leurs génériques.
                Licence Creative Commons Attribution 3.0
                https://creativecommons.org/licenses/by/3.0/
                """, """
                Big Buck Bunny, directed by Sacha Goedegebure
                © 2008 Blender Foundation / www.bigbuckbunny.org

                Tears of Steel, directed by Ian Hubert
                © 2012 Blender Foundation / https://mango.blender.org/

                Both films were re-encoded for offline playback with their credits.
                Creative Commons Attribution 3.0 license
                https://creativecommons.org/licenses/by/3.0/
                """, """
                Big Buck Bunny, dirigido por Sacha Goedegebure
                © 2008 Blender Foundation / www.bigbuckbunny.org

                Tears of Steel, dirigido por Ian Hubert
                © 2012 Blender Foundation / https://mango.blender.org/

                Os dois filmes foram recodificados para a reprodução offline, com seus créditos.
                Licença Creative Commons Atribuição 3.0
                https://creativecommons.org/licenses/by/3.0/
                """))
                block(T("Lecture vidéo\u{A0}: VLCKit", "Video playback: VLCKit"), T("""
                Lecture assurée par VLCKit (MobileVLCKit / TVVLCKit), © VideoLAN et les auteurs de VLC, distribué sous licence GNU LGPL 2.1. Code source\u{A0}: https://code.videolan.org/videolan/VLCKit
                """, """
                Playback by VLCKit (MobileVLCKit / TVVLCKit), © VideoLAN and the VLC authors, distributed under the GNU LGPL 2.1 license. Source code: https://code.videolan.org/videolan/VLCKit
                """, """
                Reprodução feita pelo VLCKit (MobileVLCKit / TVVLCKit), © VideoLAN e os autores do VLC, distribuído sob a licença GNU LGPL 2.1. Código-fonte: https://code.videolan.org/videolan/VLCKit
                """))
                block(T("Polices Sora et Manrope", "Sora and Manrope fonts"), T("""
                Sora © The Sora Project Authors, Manrope © The Manrope Project Authors. Licence SIL Open Font License 1.1.
                """, """
                Sora © The Sora Project Authors, Manrope © The Manrope Project Authors. SIL Open Font License 1.1.
                """, """
                Sora © The Sora Project Authors, Manrope © The Manrope Project Authors. Licença SIL Open Font License 1.1.
                """))
            }
            .padding(Theme.readableMargin)
            .frame(maxWidth: Theme.s(820), alignment: .leading)
        }
        .fluxScreen()
        .screenTitle(T("Licences et confidentialité", "Licenses and privacy"))
    }

    private func block(_ title: String, _ text: String) -> some View {
        VStack(alignment: .leading, spacing: Theme.s(6)) {
            Text(title).font(Theme.title(17)).foregroundStyle(Theme.text)
            Text(text).font(Theme.bodyRegular(14)).foregroundStyle(Theme.textDim).fixedSize(horizontal: false, vertical: true)
        }
        .tvReadable()
    }
}

extension View {
    /// Apple TV : un choix s'ouvre dans sa propre liste (sinon ses options s'affichent sans titre).
    @ViewBuilder func tvPickerStyle() -> some View {
        #if os(tvOS)
        self.pickerStyle(.navigationLink)
        #else
        self
        #endif
    }
}
