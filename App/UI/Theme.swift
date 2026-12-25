import SwiftUI

/// Charte FluxTV : nuit profonde, indigo et violet (ou or, avec le Pack Soutien), typographies Sora (titres) et Manrope.
enum Theme {
    // ───────────────────────────── Couleurs ─────────────────────────────
    /// Thème Or, aux mêmes couleurs que sur Xbox. Posé par `setGolden` ; l'interface est alors refaite (voir `RootView`).
    private(set) static var golden = false
    static let abyss = Color(hex: 0x04040D)
    static let bg = Color(hex: 0x080818)
    static let surface = Color(hex: 0x10102A)
    static let surface2 = Color(hex: 0x181838)
    static let surface3 = Color(hex: 0x23235A)
    static var accent: Color { Color(hex: golden ? 0xE0A126 : 0x5B5CF0) }
    static var accentBright: Color { Color(hex: golden ? 0xFCD34D : 0x8E97FF) }
    /// Accent uni sous un texte blanc, ou posé sur du blanc.
    static var accentFill: Color { Color(hex: golden ? 0xA16007 : 0x5B5CF0) }
    static var violet: Color { Color(hex: golden ? 0xF59E0B : 0x9B4DEB) }
    static let onAir = Color(hex: 0xF43F5E)
    static let ok = Color(hex: 0x34D399)
    static let gold = Color(hex: 0xFBBF24)
    static let text = Color(hex: 0xF1F2FF)
    static let textDim = Color(hex: 0xA6ABD2)
    static let textFaint = Color(hex: 0x7D83B3)
    static let glass = Color.white.opacity(0.07)
    static let glassStrong = Color.white.opacity(0.14)
    static let stroke = Color.white.opacity(0.10)
    static let error = Color(hex: 0xFB7185)

    static var accentGradient: LinearGradient {
        LinearGradient(colors: [accentFill, Color(hex: golden ? 0x864A06 : 0x9B4DEB)], startPoint: .leading, endPoint: .trailing)
    }

    /// Change les couleurs de l'app, barres du système comprises (onglets, retour).
    @MainActor static func setGolden(_ on: Bool) {
        golden = on
        #if os(iOS)
        UITabBar.appearance().tintColor = UIColor(accentBright)
        UINavigationBar.appearance().tintColor = UIColor(accentBright)
        #endif
    }

    // ───────────────────────────── Échelle ─────────────────────────────
    /// L'Apple TV se regarde à 3 mètres : tout est deux fois plus grand. Sa marge, elle, est déjà donnée par le système.
    #if os(tvOS)
    static let scale: CGFloat = 2
    static let pagePadding: CGFloat = 0
    /// Marge et bords des écrans dont l'image va jusqu'au bout de la télé (fiches).
    static let bleedPadding: CGFloat = 80
    static let bleedEdges: Edge.Set = .all
    /// Marge des pages de texte : le fond du texte choisi (`tvReadable`) y tient.
    static let readableMargin: CGFloat = 20
    /// Plus petit texte lisible à cette distance ; en capitales, un peu moins suffit.
    private static let smallest: CGFloat = 26, smallestCaps: CGFloat = 23
    #else
    static let scale: CGFloat = 1
    static let pagePadding: CGFloat = 20
    static let bleedPadding: CGFloat = 20
    static let bleedEdges: Edge.Set = .top
    static let readableMargin: CGFloat = pagePadding
    private static let smallest: CGFloat = 11, smallestCaps: CGFloat = 10
    #endif

    static func s(_ v: CGFloat) -> CGFloat { v * scale }
    private static func text(_ size: CGFloat) -> CGFloat { max(s(size), smallest) }

