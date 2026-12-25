import Combine
import Foundation
import StoreKit

/**
 Pack Soutien : achat intégré facultatif, payé une seule fois et gardé pour toujours sur le compte Apple (iPhone, iPad et
 Apple TV). En remerciement, il débloque le thème Or et le badge Soutien ; toutes les fonctions de l'app restent gratuites.
 Tant que l'achat n'existe pas dans App Store Connect, ou que l'App Store ne répond pas, l'app n'en parle pas.
 */
@MainActor
final class SupportStore: ObservableObject {
    /// Identifiant de l'achat dans App Store Connect (type « non consommable »). Voir `AppStore/Pack-Soutien.md`.
    static let productId = "bzh.fluxtv.player.packsoutien"

    enum Outcome { case done, pending, cancelled, nothing, network, failed }

    /// Pack acheté. Dernier état connu : le thème Or s'affiche aussi hors connexion.
    @Published private(set) var owned: Bool
    /// Prix dans la monnaie du compte (« 1,99 € ») ; nil : achat impossible pour le moment.
    @Published private(set) var price: String?
    @Published private(set) var busy = false
    /// Thème Or choisi dans les réglages (actif seulement avec le pack).
    @Published private(set) var goldTheme: Bool

    /// Interface aux couleurs du pack.
    var golden: Bool { owned && goldTheme }
    /// De quoi parler du pack dans les réglages : il est acheté, ou il peut l'être.
    var isShown: Bool { owned || price != nil }

    /// Couleurs changées ; `asked` : par un geste dans les réglages (thème Or, achat, restauration).
    var onColors: ((_ asked: Bool) -> Void)?

    private let defaults = UserDefaults.standard
    private var product: Product?
    private var updates: Task<Void, Never>?
    #if DEBUG
    /// Captures automatiques : « -FluxTVSupport offre », « or » ou « indigo », sans passer par l'App Store.
    private let testing = UserDefaults.standard.string(forKey: "FluxTVSupport")
    #endif

    init() {
        let d = UserDefaults.standard
        d.register(defaults: ["goldTheme": true])
        owned = d.bool(forKey: "supporter")
        goldTheme = d.bool(forKey: "goldTheme")
        #if DEBUG
        if let testing {
            owned = testing != "offre"
            goldTheme = testing != "indigo"
            price = T("1,99 €", "$1.99", "R$ 9,90")
        }
        #endif
        Theme.setGolden(golden)
    }

    /// Au lancement : achat relu, puis suivi (accord d'un parent, achat sur un autre appareil, remboursement).
    func start() {
        #if DEBUG
        if testing != nil { return }
        #endif
        guard updates == nil else { return }
        updates = Task { [weak self] in
            await self?.refresh()
            for await update in Transaction.updates {
                guard case .verified(let transaction) = update else { continue }
                await transaction.finish()
                await self?.refresh()
            }
        }
    }

    /// Prix demandé à l'App Store, à l'ouverture des réglages.
    func load() async {
        #if DEBUG
        if testing != nil { return }
        #endif
        guard !owned, product == nil, AppStore.canMakePayments else { return }
        guard let found = try? await Product.products(for: [Self.productId]).first else { return }
        product = found
        price = found.displayPrice
    }

    /// `pay` : fenêtre de paiement d'Apple, ouverte par l'écran.
    func buy(_ pay: (Product) async throws -> Product.PurchaseResult) async -> Outcome {
        guard let product, !busy else { return .cancelled }
        busy = true
        defer { busy = false }
        do {
            switch try await pay(product) {
            case .success(.verified(let transaction)):
                await transaction.finish()
                update(owned: true)
                return .done
            case .pending: return .pending
            case .userCancelled: return .cancelled
            default: return .failed
            }
        } catch { return Self.outcome(of: error) }
    }

    /// « Restaurer mon achat » : le compte Apple est relu (le système peut demander son mot de passe).
    func restore() async -> Outcome {
        guard !busy else { return .cancelled }
        busy = true
        defer { busy = false }
        do {
            try await AppStore.sync()
            await refresh()
            return owned ? .done : .nothing
        } catch { return Self.outcome(of: error) }
    }

    func setGoldTheme(_ on: Bool) { update(gold: on) }

    /**
     Achat relu sur l'appareil (il marche hors connexion). Sans aucune trace de l'achat, l'état connu reste : seul un achat
     remboursé fait perdre le pack.
     */
    private func refresh() async {
        guard case .verified(let transaction)? = await Transaction.latest(for: Self.productId) else { return }
        update(owned: transaction.revocationDate == nil)
    }

    private func update(owned: Bool? = nil, gold: Bool? = nil) {
        let before = golden
        if let owned, owned != self.owned {
            self.owned = owned
            defaults.set(owned, forKey: "supporter")
        }
        if let gold, gold != goldTheme {
            goldTheme = gold
            defaults.set(gold, forKey: "goldTheme")
        }
        guard golden != before else { return }
        Theme.setGolden(golden)
        // Achat en cours : l'App Store l'annonce parfois à `start` avant de répondre à `buy`
        onColors?(busy || gold != nil)
    }

    private static func outcome(of error: Error) -> Outcome {
        switch error {
        case StoreKitError.userCancelled: return .cancelled
        case StoreKitError.networkError: return .network
        default: return .failed
        }
    }
}
