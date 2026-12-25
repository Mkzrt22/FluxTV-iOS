import SwiftUI

/// Contrôle parental : code, contenus pour adultes, catégories masquées. Ouvert avec le code, s'il y en a un.
struct ParentalView: View {
    @EnvironmentObject private var app: AppModel

    private var hideAdult: Binding<Bool> { Binding(get: { app.settings.hideAdult }, set: { app.settings.hideAdult = $0 }) }

    var body: some View {
        let hasCode = app.settings.parentalCode != nil, hidden = app.library.data.choices.hidden.count
        List {
            Section {
                if hasCode {
                    Button {
                        ask(.change) { app.showToast(T("Code changé", "PIN changed")) }
                    } label: { Label(T("Changer le code", "Change PIN"), systemImage: "lock.rotation") }
                    Button(role: .destructive) {
                        app.settings.parentalCode = nil
                        app.showToast(T("Code supprimé\u{A0}: tout le monde peut changer ces réglages", "PIN removed: anyone can change these settings"))
                    } label: { Label(T("Supprimer le code", "Remove PIN"), systemImage: "lock.open") }
                } else {
                    Button {
                        ask(.create) { app.showToast(T("Code créé", "PIN created")) }
                    } label: { Label(T("Créer un code", "Create a PIN"), systemImage: "lock") }
                }
            } header: { ListHeader(T("Code parental", "Parental PIN")) } footer: {
                ListFooter(hasCode
                     ? T("Il est demandé pour changer ou retirer la source, et pour ouvrir cet écran. Il n’existe pas de code de secours\u{A0}: oublié, il faut supprimer FluxTV de l’appareil et recommencer à zéro.",
                         "It’s required to change or remove the source, and to open this screen. There’s no backup PIN: if you forget it, you have to delete FluxTV from the device and start over.")
                     : T("Sans code, n’importe qui peut réafficher ce qui est masqué, ou changer de source.",
                         "Without a PIN, anyone can show what’s hidden again, or change the source."))
            }

            Section {
                Toggle(isOn: hideAdult) { Label(T("Masquer les contenus pour adultes", "Hide adult content"), systemImage: "eye.slash") }
                NavigationLink {
                    HiddenCategoriesView()
                } label: {
                    LabeledContent {
                        Text(hidden == 0 ? T("Aucune", "None") : String(hidden))
                    } label: { Label(T("Catégories masquées", "Hidden categories"), systemImage: "rectangle.stack.badge.minus") }
                }
            } header: { ListHeader(T("Contenus", "Content")) } footer: {
                ListFooter(T("Ce qui est masqué n’apparaît nulle part\u{A0}: listes, accueil, guide, recherche, favoris, historique.",
                       "What’s hidden doesn’t appear anywhere: lists, home, guide, search, favorites, history."))
            }
        }
        .fluxList()
        .screenTitle(T("Contrôle parental", "Parental controls"))
    }

    private func ask(_ purpose: CodeRequest.Purpose, _ done: @escaping () -> Void) {
        app.codeRequest = CodeRequest(purpose: purpose, onSuccess: done)
    }
}

/// Catégories cochées : masquées partout.
struct HiddenCategoriesView: View {
    @EnvironmentObject private var app: AppModel

    var body: some View {
        KindPage(title: T("Catégories masquées", "Hidden categories")) { kind in
            CategoryLoader(kind: kind, load: app.allCategories) { all in
                // Celles pour adultes sont déjà masquées toutes ensemble
                let list = all.filter { !app.settings.hideAdult || !$0.isAdult }
                Section {
                    ForEach(list) { c in
                        let hidden = app.library.data.choices.hides(kind, c.id)
                        CheckRow(title: c.name, checked: hidden) { app.library.setChoices { $0.setHidden(!hidden, c, kind) } }
                    }
                } footer: {
                    ListFooter(list.isEmpty ? T("Pas encore de catégories ici.", "No categories here yet.") : T("Coche une catégorie pour la masquer partout.", "Check a category to hide it everywhere."))
                }
            }
        }
    }
}

// ───────────────────────────── Pièces communes aux réglages ─────────────────────────────

/// Page de réglages en trois parties : chaînes, films, séries.
struct KindPage<Content: View>: View {
    let title: String
    @ViewBuilder let content: (ContentKind) -> Content
    @State private var kind = ContentKind.live

