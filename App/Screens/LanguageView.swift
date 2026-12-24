import SwiftUI

/// Premier lancement : choix de la langue (français, anglais ou portugais du Brésil), celle de l'appareil proposée
/// d'office. Textes dans les trois langues, quelle que soit celle de l'appareil.
struct LanguageView: View {
    let onChoose: (Tr.Language) -> Void

    @FocusState private var focused: Tr.Language?

    #if os(tvOS)
    /// Deux colonnes : tout tient à l'écran.
    var body: some View {
        HStack(spacing: Theme.s(70)) {
            VStack(alignment: .leading, spacing: Theme.s(22)) {
                titles
                note
            }
            .frame(width: Theme.s(340), alignment: .leading)
            options.frame(width: Theme.s(330))
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .defaultFocus($focused, Lang.device)
        // Menu : la langue de l'appareil est gardée
        .onExitCommand { onChoose(Lang.device) }
    }
    #else
    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Theme.s(18)) {
                titles
                options
                note.padding(.top, Theme.s(4))
            }
            .padding(Theme.s(28))
            .frame(maxWidth: Theme.s(560))
            .background(RoundedRectangle(cornerRadius: Theme.s(28), style: .continuous).fill(Theme.surface.opacity(0.82)))
            .overlay(RoundedRectangle(cornerRadius: Theme.s(28), style: .continuous).strokeBorder(Theme.stroke, lineWidth: 1))
            .padding(.horizontal, Theme.pagePadding)
            .padding(.vertical, Theme.s(40))
            .frame(maxWidth: .infinity)
        }
        .defaultFocus($focused, Lang.device)
    }
    #endif

    private var titles: some View {
        VStack(alignment: .leading, spacing: Theme.s(6)) {
            BrandLogo(size: 44).padding(.bottom, Theme.s(16))
            Text(verbatim: "Choisis ta langue").font(Theme.display(30)).foregroundStyle(Theme.text)
            Text(verbatim: "Choose your language\nEscolha seu idioma").font(Theme.title(19)).foregroundStyle(Theme.textDim)
        }
        .fixedSize(horizontal: false, vertical: true)
    }

    private var options: some View {
        VStack(spacing: Theme.s(12)) {
            option(.fr, "Interface en français")
            option(.en, "English interface")
            option(.pt, "Interface em português")
        }
    }

    private var note: some View {
        Text(verbatim: "Modifiable à tout moment dans les réglages\nYou can change it anytime in Settings\nVocê pode mudar a qualquer momento nas Configurações")
            .font(Theme.bodyRegular(12))
            .foregroundStyle(Theme.textFaint)
            .fixedSize(horizontal: false, vertical: true)
    }

    /// Langue proposée d'office : liseré de couleur.
    private func option(_ language: Tr.Language, _ detail: String) -> some View {
        let shape = RoundedRectangle(cornerRadius: Theme.s(16), style: .continuous)
        return Button { onChoose(language) } label: {
            HStack(spacing: Theme.s(14)) {
                VStack(alignment: .leading, spacing: Theme.s(3)) {
                    Text(verbatim: Lang.name(language)).font(Theme.title(18)).foregroundStyle(Theme.text)
                    Text(verbatim: detail).font(Theme.bodyRegular(13)).foregroundStyle(Theme.textDim)
                }
                Spacer(minLength: 0)
                Image(systemName: "chevron.right")
                    .font(.system(size: Theme.s(14), weight: .bold))
                    .foregroundStyle(Theme.textFaint)
            }
            .padding(.horizontal, Theme.s(20))
            .padding(.vertical, Theme.s(16))
            .background(shape.fill(Theme.glassStrong))
            .overlay(shape.strokeBorder(language == Lang.device ? Theme.accentBright.opacity(0.6) : Theme.stroke, lineWidth: 1))
            .contentShape(shape)
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.04, cornerRadius: 16))
        .focused($focused, equals: language)
    }
}