    // ───────────────────────────── Typographie ─────────────────────────────
    static func display(_ size: CGFloat = 34) -> Font { .custom("Sora-Bold", size: s(size)) }
    static func title(_ size: CGFloat = 22) -> Font { .custom("Sora-SemiBold", size: s(size)) }
    static func body(_ size: CGFloat = 15) -> Font { .custom("Manrope-Medium", size: text(size)) }
    static func bodyRegular(_ size: CGFloat = 15) -> Font { .custom("Manrope-Regular", size: text(size)) }
    static func label(_ size: CGFloat = 15) -> Font { .custom("Manrope-SemiBold", size: text(size)) }
    static func strong(_ size: CGFloat = 15) -> Font { .custom("Manrope-Bold", size: text(size)) }
    static func eyebrow(_ size: CGFloat = 11) -> Font { .custom("Manrope-Bold", size: max(s(size), smallestCaps)) }
    static func mono(_ size: CGFloat = 13) -> Font { .custom("Manrope-SemiBold", size: text(size)).monospacedDigit() }
}

extension Color {
    init(hex: UInt32, opacity: Double = 1) {
        self.init(.sRGB,
                  red: Double((hex >> 16) & 0xFF) / 255,
                  green: Double((hex >> 8) & 0xFF) / 255,
                  blue: Double(hex & 0xFF) / 255,
                  opacity: opacity)
    }
}

/// Fond de l'app : nuit dégradée et deux lueurs (indigo, violet).
struct AppBackground: View {
    var body: some View { BackgroundPaint().ignoresSafeArea() }
}

private struct BackgroundPaint: View {
    var body: some View {
        ZStack {
            LinearGradient(colors: [Theme.bg, Theme.abyss], startPoint: .top, endPoint: .bottom)
            RadialGradient(colors: [Theme.accent.opacity(0.22), .clear], center: UnitPoint(x: 0.12, y: 0.0),
                           startRadius: 0, endRadius: Theme.s(520))
            RadialGradient(colors: [Theme.violet.opacity(0.16), .clear], center: UnitPoint(x: 0.95, y: 0.25),
                           startRadius: 0, endRadius: Theme.s(460))
        }
    }
}

#if os(iOS)
/// Page sans barre de titre : ce qui défile s'efface sous l'heure et la batterie, au lieu de s'y mélanger. C'est le haut du
/// fond de l'écran, repassé devant : il ne se voit pas tant que rien ne passe dessous.
struct StatusBarShade: View {
    var body: some View {
        GeometryReader { geo in
            let top = geo.safeAreaInsets.top
            if top > 0 {
                BackgroundPaint()
                    .frame(width: geo.size.width, height: geo.size.height + top + geo.safeAreaInsets.bottom)
                    .frame(height: top + 10, alignment: .top)
                    .clipped()
                    .mask {
                        LinearGradient(stops: [.init(color: .black, location: 0), .init(color: .black, location: 0.72), .init(color: .clear, location: 1)],
                                       startPoint: .top, endPoint: .bottom)
                    }
                    .offset(y: -top)
            }
        }
        .allowsHitTesting(false)
        .accessibilityHidden(true)
    }
}
#endif

/// Petite étiquette en capitales espacées (« EN DIRECT », « FILMS »…).
struct Eyebrow: View {
    let text: String
    var color: Color = Theme.accentBright
    var body: some View {
        Text(text.uppercased())
            .font(Theme.eyebrow())
            .tracking(Theme.s(1.6))
            .foregroundStyle(color)
            // En capitales, VoiceOver épelle parfois le mot
            .accessibilityLabel(text)
    }
}

/// Badge (DIRECT, FHD, 4K, MULTI…).
struct Badge: View {
    let text: String
    var style: Style = .neutral

    /// `onImage` : posée sur une affiche, claire ou sombre.
    enum Style { case neutral, live, accent, gold, onImage }

    var body: some View {
        HStack(spacing: Theme.s(4)) {
            if style == .live {
                Circle().fill(Color.white).frame(width: Theme.s(5), height: Theme.s(5))
            }
            Text(text.uppercased())
                .font(Theme.eyebrow(10))
                .tracking(Theme.s(0.8))
                .accessibilityLabel(text)
        }
        .padding(.horizontal, Theme.s(7))
        .padding(.vertical, Theme.s(3))
        .foregroundStyle(foreground)
        .background(background, in: RoundedRectangle(cornerRadius: Theme.s(6), style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: Theme.s(6), style: .continuous).strokeBorder(border, lineWidth: 1))
    }