    var body: some View {
        Group {
            #if os(tvOS)
            VStack(spacing: Theme.s(14)) {
                picker
                List { content(kind) }.tvFocusSection()
            }
            #else
            List {
                picker.listRowBackground(Color.clear).listRowInsets(EdgeInsets())
                content(kind)
            }
            #endif
        }
        .fluxList()
        .screenTitle(title)
    }

    private var picker: some View {
        Picker(T("Type", "Type"), selection: $kind) {
            Text(T("Chaînes", "Channels")).tag(ContentKind.live)
            Text(T("Films", "Movies")).tag(ContentKind.movie)
            Text(T("Séries", "Series")).tag(ContentKind.series)
        }
        .pickerStyle(.segmented)
    }
}

/// Charge des catégories avant de montrer la suite.
struct CategoryLoader<Content: View>: View {
    let kind: ContentKind
    let load: (ContentKind) async throws -> [Category]
    @ViewBuilder let content: ([Category]) -> Content
    @State private var loaded: (kind: ContentKind, list: [Category])?
    @State private var problem: String?
    @State private var turn = 0

    var body: some View {
        Group {
            if let loaded, loaded.kind == kind {
                content(loaded.list)
            } else if let problem {
                Text(problem).foregroundStyle(.secondary)
                Button { turn += 1 } label: { Label(T("Réessayer", "Retry"), systemImage: "arrow.clockwise") }
            } else {
                HStack { Spacer(); ProgressView(); Spacer() }
            }
        }
        .task(id: "\(kind.rawValue) \(turn)") {
            problem = nil
            do {
                let list = try await load(kind)
                if !Task.isCancelled { loaded = (kind, list) }
            } catch {
                if !Task.isCancelled { problem = FluxError.message(error) }
            }
        }
    }
}

/// Ligne à cocher.
struct CheckRow: View {
    let title: String
    var detail: String?
    let checked: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: Theme.s(12)) {
                Image(systemName: checked ? "checkmark.circle.fill" : "circle").foregroundStyle(checked ? AnyShapeStyle(Theme.accentBright) : AnyShapeStyle(.secondary))
                Text(title).foregroundStyle(.primary)
                Spacer(minLength: 0)
                if let detail { Text(detail).foregroundStyle(.secondary) }
            }
            .contentShape(Rectangle())
        }
        .accessibilityAddTraits(checked ? .isSelected : [])
    }
}

extension View {
    /// Liste de réglages aux couleurs de l'app.
    func fluxList() -> some View {
        self
            #if os(iOS)
            .listStyle(.insetGrouped)
            .scrollContentBackground(.hidden)
            #else
            .labelStyle(ListLabelStyle())
            .toggleStyle(ListToggleStyle())
            #endif
            .fluxScreen()
    }
}

/// Titre d'une rubrique. L'Apple TV l'écrit en gris sombre, illisible du canapé.
struct ListHeader: View {
    let text: String
    init(_ text: String) { self.text = text }

    var body: some View {
        #if os(tvOS)
        Text(text).font(Theme.title(16)).foregroundStyle(Theme.accentBright)
        #else
        Text(text)
        #endif
    }
}

/// Note sous une rubrique : sur Apple TV, elle se distingue des lignes à choisir.
struct ListFooter: View {
    let text: String
    init(_ text: String) { self.text = text }

    var body: some View {
        #if os(tvOS)
        Text(text).font(Theme.body(13)).foregroundStyle(Theme.textDim)
        #else
        Text(text)
        #endif
    }
}

#if os(tvOS)
/// L'Apple TV colle l'icône au texte.
private struct ListLabelStyle: LabelStyle {
    func makeBody(configuration: Configuration) -> some View { Row(configuration: configuration) }

    private struct Row: View {
        @Environment(\.isFocused) private var focused
        let configuration: LabelStyleConfiguration

        var body: some View {
            HStack(spacing: Theme.s(12)) {
                // Ligne choisie : fond blanc, l'icône fonce
                configuration.icon.foregroundStyle(focused ? Theme.accentFill : Theme.accentBright).frame(width: Theme.s(24))
                configuration.title
            }
        }
    }
}

/// Oui ou non : le système l'écrirait dans la langue de l'Apple TV, pas dans celle de l'app.
private struct ListToggleStyle: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View {
        Button { configuration.isOn.toggle() } label: {
            HStack {
                configuration.label
                Spacer(minLength: Theme.s(12))
                Text(configuration.isOn ? T("Activé", "On") : T("Désactivé", "Off")).foregroundStyle(.secondary)
            }
        }
        .accessibilityAddTraits(configuration.isOn ? .isSelected : [])
    }
}
#endif
