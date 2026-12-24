import SwiftUI

/// « Mes pays et catégories » : pays gardés et ordre des catégories.
struct ChoicesView: View {
    @EnvironmentObject private var app: AppModel
    @State private var countries: [Country.Count]?
    @State private var problem: String?

    var body: some View {
        List {
            Section {
                NavigationLink {
                    CategoryOrderView()
                } label: { Label(T("Ordre des catégories", "Category order"), systemImage: "arrow.up.arrow.down") }
            } footer: {
                ListFooter(T("Garde les pays qui t’intéressent et range tes catégories\u{A0}: listes, guide et zapping suivent.",
                       "Keep the countries you care about and arrange your categories: lists, guide and channel surfing follow."))
            }
            Section {
                if let countries {
                    if countries.allSatisfy({ $0.code.isEmpty }) {
                        Text(T("Aucun pays reconnu dans les noms de tes chaînes\u{A0}: tout reste affiché.", "No country found in your channel names: everything stays visible."))
                            .foregroundStyle(.secondary)
                    } else {
                        let kept = app.library.data.choices.countries, known = Set(countries.map(\.code))
                        CheckRow(title: T("Tous les pays", "All countries"), checked: kept.isEmpty) { app.library.setChoices { $0.countries = [] } }
                        ForEach(countries) { c in
                            CheckRow(title: Country.name(c.code), detail: Self.detail(c), checked: kept.contains(c.code)) {
                                app.library.setChoices { $0.toggle(country: c.code, known: known) }
                            }
                        }
                    }
                } else if let problem {
                    Text(problem).foregroundStyle(.secondary)
                } else {
                    HStack { Spacer(); ProgressView(); Spacer() }
                }
            } header: { ListHeader(T("Pays", "Countries")) }
        }
        .fluxList()
        .screenTitle(T("Mes pays et catégories", "My countries and categories"))
        .task {
            do { countries = try await app.countries() } catch { if !Task.isCancelled { problem = FluxError.message(error) } }
        }
    }

    /// « 128 chaînes », ou « 3 catégories » pour un pays qui n'a que des films ou des séries.
    private static func detail(_ c: Country.Count) -> String {
        c.channels > 0 ? Format.count(c.channels, "chaîne", "chaînes", "channel", "channels", "canal", "canais")
            : Format.count(c.categories, "catégorie", "catégories", "category", "categories", "categoria", "categorias")
    }

    /// Pays gardés, en une ligne : « France », « France et 2 autres », « Tous les pays ».
    static func summary(_ kept: Set<String>) -> String {
        let names = kept.map(Country.name).sorted { $0.localizedCompare($1) == .orderedAscending }
        guard let first = names.first else { return T("Tous les pays", "All countries") }
        let more = names.count - 1
        return more == 0 ? first : T("\(first) et \(more) " + (more == 1 ? "autre" : "autres"), "\(first) and \(more) more", "\(first) e mais \(more)")
    }
}

/// Ordre des catégories : glissées du doigt sur iPhone et iPad, déplacées par un menu sur Apple TV.
struct CategoryOrderView: View {
    @EnvironmentObject private var app: AppModel

    var body: some View {
        KindPage(title: T("Ordre des catégories", "Category order")) { kind in
            CategoryLoader(kind: kind, load: app.shownCategories) { OrderRows(kind: kind, list: $0).id(kind) }
        }
        #if os(iOS)
        .environment(\.editMode, .constant(.active))
        #endif
    }
}

private struct OrderRows: View {
    @EnvironmentObject private var app: AppModel
    let kind: ContentKind
    /// Ordre à l'écran : il répond tout de suite, les listes de l'app suivent.
    @State var list: [Category]

    var body: some View {
        Section {
            #if os(tvOS)
            ForEach(Array(list.enumerated()), id: \.element.id) { at, c in
                Menu {
                    if at > 0 {
                        Button { move(c, to: 0) } label: { Label(T("Mettre en premier", "Move to the top"), systemImage: "arrow.up.to.line") }
                        Button { move(c, to: at - 1) } label: { Label(T("Monter", "Move up"), systemImage: "arrow.up") }
                    }
                    if at < list.count - 1 {
                        Button { move(c, to: at + 1) } label: { Label(T("Descendre", "Move down"), systemImage: "arrow.down") }
                        Button { move(c, to: list.count - 1) } label: { Label(T("Mettre en dernier", "Move to the bottom"), systemImage: "arrow.down.to.line") }
                    }
                } label: {
                    HStack(spacing: Theme.s(14)) {
                        Text("\(at + 1)").foregroundStyle(Theme.textDim).monospacedDigit()
                        Text(c.name).foregroundStyle(Theme.text)
                        Spacer(minLength: 0)
                    }
                    .font(Theme.label(15))
                    .padding(.horizontal, Theme.s(16)).padding(.vertical, Theme.s(10))
                    .background(RoundedRectangle(cornerRadius: Theme.s(14), style: .continuous).fill(Theme.glass))
                    .contentShape(Rectangle())
                }
                .menuStyle(.button)
                .buttonStyle(FluxButtonStyle(focusScale: 1.02))
                .listRowInsets(EdgeInsets(top: Theme.s(3), leading: Theme.s(8), bottom: Theme.s(3), trailing: Theme.s(8)))
                .listRowBackground(Color.clear)
            }
            #else
            ForEach(list) { Text($0.name) }
                .onMove { from, to in
                    list.move(fromOffsets: from, toOffset: to)
                    save()
                }
            #endif
            if app.library.data.choices.hasOrder(kind) {
                Button {
                    app.library.setChoices { $0.resetOrder(kind) }
                    Task { if let l = try? await app.shownCategories(kind) { list = l } }
                    app.showToast(T("Ordre du fournisseur remis", "Provider’s order restored"))
                } label: { Label(T("Remettre l’ordre du fournisseur", "Restore the provider’s order"), systemImage: "arrow.uturn.backward") }
                #if os(iOS)
                .buttonStyle(.borderless)
                #endif
            }
        } footer: {
            ListFooter(list.isEmpty ? T("Pas encore de catégories ici.", "No categories here yet.")
                 : T("Monte ou descends une catégorie\u{A0}: elle garde cette place partout dans l’app.", "Move a category up or down: it keeps that place everywhere in the app."))
        }
    }

    private func save() { app.library.setChoices { $0.setOrder(list.map(\.id), kind) } }

    #if os(tvOS)
    private func move(_ c: Category, to index: Int) {
        list.removeAll { $0.id == c.id }
        list.insert(c, at: min(index, list.count))
        save()
    }
    #endif
}