    private var foreground: Color {
        switch style {
        case .live, .onImage: return .white
        case .gold: return Theme.gold
        case .accent: return Theme.accentBright
        case .neutral: return Theme.textDim
        }
    }

    private var background: Color {
        switch style {
        case .live: return Theme.onAir
        case .gold: return Theme.gold.opacity(0.12)
        case .accent: return Theme.accent.opacity(0.18)
        case .neutral: return Color.white.opacity(0.08)
        case .onImage: return Color.black.opacity(0.66)
        }
    }

    private var border: Color {
        switch style {
        case .live: return .clear
        case .gold: return Theme.gold.opacity(0.4)
        case .accent: return Theme.accentBright.opacity(0.45)
        case .neutral: return Color.white.opacity(0.12)
        case .onImage: return Color.white.opacity(0.2)
        }
    }
}

/// Barre d'avancement fine (programme en cours, reprise).
struct ProgressLine: View {
    let value: Double
    var color: Color = Theme.accent
    var height: CGFloat = 4

    var body: some View {
        GeometryReader { g in
            ZStack(alignment: .leading) {
                Capsule().fill(Color.white.opacity(0.14))
                Capsule().fill(color).frame(width: max(0, min(1, value)) * g.size.width)
            }
        }
        .frame(height: Theme.s(height))
        .accessibilityElement()
        .accessibilityLabel("\(Int(max(0, min(1, value)) * 100)) %")
    }
}

/// Note sur 10 (« ★ 7,8 », ou « ★ 7.8 » en anglais).
struct RatingLabel: View {
    let rating: Double
    var body: some View {
        Text("★ " + Self.text(rating))
            .font(Theme.label(13))
            .foregroundStyle(Theme.gold)
            .accessibilityLabel(Self.spoken(rating))
    }

    static func text(_ rating: Double) -> String { String(format: "%.1f", locale: Tr.locale, rating) }

    /// Ce que lit VoiceOver.
    static func spoken(_ rating: Double) -> String {
        T("Note \(text(rating)) sur 10", "Rated \(text(rating)) out of 10", "Nota \(text(rating)) de 10")
    }
}

/// Bouton de la charte : focus Apple TV (agrandi, lueur), appui iPhone (léger enfoncement).
struct FluxButtonStyle: ButtonStyle {
    var focusScale: CGFloat = 1.06
    var cornerRadius: CGFloat = 14
    var showsRing = true
    var glows = true

    /// Carte dont le titre est sous l'image : l'image porte elle-même le contour et la lueur (`cardFocus`).
    static let card = FluxButtonStyle(showsRing: false, glows: false)

    func makeBody(configuration: Configuration) -> some View {
        FluxButtonBody(configuration: configuration, focusScale: focusScale, cornerRadius: cornerRadius, showsRing: showsRing, glows: glows)
    }
}

private struct FluxButtonBody: View {
    @Environment(\.isFocused) private var focused
    let configuration: ButtonStyleConfiguration
    let focusScale: CGFloat
    let cornerRadius: CGFloat
    let showsRing: Bool
    let glows: Bool

    var body: some View {
        configuration.label
            .focusRing(focused && showsRing, cornerRadius)
            .scaleEffect(configuration.isPressed ? 0.97 : (focused ? focusScale : 1))
            .focusGlow(focused && glows)
            .brightness(configuration.isPressed ? -0.05 : 0)
            .animation(.spring(response: 0.28, dampingFraction: 0.78), value: focused)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
    }
}

/// Focus d'une carte : contour et lueur autour de son image seule.
private struct CardFocus: ViewModifier {
    @Environment(\.isFocused) private var focused
    let cornerRadius: CGFloat

    func body(content: Content) -> some View {
        content.focusRing(focused, cornerRadius).focusGlow(focused)
    }
}

extension View {
    /// Image d'une carte (bouton de style `FluxButtonStyle.card`).
    func cardFocus(_ cornerRadius: CGFloat) -> some View { modifier(CardFocus(cornerRadius: cornerRadius)) }

    fileprivate func focusRing(_ on: Bool, _ cornerRadius: CGFloat) -> some View {
        overlay(RoundedRectangle(cornerRadius: Theme.s(cornerRadius), style: .continuous).strokeBorder(Color.white, lineWidth: on ? Theme.s(3) : 0))
    }

