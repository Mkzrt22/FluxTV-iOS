#if os(iOS)
import SwiftUI
import UniformTypeIdentifiers

/// iPhone et iPad : sauvegarde dans un fichier (l'Apple TV, elle, passe par un téléphone : `PhonePage`).
struct BackupView: View {
    @EnvironmentObject private var app: AppModel
    @State private var file: BackupFile?
    @State private var saving = false
    @State private var choosing = false

    var body: some View {
        List {
            Section {
                Button {
                    file = app.makeBackup().map { BackupFile(data: $0) }
                    saving = file != nil
                } label: { Label(T("Enregistrer une sauvegarde", "Save a backup"), systemImage: "square.and.arrow.down") }
                Button { choosing = true } label: { Label(T("Restaurer une sauvegarde", "Restore a backup"), systemImage: "clock.arrow.circlepath") }
            } footer: {
                ListFooter(T("Tes favoris, ton historique, tes reprises et les épisodes vus, sans aucun identifiant de compte. Le même fichier se restaure dans FluxTV sur un autre appareil. Il s’ajoute à ce qui est déjà là\u{A0}: rien n’est perdu.",
                       "Your favorites, history, watch progress and watched episodes, without any login details. The same file can be restored in FluxTV on another device. It’s added to what’s already there: nothing is lost."))
            }
        }
        .fluxList()
        .screenTitle(T("Sauvegarde et restauration", "Backup and restore"))
        .fileExporter(isPresented: $saving, document: file, contentType: .json, defaultFilename: Backup.fileName) { result in
            switch result {
            case .success: app.showToast(T("Sauvegarde enregistrée", "Backup saved"))
            case .failure(let error): app.showToast(error.localizedDescription, isError: true)
            }
        }
        .fileImporter(isPresented: $choosing, allowedContentTypes: [.json, .plainText]) { result in
            guard case .success(let url) = result else { return }
            let count = Self.read(url).flatMap { app.restoreBackup($0) }
            app.showToast(Backup.result(count), isError: (count ?? 0) == 0)
        }
    }

    /// Fichier choisi hors de l'app : à demander au système, et à ne lire que s'il a une taille de sauvegarde.
    private static func read(_ url: URL) -> Data? {
        let opened = url.startAccessingSecurityScopedResource()
        defer { if opened { url.stopAccessingSecurityScopedResource() } }
        guard let size = try? url.resourceValues(forKeys: [.fileSizeKey]).fileSize, size <= Backup.maxBytes else { return nil }
        return try? Data(contentsOf: url)
    }
}

struct BackupFile: FileDocument {
    static let readableContentTypes = [UTType.json]
    let data: Data

    init(data: Data) { self.data = data }
    init(configuration: ReadConfiguration) throws { data = configuration.file.regularFileContents ?? Data() }
    func fileWrapper(configuration: WriteConfiguration) throws -> FileWrapper { FileWrapper(regularFileWithContents: data) }
}
#endif
