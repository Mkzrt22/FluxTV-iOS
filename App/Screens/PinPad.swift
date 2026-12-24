import SwiftUI

/// Demande du code parental, ou choix d'un nouveau. `onSuccess` s'exécute une fois le pavé refermé.
struct CodeRequest: Identifiable {
    enum Purpose { case check, create, change }
    let id = UUID()
    var purpose = Purpose.check
    var reason: String?
    let onSuccess: () -> Void
}

/// Code parental à 4 chiffres : pavé tactile sur iPhone et iPad, à la télécommande sur Apple TV.
struct PinPad: View {
    @EnvironmentObject private var app: AppModel
    let request: CodeRequest

    private enum Step { case ask, create, confirm }
    @State private var step: Step
    @State private var typed = ""
    @State private var chosen = ""
    @State private var message = ""
    @State private var isError = false
    /// Trop de codes faux : le pavé attend.
    @State private var locked = false
    @FocusState private var focused: String?

    init(request: CodeRequest) {
        self.request = request
        _step = State(initialValue: request.purpose == .create ? .create : .ask)
    }

    var body: some View {
        ZStack {
            AppBackground()
            #if os(tvOS)
            wide
            #else
            // iPhone couché : le pavé passe à côté du texte
            ViewThatFits(in: .vertical) {
                tall
                wide
            }
            .padding(20)
            #endif
        }
        .onAppear { focused = "1" }
        .task(id: locked) { await waitIfLocked() }
    }

    private var tall: some View {
        VStack(spacing: Theme.s(26)) {
            texts(.center)
            keypad
        }
    }

    private var wide: some View {
        HStack(spacing: Theme.s(56)) {
            texts(.leading).frame(maxWidth: Theme.s(300), alignment: .leading)
            keypad
        }
    }

    // ───────────────────────────── Texte ─────────────────────────────

    private func texts(_ alignment: HorizontalAlignment) -> some View {
        VStack(alignment: alignment, spacing: Theme.s(12)) {
            Image(systemName: "lock.fill")
                .font(.system(size: Theme.s(22), weight: .semibold)).foregroundStyle(Theme.accentBright)
                .frame(width: Theme.s(52), height: Theme.s(52))
                .background(Circle().fill(Theme.accent.opacity(0.16)))
                .accessibilityHidden(true)
            Text(title).font(Theme.title(22)).foregroundStyle(Theme.text)
            Text(reason).font(Theme.bodyRegular(15)).foregroundStyle(Theme.textDim)
            HStack(spacing: Theme.s(16)) {
                ForEach(0..<ParentalCode.length, id: \.self) { i in
                    Circle().fill(i < typed.count ? Color.white : .clear)
                        .overlay(Circle().strokeBorder(i < typed.count ? Color.white : Theme.textFaint, lineWidth: Theme.s(2)))
                        .frame(width: Theme.s(16), height: Theme.s(16))
                }
            }
            .padding(.vertical, Theme.s(6))
            .accessibilityElement()
            .accessibilityLabel(T("\(typed.count) chiffres sur \(ParentalCode.length)", "\(typed.count) of \(ParentalCode.length) digits", "\(typed.count) de \(ParentalCode.length) dígitos"))
            // Hauteur gardée : le pavé ne bouge pas quand un message arrive
            Text(message.isEmpty ? " " : message).font(Theme.label(14)).foregroundStyle(isError ? Theme.error : Theme.textDim)
                .frame(minHeight: Theme.s(40), alignment: .top)
        }
        .multilineTextAlignment(alignment == .center ? .center : .leading)
        .fixedSize(horizontal: false, vertical: true)
    }

    private var title: String {
        switch step {
        case .ask: return T("Code parental", "Parental PIN")
        case .create: return request.purpose == .change ? T("Nouveau code", "New PIN") : T("Crée ton code parental", "Create your parental PIN")
        case .confirm: return T("Confirme ton code", "Confirm your PIN")
        }
    }

    private var reason: String {
        switch step {
        case .ask: return request.reason ?? (request.purpose == .change ? T("Entre d’abord ton code actuel.", "First enter your current PIN.") : T("Entre ton code à 4 chiffres.", "Enter your 4-digit PIN."))
        case .create:
            return request.purpose == .change ? T("Choisis 4 nouveaux chiffres.", "Choose 4 new digits.")
                : T("4 chiffres, à garder pour toi\u{A0}: ils protègent la source, les contenus pour adultes et les catégories masquées.",
                    "4 digits, for you only: they protect the source, adult content and hidden categories.")
        case .confirm: return T("Tape les mêmes 4 chiffres une seconde fois.", "Type the same 4 digits again.")
        }
    }