    fileprivate func focusGlow(_ on: Bool) -> some View {
        shadow(color: on ? Theme.accent.opacity(0.55) : .clear, radius: on ? Theme.s(18) : 0, y: on ? Theme.s(8) : 0)
    }
}

/// Bouton principal (dégradé indigo → violet) ou secondaire (verre).
struct PillButton: View {
    let title: String
    var systemImage: String?
    var primary = true
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: Theme.s(8)) {
                if let systemImage { Image(systemName: systemImage).font(.system(size: Theme.s(15), weight: .bold)) }
                Text(title).font(Theme.strong(15)).lineLimit(1)
            }
            .padding(.horizontal, Theme.s(20))
            .padding(.vertical, Theme.s(12))
            .foregroundStyle(primary ? Color.white : Theme.text)
            .background {
                if primary {
                    Capsule().fill(Theme.accentGradient)
                } else {
                    Capsule().fill(Theme.glassStrong)
                }
            }
            .overlay(Capsule().strokeBorder(Color.white.opacity(primary ? 0 : 0.12), lineWidth: 1))
            .contentShape(Capsule())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.08, cornerRadius: 40))
    }
}

/// Bouton rond à icône (favori, recommencer…).
struct RoundIconButton: View {
    let systemImage: String
    var tint: Color = Theme.text
    var label: String
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: systemImage)
                .font(.system(size: Theme.s(17), weight: .semibold))
                .foregroundStyle(tint)
                .frame(width: Theme.s(46), height: Theme.s(46))
                .background(Circle().fill(Theme.glassStrong))
                .overlay(Circle().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                .contentShape(Circle())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.12, cornerRadius: 40))
        .accessibilityLabel(label)
    }
}

/// Titre de rangée.
struct SectionTitle: View {
    let title: String
    var count: Int?
    var body: some View {
        HStack(alignment: .firstTextBaseline, spacing: Theme.s(10)) {
            Text(title).font(Theme.title(19)).foregroundStyle(Theme.text)
            if let count { Text("\(count)").font(Theme.label(13)).foregroundStyle(Theme.textFaint) }
            Spacer(minLength: 0)
        }
    }
}

/// Message d'état (vide, erreur, chargement) au centre d'un écran.
struct StateMessage: View {
    let systemImage: String
    let title: String
    var message: String?
    var actionTitle: String?
    var action: (() -> Void)?

