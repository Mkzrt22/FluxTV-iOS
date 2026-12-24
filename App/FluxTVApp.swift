import StoreKit
import SwiftUI
import UIKit

@main
struct FluxTVApp: App {
    @StateObject private var app = AppModel()
    @Environment(\.scenePhase) private var scenePhase

    init() {
        // Langue choisie au premier lancement (ou celle de l'appareil) : textes et dates
        Lang.apply()
        #if os(iOS)
        // Barres de navigation et d'onglets sombres, aux couleurs de l'app
        let tab = UITabBarAppearance()
        tab.configureWithOpaqueBackground()
        tab.backgroundColor = UIColor(red: 0.016, green: 0.016, blue: 0.05, alpha: 0.96)
        tab.shadowColor = UIColor.white.withAlphaComponent(0.08)
        UITabBar.appearance().standardAppearance = tab
        UITabBar.appearance().scrollEdgeAppearance = tab
        UITabBar.appearance().tintColor = UIColor(red: 0.557, green: 0.592, blue: 1, alpha: 1)

        let nav = UINavigationBarAppearance()
        nav.configureWithTransparentBackground()
        nav.titleTextAttributes = [.foregroundColor: UIColor.white, .font: UIFont(name: "Sora-SemiBold", size: 17) ?? .systemFont(ofSize: 17, weight: .semibold)]
        nav.largeTitleTextAttributes = [.foregroundColor: UIColor.white, .font: UIFont(name: "Sora-Bold", size: 32) ?? .systemFont(ofSize: 32, weight: .bold)]
        UINavigationBar.appearance().standardAppearance = nav
        UINavigationBar.appearance().scrollEdgeAppearance = nav
        UINavigationBar.appearance().compactAppearance = nav
        UINavigationBar.appearance().tintColor = UIColor(red: 0.557, green: 0.592, blue: 1, alpha: 1)
        #endif
    }

    var body: some Scene {
        WindowGroup {
            RootView()
                .environmentObject(app)
                .environmentObject(app.guide)
                .preferredColorScheme(.dark)
                .tint(Theme.accentBright)
        }
        .onChange(of: scenePhase) { _, phase in
            if phase == .active { app.becameActive() } else { app.library.flush() }
        }
    }
}

/// Aiguillage : choix de la langue (premier lancement), configuration ou app.
struct RootView: View {
    @EnvironmentObject private var app: AppModel
    @State private var askLanguage = Lang.chosen == nil
    /// Animation d'ouverture, au démarrage à froid seulement.
    @State private var intro = Lang.chosen != nil && !UIAccessibility.isReduceMotionEnabled
    #if os(iOS)
    @Environment(\.requestReview) private var requestReview
    #endif

    var body: some View {
        ZStack {
            AppBackground()
            if askLanguage {
                LanguageView { language in
                    askLanguage = false
                    app.chooseLanguage(language)
                }
                .transition(.opacity)
            } else {
                switch app.phase {
                case .launching:
                    BrandLogo(size: 64)
                case .needsSetup:
                    SetupView()
                        .transition(.opacity)
                case .ready:
                    // Langue changée dans les réglages : toute l'interface est refaite
                    MainTabs()
                        .id(app.language)
                        .transition(.opacity)
                }
            }
        }
        .onAppear {
            if !askLanguage { app.start() }
            #if DEBUG && os(iOS)
            // Captures pour l'App Store : « -FluxTVOrientation landscape » tourne l'écran à l'horizontale
            if UserDefaults.standard.string(forKey: "FluxTVOrientation") == "landscape",
               let scene = UIApplication.shared.connectedScenes.compactMap({ $0 as? UIWindowScene }).first {
                scene.requestGeometryUpdate(.iOS(interfaceOrientations: .landscapeRight)) { error in
                    print("Orientation refusée : \(error)")
                }
            }
            #endif
        }
        .animation(.easeInOut(duration: 0.35), value: askLanguage)
        .animation(.easeInOut(duration: 0.35), value: app.phase)
        .disabled(intro)
        .overlay { if intro { IntroView { intro = false } } }
        #if os(tvOS)
        .onChange(of: intro) { _, on in if !on { Self.placeRemote() } }
        // En bas : en haut, les messages couvriraient les onglets
        .messages(at: .bottom)
        // Rappel d'un programme : ⏯ l'ouvre, où que soit la télécommande
        .onPlayPauseCommand { app.watchReminder() }
        #else
        .messages()
        #endif
        #if os(tvOS)
        .fullScreenCover(item: $app.codeRequest, onDismiss: app.codeClosed) { PinPad(request: $0).environmentObject(app) }
        #else
        .sheet(item: $app.codeRequest, onDismiss: app.codeClosed) { PinPad(request: $0).environmentObject(app).preferredColorScheme(.dark) }
        // La demande de note du système, une fois le lecteur refermé
        .onChange(of: app.asksRating) { _, asks in
            guard asks else { return }
            app.asksRating = false
            Task {
                try? await Task.sleep(nanoseconds: 1_500_000_000)
                requestReview()
            }
        }
        #endif
        .fullScreenCover(item: $app.player) { request in
            PlayerView(request: request, app: app)
                .environmentObject(app)
                .environmentObject(app.guide)
        }
        .onReceive(NotificationCenter.default.publisher(for: UIApplication.didReceiveMemoryWarningNotification)) { _ in
            app.releaseMemory()
        }
    }