    // ───────────────────────────── Pavé ─────────────────────────────

    private var keypad: some View {
        VStack(spacing: Theme.s(12)) {
            ForEach([["1", "2", "3"], ["4", "5", "6"], ["7", "8", "9"], ["erase", "0", "close"]], id: \.self) { line in
                HStack(spacing: Theme.s(12)) {
                    ForEach(line, id: \.self) { key($0) }
                }
            }
        }
        .tvFocusSection()
    }

    private func key(_ k: String) -> some View {
        Button { press(k) } label: {
            Group {
                switch k {
                case "erase": Image(systemName: "delete.left").font(.system(size: Theme.s(20), weight: .semibold))
                case "close": Image(systemName: "xmark").font(.system(size: Theme.s(18), weight: .semibold))
                default: Text(verbatim: k).font(Theme.title(24))
                }
            }
            .foregroundStyle(Theme.text)
            .frame(width: Theme.s(78), height: Theme.s(60))
            .background(RoundedRectangle(cornerRadius: Theme.s(16), style: .continuous).fill(k.count == 1 ? Theme.glassStrong : Theme.glass))
            .contentShape(Rectangle())
        }
        .buttonStyle(FluxButtonStyle(focusScale: 1.08, cornerRadius: 16))
        .focused($focused, equals: k)
        .opacity(locked && k.count == 1 ? 0.4 : 1)
        .accessibilityLabel(k == "erase" ? T("Effacer", "Erase") : k == "close" ? T("Annuler", "Cancel") : k)
    }

    private func press(_ k: String) {
        switch k {
        case "close": app.codeRequest = nil
        case "erase": if !typed.isEmpty { typed.removeLast() }
        default:
            guard !locked, typed.count < ParentalCode.length else { return }
            typed += k
            guard typed.count == ParentalCode.length else { return }
            // Le temps de voir le dernier point se remplir
            Task {
                try? await Task.sleep(nanoseconds: 150_000_000)
                complete(typed)
            }
        }
    }

    private func complete(_ code: String) {
        guard code.count == ParentalCode.length else { return }
        typed = ""
        switch step {
        case .ask:
            guard var saved = app.settings.parentalCode else { return app.codeAccepted(request) }
            let result = saved.check(code)
            app.settings.parentalCode = saved       // une erreur compte, même après une relance
            switch result {
            case .right: if request.purpose == .change { go(.create) } else { app.codeAccepted(request) }
            case .wrong(let left):
                say(left > 1 ? T("Code incorrect. Encore \(left) essais.", "Wrong PIN. \(left) tries left.", "PIN incorreto. Restam \(left) tentativas.")
                    : T("Code incorrect. Dernier essai avant une attente.", "Wrong PIN. Last try before a wait."), error: true)
            case .locked: locked = true
            }
        case .create:
            chosen = code
            go(.confirm)
        case .confirm:
            guard code == chosen, let new = ParentalCode(code) else {
                go(.create)
                return say(T("Les deux codes ne sont pas les mêmes. Recommence.", "The two PINs don’t match. Start again."), error: true)
            }
            app.settings.parentalCode = new
            app.codeAccepted(request)
        }
    }

    private func go(_ next: Step) {
        step = next
        message = ""
        focused = "1"
    }

    private func say(_ text: String, error: Bool) {
        message = text
        isError = error
        UIAccessibility.post(notification: .announcement, argument: text)
    }

    /// Trop de codes faux : le temps qui reste, seconde après seconde, même si l'app vient d'être relancée.
    private func waitIfLocked() async {
        while step == .ask, let left = app.settings.parentalCode?.remaining(), left > 0 {
            locked = true
            let seconds = Int(left.rounded(.up)), clock = String(format: "%d:%02d", seconds / 60, seconds % 60)
            message = T("Trop d’essais. Réessaie dans \(clock).", "Too many tries. Try again in \(clock).", "Tentativas demais. Tente de novo em \(clock).")
            isError = true
            try? await Task.sleep(nanoseconds: 1_000_000_000)
            if Task.isCancelled { return }
        }
        guard locked else { return }
        locked = false
        say(T("Tu peux réessayer.", "You can try again."), error: false)
    }
}