    var body: some View {
        VStack(spacing: Theme.s(12)) {
            Image(systemName: systemImage)
                .font(.system(size: Theme.s(36), weight: .semibold))
                .foregroundStyle(Theme.accentBright)
                .frame(width: Theme.s(76), height: Theme.s(76))
                .background(Circle().fill(Theme.accent.opacity(0.14)))
            Text(title).font(Theme.title(18)).foregroundStyle(Theme.text).multilineTextAlignment(.center)
            if let message {
                Text(message).font(Theme.bodyRegular(14)).foregroundStyle(Theme.textDim).multilineTextAlignment(.center)
                    .frame(maxWidth: Theme.s(420))
            }
            if let actionTitle, let action {
                PillButton(title: actionTitle, systemImage: "arrow.clockwise", action: action).padding(.top, Theme.s(6))
            }
        }
        .padding(Theme.s(24))
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

/// Indicateur de chargement de la charte.
struct LoadingView: View {
    var text = T("Chargement…", "Loading…")
    var body: some View {
        VStack(spacing: Theme.s(14)) {
            ProgressView().tint(Theme.accentBright).scaleEffect(Theme.scale)
            Text(text).font(Theme.label(14)).foregroundStyle(Theme.textDim)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

/// Logo FluxTV (pastille + nom), avec le badge Soutien pour qui a le pack.
struct BrandLogo: View {
    var size: CGFloat = 30
    var supporter = false
    var body: some View {
        HStack(spacing: Theme.s(10)) {
            Image("BrandMark")
                .resizable()
                .scaledToFit()
                .frame(width: Theme.s(size), height: Theme.s(size))
                .clipShape(RoundedRectangle(cornerRadius: Theme.s(size * 0.24), style: .continuous))
                .overlay(alignment: .bottomTrailing) { if supporter { badge } }
            Text("FluxTV").font(Theme.display(size * 0.62)).foregroundStyle(Theme.text)
                // Jamais coupé en deux, même en très gros caractères
                .lineLimit(1).fixedSize()
        }
        .accessibilityElement(children: .combine)
        .accessibilityLabel(supporter ? T("FluxTV, badge Soutien", "FluxTV, Supporter badge") : "FluxTV")
    }

    /// Petit cœur doré au coin de la pastille.
    private var badge: some View {
        Image(systemName: "heart.fill")
            .font(.system(size: Theme.s(size * 0.22), weight: .bold))
            .foregroundStyle(Theme.abyss)
            .frame(width: Theme.s(size * 0.47), height: Theme.s(size * 0.47))
            .background(Circle().fill(Theme.gold))
            .overlay(Circle().strokeBorder(Theme.abyss, lineWidth: Theme.s(1.5)))
            .offset(x: Theme.s(size * 0.19), y: Theme.s(size * 0.19))
    }
}

#if os(tvOS)
/// Texte où la télécommande s'arrête.
private struct Readable: ViewModifier {
    @FocusState private var focused: Bool

    func body(content: Content) -> some View {
        content
            .padding(Theme.s(8))
            .background(RoundedRectangle(cornerRadius: Theme.s(12), style: .continuous).fill(Color.white.opacity(focused ? 0.1 : 0)))
            .focusable()
            .focused($focused)
            .padding(-Theme.s(8))
    }
}

/// Bouton qui prend la télécommande quand il paraît.
private struct TakesFocus: ViewModifier {
    let active: Bool
    @FocusState private var focused: Bool

    func body(content: Content) -> some View {
        content
            .focused($focused)
            .onAppear { if active { focused = true } }
    }
}
#endif

extension View {
    /// Apple TV : premier bouton d'un panneau ou d'une carte ouverts par-dessus un écran. La télécommande y va d'elle-même ; sans
    /// cela, elle resterait sur l'écran de dessous. Sans effet ailleurs.
    @ViewBuilder func takesFocus(_ active: Bool = true) -> some View {
        #if os(tvOS)
        modifier(TakesFocus(active: active))
        #else
        self
        #endif
    }

    /// Apple TV : un écran ne défile que si la télécommande a où s'arrêter. Pour les longs textes ; sans effet ailleurs.
    /// Son fond dépasse un peu le texte : il lui faut `readableMargin` autour.
    @ViewBuilder func tvReadable() -> some View {
        #if os(tvOS)
        modifier(Readable())
        #else
        self
        #endif
    }

    /// Apple TV : la télécommande a où s'arrêter pendant un chargement. Sans rien de choisi, la touche Menu n'arrive plus à l'écran.
    @ViewBuilder func tvAnchor() -> some View {
        #if os(tvOS)
        focusable()
        #else
        self
        #endif
    }

    /// Titre de l'écran, dans la barre de l'iPhone. Sur Apple TV, l'onglet le dit déjà (et le système l'écrirait en gris).
    @ViewBuilder func screenTitle(_ title: String) -> some View {
        #if os(iOS)
        navigationTitle(title).navigationBarTitleDisplayMode(.inline)
        #else
        self
        #endif
    }

    /// Apple TV : page ouverte en plein écran, sans la barre d'onglets. `fillsTop` : ni la place qu'elle garde en haut
    /// (les fiches, dont l'image va jusqu'au bord, la prennent déjà).
    @ViewBuilder func tvFullPage(fillsTop: Bool = false) -> some View {
        #if os(tvOS)
        padding(.top, fillsTop ? 60 : 0)
            .ignoresSafeArea(.container, edges: fillsTop ? .top : [])
            .toolbar(.hidden, for: .tabBar)
        #else
        self
        #endif
    }

    /// Groupe de navigation Apple TV (rangées) ; sans effet ailleurs.
    @ViewBuilder func tvFocusSection() -> some View {
        #if os(tvOS)
        self.focusSection()
        #else
        self
        #endif
    }
}
