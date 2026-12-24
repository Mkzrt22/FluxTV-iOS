import SwiftUI

/// Ouverture de l'app : le logo s'allume, puis laisse la place aux écrans, qui se préparent derrière. Un appui la passe.
struct IntroView: View {
    let onEnd: () -> Void
    @State private var lit = false
    @State private var leaving = false

    var body: some View {
        ZStack {
            AppBackground()
            RadialGradient(colors: [Theme.accent.opacity(0.55), Theme.violet.opacity(0.25), .clear], center: .center, startRadius: 0, endRadius: Theme.s(280))
                .scaleEffect(lit ? 1 : 0.3)
                .opacity(lit ? 1 : 0)
                .ignoresSafeArea()
            BrandLogo(size: 64)
                .scaleEffect(leaving ? 1.5 : lit ? 1 : 0.86)
        }
        .opacity(leaving ? 0 : 1)
        .contentShape(Rectangle())
        .onTapGesture(perform: leave)
        .task {
            withAnimation(.spring(response: 0.6, dampingFraction: 0.7)) { lit = true }
            try? await Task.sleep(nanoseconds: 950_000_000)
            leave()
        }
        .accessibilityHidden(true)
    }

    private func leave() {
        guard !leaving else { return }
        withAnimation(.easeIn(duration: 0.3)) { leaving = true }
        Task {
            try? await Task.sleep(nanoseconds: 300_000_000)
            onEnd()
        }
    }
}