    #if os(tvOS)
    /// Rien ne peut être choisi pendant l'animation d'ouverture. Ensuite, la télécommande se place sans attendre un premier appui.
    private static func placeRemote() {
        Task { @MainActor in
            try? await Task.sleep(nanoseconds: 100_000_000)
            guard let window = UIApplication.shared.connectedScenes.compactMap({ ($0 as? UIWindowScene)?.keyWindow }).first,
                  let remote = UIFocusSystem.focusSystem(for: window), remote.focusedItem == nil else { return }
            remote.requestFocusUpdate(to: window)
            remote.updateFocusIfNeeded()
        }
    }
    #endif
}

/// Écrans ouverts depuis l'accueil (en plus des fiches).
enum AppRoute: Hashable { case settings }

/// Onglets de l'app.
struct MainTabs: View {
    @EnvironmentObject private var app: AppModel
    @State private var tab = "home"
    @State private var homePath = NavigationPath()

    /// Sur Apple TV, le symbole « tv » reste blanc même sur la pastille blanche de l'onglet choisi. D'une seule couleur, il
    /// suit celle du texte, comme les autres icônes.
    private static let tvIcon: Image = {
        #if os(tvOS)
        // Taille à donner : sans elle, l'icône est dessinée en 17 points, comme sur un téléphone
        let look = UIImage.SymbolConfiguration(textStyle: .body).applying(UIImage.SymbolConfiguration.preferringMonochrome())
        if let icon = UIImage(systemName: "tv.fill", withConfiguration: look) {
            return Image(uiImage: icon.withRenderingMode(.alwaysTemplate))
        }
        #endif
        return Image(systemName: "tv")
    }()

    var body: some View {
        TabView(selection: $tab) {
            NavigationStack(path: $homePath) { HomeView() }
                .tabItem { Label(T("Accueil", "Home"), systemImage: "house.fill") }
                .tag("home")
            NavigationStack { LiveView() }
                .tabItem { Label { Text(T("TV", "Live TV")) } icon: { Self.tvIcon } }
                .tag("live")
            NavigationStack { MoviesView() }
                .tabItem { Label(T("Films", "Movies"), systemImage: "film") }
                .tag("movies")
            NavigationStack { SeriesListView() }
                .tabItem { Label(T("Séries", "Series"), systemImage: "rectangle.stack.fill") }
                .tag("series")
            SearchView()
                .tabItem { Label(T("Recherche", "Search"), systemImage: "magnifyingglass") }
                .tag("search")
            #if os(tvOS)
            NavigationStack { SettingsView() }
                .tabItem { Label(T("Réglages", "Settings"), systemImage: "gearshape.fill") }
                .tag("settings")
            #endif
        }
        .onAppear {
            tab = app.settings.lastTab
            // Langue changée dans les réglages : on y revient (Apple TV : c'est déjà l'onglet en cours)
            if app.takeReopenSettings() {
                #if os(iOS)
                tab = "home"
                homePath.append(AppRoute.settings)
                #endif
            }
            #if DEBUG && os(iOS)
            // Essais sur simulateur : « -FluxTVSettings YES » ouvre les réglages
            if UserDefaults.standard.bool(forKey: "FluxTVSettings") {
                tab = "home"
                homePath.append(AppRoute.settings)
            }
            #endif
        }
        .onChange(of: tab) { _, t in app.settings.lastTab = t }
        // Changer de source : celle en place reste jusqu'à ce que la nouvelle fonctionne
        #if os(tvOS)
        .fullScreenCover(isPresented: $app.changingSource) { changeSource }
        #else
        .sheet(isPresented: $app.changingSource) { changeSource }
        #endif
    }

    private var changeSource: some View {
        ZStack {
            AppBackground()
            SetupView(isChange: true)
        }
        .environmentObject(app)
        .preferredColorScheme(.dark)
        .tint(Theme.accentBright)
    }
}

/// Destinations communes à tous les onglets (fiches film et série).
struct DetailDestinations: ViewModifier {
    func body(content: Content) -> some View {
        content
            .navigationDestination(for: Movie.self) { MovieDetailView(movie: $0) }
            .navigationDestination(for: Series.self) { SeriesDetailView(series: $0) }
    }
}

extension View {
    func detailDestinations() -> some View { modifier(DetailDestinations()) }

    /// Fond de l'app derrière un écran d'onglet. La barre de navigation reste transparente tant que rien ne passe dessous.
    func fluxScreen() -> some View {
        self
            .background(AppBackground())
            #if os(iOS)
            .toolbarColorScheme(.dark, for: .navigationBar)
            #endif
    }
}
